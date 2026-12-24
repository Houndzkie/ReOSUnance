namespace ReOSUnance.Models
{
    public sealed class AppSettings
    {
        public string SongsPath { get; set; } = string.Empty;
        public string FfmpegPath { get; set; } = string.Empty;
        public double MasterVolume { get; set; } = 0.8;
        public string LastSelectedPreset { get; set; } = "Original";
    }
}

