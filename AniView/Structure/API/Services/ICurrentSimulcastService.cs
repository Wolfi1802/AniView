using AniView.Models;
using AniView.Structure.API.Exceptions;

namespace AniView.Structure.API.Services
{
    /// <summary>
    /// Fragt die Animes des Simulcasts bei AniList ab: alle Animes mit einer Folge in den nächsten Tagen
    /// (auch Fortsetzungen aus früheren Seasons) sowie die laufenden oder noch nicht gestarteten Animes der aktuellen Season.
    /// </summary>
    public interface ICurrentSimulcastService
    {
        /// <exception cref="ApiRateLimitException">Das Anfragelimit von AniList ist erreicht.</exception>
        /// <exception cref="ApiException">Die Anfrage ist fehlgeschlagen.</exception>
        Task<IReadOnlyList<AnimeSummary>> GetCurrentSimulcast(int pageIndex, int itemsPerPage, CancellationToken cancellationToken = default);

        /// <summary>
        /// Liefert eine Seite des Simulcasts inklusive Gesamtanzahl, Seitengröße und der Angabe, ob weitere Seiten folgen,
        /// zum Beispiel für Infinite Scroll.
        /// </summary>
        /// <param name="page">Seitennummer ab 1.</param>
        /// <param name="pageSize">Elemente pro Seite (wird auf die Grenzen der API begrenzt).</param>
        /// <param name="options">Sortierung und Filter. Die Gesamtanzahl zählt nur Animes, die dem Filter entsprechen.</param>
        /// <param name="season">
        /// Season und Jahr. Ohne Angabe oder für die aktuelle Season gilt der Simulcast mit Sendeplan. Für jede andere Season
        /// liefert die Methode alle Animes dieser Season, unabhängig von ihrem Status.
        /// </param>
        /// <exception cref="ArgumentException">Der Code der Season ist unbekannt.</exception>
        /// <exception cref="ApiRateLimitException">Das Anfragelimit von AniList ist erreicht.</exception>
        /// <exception cref="ApiException">Die Anfrage ist fehlgeschlagen.</exception>
        Task<PageResult<AnimeSummary>> GetCurrentSimulcastPageAsync(int page, int pageSize, AnimeListOptions options, SimulcastSeason? season = null, CancellationToken cancellationToken = default);
    }
}
