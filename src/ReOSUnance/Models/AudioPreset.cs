namespace ReOSUnance.Models
{
    public sealed class AudioPreset
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public double PitchSemitones { get; set; }
        public double Tempo { get; set; } = 1.0;
        public double PunchPercent { get; set; }
        public double ReverbMixPercent { get; set; }
        public bool IsBuiltIn { get; set; }

        public static AudioPreset Original()
        {
            return new AudioPreset
            {
                Name = "Original",
                PitchSemitones = 0,
                Tempo = 1.0,
                PunchPercent = 0,
                ReverbMixPercent = 0,
                IsBuiltIn = true
            };
        }

        public static AudioPreset Nightcore()
        {
            return new AudioPreset
            {
                Name = "Nightcore 1.0x",
                PitchSemitones = 7.0,
                Tempo = 1.0,
                PunchPercent = 35,
                ReverbMixPercent = 0,
                IsBuiltIn = true
            };
        }

        public static AudioPreset SoftNightcore()
        {
            return new AudioPreset
            {
                Name = "Soft NC",
                PitchSemitones = 4.0,
                Tempo = 1.0,
                PunchPercent = 20,
                ReverbMixPercent = 0,
                IsBuiltIn = true
            };
        }

        public static AudioPreset Daycore()
        {
            return new AudioPreset
            {
                Name = "Daycore",
                PitchSemitones = -5.0,
                Tempo = 1.0,
                PunchPercent = 30,
                ReverbMixPercent = 0,
                IsBuiltIn = true
            };
        }

        public AudioPreset Clone()
        {
            return new AudioPreset
            {
                Id = Id,
                Name = Name,
                PitchSemitones = PitchSemitones,
                Tempo = Tempo,
                PunchPercent = PunchPercent,
                ReverbMixPercent = ReverbMixPercent,
                IsBuiltIn = IsBuiltIn
            };
        }
    }
}

