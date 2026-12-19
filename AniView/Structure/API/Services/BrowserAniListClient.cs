using AniView.Structure.API.Dtos;
using AniView.Structure.API.Exceptions;
using Microsoft.JSInterop;
using System.Text.Json;

namespace AniView.Structure.API.Services
{
    /// <summary>
    /// Sendet die GraphQL-Abfragen über den Browser des Besuchers an AniList (JS-Interop, siehe wwwroot/anilist-browser.js).
    /// AniList lehnt Anfragen von der Render-IP mit HTTP 403 ab, die IP des Besuchers ist davon nicht betroffen.
    /// Die Instanz ist an den Circuit gebunden und setzt eine bestehende Verbindung zum Browser voraus
    /// (Prerendering ist abgeschaltet).
    /// </summary>
    public sealed class BrowserAniListClient : IAniListClient
    {
        private const string Endpoint = "https://graphql.anilist.co/";
        private const int TimeoutMilliseconds = 15_000;
        private const int MaxLoggedBodyLength = 300;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IJSRuntime _js;
        private readonly ILogger<BrowserAniListClient> _logger;

        public BrowserAniListClient(IJSRuntime js, ILogger<BrowserAniListClient> logger)
        {
            _js = js;
            _logger = logger;
        }

        public async Task<T> SendAsync<T>(string query, object? variables, CancellationToken cancellationToken)
            where T : class
        {
            var requestBody = JsonSerializer.Serialize(new GraphQlRequest(query, variables), JsonOptions);

            BrowserResponse response;
            try
            {
                response = await _js.InvokeAsync<BrowserResponse>(
                    "aniViewBrowser.postGraphQl",
                    cancellationToken,
                    Endpoint,
                    requestBody,
                    TimeoutMilliseconds);
            }
            catch (JSDisconnectedException ex)
            {
                _logger.LogWarning(ex, "Die Verbindung zum Browser wurde vor der API-Antwort getrennt.");
                throw new ApiException("Die Verbindung zum Browser wurde getrennt.", ex);
            }
            catch (JSException ex)
            {
                _logger.LogWarning(ex, "Der Browser konnte die API-Anfrage nicht ausführen.");
                throw new ApiException("API ist derzeit nicht erreichbar.", ex);
            }

            if (response.Error == "timeout")
            {
                _logger.LogWarning("Zeitüberschreitung bei der API-Anfrage im Browser.");
                throw new ApiException("Die Anfrage an API hat zu lange gedauert.");
            }

            if (response.Error is not null)
            {
                _logger.LogWarning("API war im Browser nicht erreichbar ({Error}).", response.Error);
                throw new ApiException("API ist derzeit nicht erreichbar.");
            }

            if (response.Status == 429)
            {
                var retryAfter = response.RetryAfterSeconds is int seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;
                _logger.LogWarning("API-Rate-Limit erreicht, Retry-After: {RetryAfter}", retryAfter);
                throw new ApiRateLimitException(retryAfter);
            }

            var body = response.Body ?? string.Empty;

            GraphQlResponse<T>? envelope;
            try
            {
                envelope = JsonSerializer.Deserialize<GraphQlResponse<T>>(body, JsonOptions);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Die API-Antwort konnte nicht gelesen werden (Status {Status}): {Body}",
                    response.Status,
                    Truncate(body));
                throw new ApiException("Die Antwort von API war ungültig.", ex);
            }

            var firstError = envelope?.Errors?.FirstOrDefault();
            if (firstError?.Status == 429)
            {
                throw new ApiRateLimitException(
                    response.RetryAfterSeconds is int seconds ? TimeSpan.FromSeconds(seconds) : null);
            }

            var isSuccess = response.Status is >= 200 and < 300;
            if (!isSuccess || firstError is not null || envelope?.Data is null)
            {
                _logger.LogWarning(
                    "API-Anfrage fehlgeschlagen: Status {Status}, Meldung {Message}, Antwort: {Body}",
                    response.Status,
                    firstError?.Message,
                    Truncate(body));
                throw new ApiException("API hat die Anfrage nicht erfolgreich beantwortet.");
            }

            return envelope.Data;
        }

        private static string Truncate(string value) =>
            value.Length <= MaxLoggedBodyLength ? value : value[..MaxLoggedBodyLength];

        /// <summary>
        /// Rohantwort der JS-Funktion aniViewBrowser.postGraphQl. Die Namen entsprechen den camelCase-Feldern aus JavaScript.
        /// </summary>
        private sealed class BrowserResponse
        {
            public int Status { get; init; }

            public int? RetryAfterSeconds { get; init; }

            public string? Body { get; init; }

            public string? Error { get; init; }
        }
    }
}
