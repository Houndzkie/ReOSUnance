using System.IO;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using ReOSUnance.Audio;
using ReOSUnance.Models;

namespace ReOSUnance.Services
{
    public sealed class AudioPlayerService : IDisposable
    {
        private readonly object _lock = new object();
        private IWavePlayer? _outputDevice;
        private WaveStream? _reader;
        private SoundTouchSampleProvider? _soundTouch;
        private PunchEqSampleProvider? _punch;
        private SimpleReverbSampleProvider? _reverb;
        private VolumeSampleProvider? _volumeProvider;
        private string _currentPath = string.Empty;

        public event EventHandler? PlaybackStopped;
        public event EventHandler? PositionChanged;

        public bool IsPlaying => _outputDevice?.PlaybackState == PlaybackState.Playing;
        public bool IsLoaded => _reader != null;
        public string CurrentPath => _currentPath;

        public TimeSpan CurrentTime => _reader?.CurrentTime ?? TimeSpan.Zero;
        public TimeSpan TotalTime => _reader?.TotalTime ?? TimeSpan.Zero;

        public double Volume
        {
            get => _volumeProvider?.Volume ?? 0.8f;
            set
            {
                if (_volumeProvider != null)
                {
                    _volumeProvider.Volume = (float)Math.Clamp(value, 0.0, 1.0);
                }
            }
        }

        public double PitchSemitones { get; private set; }
        public double Tempo { get; private set; } = 1.0;
        public double PunchPercent { get; private set; }
        public double ReverbMixPercent { get; private set; }

        public void ApplyPreset(AudioPreset preset)
        {
            PitchSemitones = preset.PitchSemitones;
            Tempo = preset.Tempo;
            PunchPercent = preset.PunchPercent;
            ReverbMixPercent = preset.ReverbMixPercent;
            ApplyDspParameters();
        }

        public void SetPitch(double semitones)
        {
            PitchSemitones = Math.Clamp(semitones, -12, 12);
            if (_soundTouch != null)
            {
                _soundTouch.PitchSemiTones = (float)PitchSemitones;
            }
        }

        public void SetTempo(double tempo)
        {
            Tempo = Math.Clamp(tempo, 0.5, 2.0);
            if (_soundTouch != null)
            {
                _soundTouch.Tempo = (float)Tempo;
            }
        }

        public void SetPunch(double percent)
        {
            PunchPercent = Math.Clamp(percent, 0, 100);
            if (_punch != null)
            {
                _punch.PunchPercent = PunchPercent;
            }
        }

        public void SetReverbMix(double percent)
        {
            ReverbMixPercent = Math.Clamp(percent, 0, 100);
            if (_reverb != null)
            {
                _reverb.MixPercent = ReverbMixPercent;
            }
        }

        public Task LoadAsync(string audioPath, double initialVolume)
        {
            StopAndDispose();

            if (string.IsNullOrWhiteSpace(audioPath) || !File.Exists(audioPath))
            {
                throw new FileNotFoundException("Audio file not found.", audioPath);
            }

            lock (_lock)
            {
                _reader = CreateReader(audioPath);
                ISampleProvider sampleProvider = _reader.ToSampleProvider();

                // Ensure stereo/mono float format is consistent; SoundTouch expects float samples.
                _soundTouch = new SoundTouchSampleProvider(sampleProvider);
                _soundTouch.PitchSemiTones = (float)PitchSemitones;
                _soundTouch.Tempo = (float)Tempo;

                _punch = new PunchEqSampleProvider(_soundTouch)
                {
                    PunchPercent = PunchPercent
                };

                _reverb = new SimpleReverbSampleProvider(_punch)
                {
                    MixPercent = ReverbMixPercent
                };

                _volumeProvider = new VolumeSampleProvider(_reverb)
                {
                    Volume = (float)Math.Clamp(initialVolume, 0.0, 1.0)
                };

                _outputDevice = new WaveOutEvent
                {
                    DesiredLatency = 120
                };
                _outputDevice.Init(_volumeProvider);
                _outputDevice.PlaybackStopped += OnPlaybackStopped;
                _currentPath = audioPath;
            }

            return Task.CompletedTask;
        }

        public void Play()
        {
            lock (_lock)
            {
                if (_outputDevice == null)
                {
                    return;
                }

                _outputDevice.Play();
            }
        }

        public void Pause()
        {
            lock (_lock)
            {
                _outputDevice?.Pause();
            }
        }

        public void TogglePlayPause()
        {
            if (IsPlaying)
            {
                Pause();
            }
            else
            {
                Play();
            }
        }

        public void Seek(TimeSpan position)
        {
            lock (_lock)
            {
                if (_reader == null)
                {
                    return;
                }

                TimeSpan clamped = position;
                if (clamped < TimeSpan.Zero)
                {
                    clamped = TimeSpan.Zero;
                }

                if (clamped > _reader.TotalTime)
                {
                    clamped = _reader.TotalTime;
                }

                _reader.CurrentTime = clamped;
                _soundTouch?.ResetState();
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                _outputDevice?.Stop();
            }
        }

        public void StopAndDispose()
        {
            lock (_lock)
            {
                if (_outputDevice != null)
                {
                    _outputDevice.PlaybackStopped -= OnPlaybackStopped;
                    _outputDevice.Stop();
                    _outputDevice.Dispose();
                    _outputDevice = null;
                }

                _reader?.Dispose();
                _reader = null;
                _soundTouch = null;
                _punch = null;
                _reverb = null;
                _volumeProvider = null;
                _currentPath = string.Empty;
            }
        }

        private void ApplyDspParameters()
        {
            if (_soundTouch != null)
            {
                _soundTouch.PitchSemiTones = (float)PitchSemitones;
                _soundTouch.Tempo = (float)Tempo;
            }

            if (_punch != null)
            {
                _punch.PunchPercent = PunchPercent;
            }

            if (_reverb != null)
            {
                _reverb.MixPercent = ReverbMixPercent;
            }
        }

        private static WaveStream CreateReader(string audioPath)
        {
            string ext = Path.GetExtension(audioPath);
            if (ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase) || LooksLikeOgg(audioPath))
            {
                return new VorbisWaveReader(audioPath);
            }

            // AudioFileReader handles mp3/wav/aiff and returns float sample provider-friendly stream.
            return new AudioFileReader(audioPath);
        }

        private static bool LooksLikeOgg(string path)
        {
            try
            {
                using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (fs.Length < 4)
                {
                    return false;
                }

                byte[] header = new byte[4];
                int read = fs.Read(header, 0, header.Length);
                return read == 4 && header[0] == (byte)'O' && header[1] == (byte)'g' && header[2] == (byte)'g' && header[3] == (byte)'S';
            }
            catch
            {
                return false;
            }
        }

        private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
        {
            if (e.Exception != null)
            {
                try
                {
                    string logPath = Path.Combine(AppPaths.AppDataRoot, "debug.log");
                    File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " PlaybackStopped ERROR: " + e.Exception + Environment.NewLine);
                }
                catch
                {
                }
            }

            PlaybackStopped?.Invoke(this, EventArgs.Empty);
        }

        public void NotifyPositionChanged()
        {
            PositionChanged?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            StopAndDispose();
        }
    }
}

