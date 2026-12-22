namespace Resonance.Models
{
    public sealed class Track
    {
        public long Id { get; set; }
        public string FolderPath { get; set; } = string.Empty;
        public string AudioFilename { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string TitleUnicode { get; set; } = string.Empty;
        public string Artist { get; set; } = string.Empty;
        public string ArtistUnicode { get; set; } = string.Empty;
        public string Creator { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public string BackgroundImage { get; set; } = string.Empty;
        public int PreviewTimeMs { get; set; }
        public double Bpm { get; set; }
        public string Difficulties { get; set; } = string.Empty;
        public string AudioFullPath { get; set; } = string.Empty;
        public string BackgroundFullPath { get; set; } = string.Empty;
        public DateTime LastScannedUtc { get; set; }
        public bool IsModified { get; set; }
        public string ActivePresetName { get; set; } = string.Empty;

        public string DisplayTitle => string.IsNullOrWhiteSpace(TitleUnicode) ? Title : TitleUnicode;
        public string DisplayArtist => string.IsNullOrWhiteSpace(ArtistUnicode) ? Artist : ArtistUnicode;
        public string DisplayBpm => Bpm > 0 ? $"{Bpm:0.#} BPM" : "BPM N/A";
        public string DisplayMapper => string.IsNullOrWhiteSpace(Creator) ? "Unknown mapper" : Creator;
    }
}
