using AniView.Structure.API.Dtos;
using AniView.Structure.API.Exceptions;
using System.Net;
using System.Text.Json;

namespace AniView.Structure.API.Services
{
    public sealed class AniListClient : IAniListClient
    {
        // AniList begrenzt Anfragen pro IP (derzeit 30 pro Minute) und hat zusätzlich einen Burst-Limiter.
        // Die Gates sind statisch, weil der HttpClient-Factory pro Aufruf neue Instanzen erzeugt.
        private const int MaxConcurrentRequests = 3;

        // Anzahl der Wiederholungen nach einem 429, zusätzlich zum ersten Versuch.
        private const int MaxRetries = 2;

        private const int MaxLoggedBodyLength = 300;

        private static readonly TimeSpan BaseRetryDelay = TimeSpan.FromSeconds(1);

        // Längere Wartezeiten (z. B. das Timeout von einer Minute) werden nicht abgewartet, sondern gemeldet.
        private static readonly TimeSpan MaxRetryWait = TimeSpan.FromSeconds(10);

        private static readonly SemaphoreSlim RequestGate = new(MaxConcurrentRequests);

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly HttpClient _http;
        private readonly ILogger<AniListClient> _logger;

        public AniListClient(HttpClient http, ILogger<AniListClient> logger)
        {
            _http = http;
            _logger = logger;
        }

        public async Task<T> SendAsync<T>(string query, object? variables, CancellationToken cancellationToken)
            where T : class
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return await SendOnceAsync<T>(query, variables, cancellationToken);
                }
                catch (ApiRateLimitException ex) when (attempt < MaxRetries && GetRetryDelay(ex, attempt) <= MaxRetryWait)
                {
                    var delay = GetRetryDelay(ex, attempt);
                    _logger.LogWarning(
                        "API-Rate-Limit, neuer Versuch {Attempt}/{MaxRetries} in {Delay} s.",
                        attempt + 1,
                        MaxRetries,
                        delay.TotalSeconds);

                    await Task.Delay(delay, cancellationToken);
                }
            }
        }

        private static TimeSpan GetRetryDelay(ApiRateLimitException exception, int attempt) =>
            exception.RetryAfter ?? BaseRetryDelay * Math.Pow(2, attempt);

        private async Task<T> SendOnceAsync<T>(string query, object? variables, CancellationToken cancellationToken)
            where T : class
        {
            HttpResponseMessage response;

            // Die Parallelität wird nur für die Dauer der Anfrage begrenzt, nicht für Wartezeiten zwischen Versuchen.
            await RequestGate.WaitAsync(cancellationToken);
            try
            {
                response = await _http.PostAsJsonAsync(
                    string.Empty,
                    new GraphQlRequest(query, variables),
                    JsonOptions,
                    cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "API war nicht erreichbar.");
                throw new ApiException("API ist derzeit nicht erreichbar.", ex);
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Zeitüberschreitung bei der API-Anfrage.");
                throw new ApiException("Die Anfrage an API hat zu lange gedauert.", ex);
            }
            finally
            {
                RequestGate.Release();
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    var retryAfter = response.Headers.RetryAfter?.Delta;
                    _logger.LogWarning("API-Rate-Limit erreicht, Retry-After: {RetryAfter}", retryAfter);
                    throw new ApiRateLimitException(retryAfter);
                }

                var body = await response.Content.ReadAsStringAsync(cancellationToken);

                GraphQlResponse<T>? envelope;
                try
                {
                    envelope = JsonSerializer.Deserialize<GraphQlResponse<T>>(body, JsonOptions);
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Die API-Antwort konnte nicht gelesen werden (Status {Status}, Server {Server}, Cloudflare-Ray {Ray}): {Body}",
                        (int)response.StatusCode,
                        GetHeader(response, "Server"),
                        GetHeader(response, "CF-RAY"),
                        Truncate(body));
                    throw new ApiException("Die Antwort von API war ungültig.", ex);
                }

                var firstError = envelope?.Errors?.FirstOrDefault();
                if (firstError?.Status == 429)
                {
                    throw new ApiRateLimitException(response.Headers.RetryAfter?.Delta);
                }

                if (!response.IsSuccessStatusCode || firstError is not null || envelope?.Data is null)
                {
                    _logger.LogWarning(
                        "API-Anfrage fehlgeschlagen: Status {Status}, Meldung {Message}, Server {Server}, Cloudflare-Ray {Ray}, Antwort: {Body}",
                        (int)response.StatusCode,
                        firstError?.Message,
                        GetHeader(response, "Server"),
                        GetHeader(response, "CF-RAY"),
                        Truncate(body));
                    throw new ApiException("API hat die Anfrage nicht erfolgreich beantwortet.");
                }

                return envelope.Data;
            }
        }

        private static string? GetHeader(HttpResponseMessage response, string name) =>
            response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;

        private static string Truncate(string value) =>
            value.Length <= MaxLoggedBodyLength ? value : value[..MaxLoggedBodyLength];
    }
}
