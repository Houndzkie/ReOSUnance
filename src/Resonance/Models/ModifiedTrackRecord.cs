namespace Resonance.Models
{
    public sealed class ModifiedTrackRecord
    {
        public long Id { get; set; }
        public string FolderPath { get; set; } = string.Empty;
        public string AudioFilename { get; set; } = string.Empty;
        public string VaultPath { get; set; } = string.Empty;
        public string OriginalSha256 { get; set; } = string.Empty;
        public string PresetName { get; set; } = string.Empty;
        public double PitchSemitones { get; set; }
        public double Tempo { get; set; }
        public double PunchPercent { get; set; }
        public DateTime ModifiedUtc { get; set; }
        public long BackupSizeBytes { get; set; }
        public string DisplayName { get; set; } = string.Empty;
    }
}
