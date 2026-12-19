using AniView.Models;
using AniView.Structure.API.Exceptions;
using AniView.Structure.API.Services;
using Microsoft.AspNetCore.Components;

namespace AniView.Components.Pages
{
    public partial class Simulcast
    {
        // TODO soll der user einstellen dürfen
        private const int ItemsPerPage = 20;

        // Älteste wählbare Season. Die jüngste ist die Season nach der aktuellen (Vorschau auf kommende Serien).
        private const int FirstYear = 1970;

        private SimulcastSeason _season = SimulcastSeason.Current;
        private IReadOnlyList<int> _years = [];
        private int? _totalItems;

        // Sortierung und Filter. Ein neuer Wert setzt die Tabelle zurück (ResetKey) und lädt ab Seite 1 neu.
        private AnimeListOptions _options = AnimeListOptions.SimulcastDefault;

        [Inject]
        private ICurrentSimulcastService simulcastAnimes { get; set; } = default!;

        // Nur die aktuelle Season ist ein Simulcast mit Sendeplan und kann nach der nächsten Episode sortiert werden.
        private bool IsCurrentSeason => _season == SimulcastSeason.Current;

        private AnimeListOptions DefaultOptions => IsCurrentSeason ? AnimeListOptions.SimulcastDefault : AnimeListOptions.Default;

        // Die Tabelle lädt neu, sobald sich Season, Jahr, Sortierung oder Filter ändern.
        private (SimulcastSeason Season, AnimeListOptions Options) ResetKey => (_season, _options);

        // The season is kept as an API code and translated when rendering, so it follows a language change.
        private string SeasonText => $"{L.Label("Season", _season.Code)} - {_season.Year}";

        private string SubTitle => _totalItems is { } total
            ? $"{SeasonText} - {L.Plural("Simulcast.Count", total)}"
            : SeasonText;

        protected override void OnInitialized() =>
            // Absteigend, damit die jüngsten Jahre oben in der Auswahl stehen.
            _years = Enumerable.Range(FirstYear, _season.Year + 1 - FirstYear + 1).Reverse().ToList();

        private string GetSeasonLabel(string code) => L.Label("Season", code) ?? code;

        private void OnSeasonCodeChanged(string code) => ChangeSeason(_season with { Code = code });

        private void OnSeasonYearChanged(int year) => ChangeSeason(_season with { Year = year });

        private void ChangeSeason(SimulcastSeason season)
        {
            if (season == _season)
            {
                return;
            }

            var wasCurrentSeason = IsCurrentSeason;
            _season = season;
            _totalItems = null;

            // Beim Wechsel zwischen aktueller und anderer Season gilt die jeweils passende Standardsortierung,
            // die Filter bleiben erhalten.
            if (IsCurrentSeason != wasCurrentSeason)
            {
                _options = _options.WithSortField(IsCurrentSeason ? AnimeSortField.NextEpisode : AnimeSortField.Popularity);
            }
        }

        private Task<PageResult<AnimeSummary>> LoadPageAsync(int page, int pageSize, CancellationToken token) =>
            simulcastAnimes.GetCurrentSimulcastPageAsync(page, pageSize, _options, _season, token);

        private string? GetErrorMessage(Exception exception) =>
            exception is ApiRateLimitException rateLimit ? L.RateLimitMessage(rateLimit.RetryAfter) : null;
    }
}
