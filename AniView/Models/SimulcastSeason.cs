namespace AniView.Models
{
    /// <summary>
    /// Eine Season (Quartal) eines Jahres, zum Beispiel FALL 2026. Der Code entspricht dem AniList-Wert (MediaSeason).
    /// </summary>
    public sealed record SimulcastSeason(string Code, int Year)
    {
        /// <summary>
        /// Die vier Seasons in zeitlicher Reihenfolge.
        /// </summary>
        public static IReadOnlyList<string> Codes { get; } = ["WINTER", "SPRING", "SUMMER", "FALL"];

        /// <summary>
        /// Die Season des heutigen Datums.
        /// </summary>
        public static SimulcastSeason Current
        {
            get
            {
                var now = DateTime.Now;

                var code = now.Month switch
                {
                    >= 1 and <= 3 => "WINTER",
                    >= 4 and <= 6 => "SPRING",
                    >= 7 and <= 9 => "SUMMER",
                    _ => "FALL"
                };

                return new SimulcastSeason(code, now.Year);
            }
        }

        public bool IsValid => Codes.Contains(Code) && Year > 0;
    }
}
