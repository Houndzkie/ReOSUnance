using System.IO;

namespace ReOSUnance.Models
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
        public string VideoFilename { get; set; } = string.Empty;
        public int VideoStartMs { get; set; }
        public int PreviewTimeMs { get; set; }
        public double Bpm { get; set; }
        public string Difficulties { get; set; } = string.Empty;
        public string AudioFullPath { get; set; } = string.Empty;
        public string BackgroundFullPath { get; set; } = string.Empty;
        public string VideoFullPath { get; set; } = string.Empty;
        public DateTime LastScannedUtc { get; set; }
        public bool IsModified { get; set; }
        public string ActivePresetName { get; set; } = string.Empty;
        public bool HasVideo => !string.IsNullOrWhiteSpace(VideoFullPath) && File.Exists(VideoFullPath);

        public string DisplayTitle => !string.IsNullOrWhiteSpace(Title) ? Title : TitleUnicode;
        public string DisplayArtist => !string.IsNullOrWhiteSpace(Artist) ? Artist : ArtistUnicode;
        public string DisplayTitleSecondary =>
            !string.IsNullOrWhiteSpace(TitleUnicode) && !string.Equals(TitleUnicode, DisplayTitle, StringComparison.OrdinalIgnoreCase)
                ? TitleUnicode
                : string.Empty;
        public string DisplayArtistSecondary =>
            !string.IsNullOrWhiteSpace(ArtistUnicode) && !string.Equals(ArtistUnicode, DisplayArtist, StringComparison.OrdinalIgnoreCase)
                ? ArtistUnicode
                : string.Empty;
        public bool HasSecondaryTitle => !string.IsNullOrWhiteSpace(DisplayTitleSecondary);
        public string DisplayBpm => Bpm > 0 ? $"{Bpm:0.#} BPM" : "BPM N/A";
        public string DisplayMapper => string.IsNullOrWhiteSpace(Creator) ? "Unknown mapper" : Creator;
    }
}

