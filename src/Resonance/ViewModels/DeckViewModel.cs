using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Resonance.Models;
using Resonance.Services;

namespace Resonance.ViewModels
{
    public sealed partial class DeckViewModel : ViewModelBase
    {
        private readonly SettingsService _settingsService;
        private readonly DatabaseService _databaseService;
        private readonly OsuLibraryScanner _scanner;
        private readonly LibraryWatcherService _watcherService;
        private readonly AudioPlayerService _audioPlayerService;
        private readonly DispatcherTimer _positionTimer;
        private List<Track> _allTracks = new List<Track>();
        private bool _isApplyingPreset;
        private bool _suppressSliderEvents;
        private CancellationTokenSource? _scanCts;

        [ObservableProperty]
        private ObservableCollection<Track> tracks = new ObservableCollection<Track>();

        [ObservableProperty]
        private ObservableCollection<AudioPreset> presets = new ObservableCollection<AudioPreset>();

        [ObservableProperty]
        private Track? selectedTrack;

        [ObservableProperty]
        private AudioPreset? selectedPreset;

        [ObservableProperty]
        private string searchText = string.Empty;

        [ObservableProperty]
        private string scanStatus = "No library loaded.";

        [ObservableProperty]
        private bool isScanning;

        [ObservableProperty]
        private double scanProgress;

        [ObservableProperty]
        private string nowPlayingTitle = "No track selected";

        [ObservableProperty]
        private string nowPlayingArtist = "Select a song from your osu! library";

        [ObservableProperty]
        private string nowPlayingDetails = "BPM — • Mapper —";

        [ObservableProperty]
        private string nowPlayingBackgroundPath = string.Empty;

        [ObservableProperty]
        private bool isPlaying;

        [ObservableProperty]
        private double volume;

        [ObservableProperty]
        private double pitchSemitones;

        [ObservableProperty]
        private double tempo = 1.0;

        [ObservableProperty]
        private double punchPercent;

        [ObservableProperty]
        private double reverbMixPercent;

        [ObservableProperty]
        private double positionSeconds;

        [ObservableProperty]
        private double durationSeconds = 1;

        [ObservableProperty]
        private string positionText = "0:00";

        [ObservableProperty]
        private string durationText = "0:00";

        [ObservableProperty]
        private string customPresetName = string.Empty;

        [ObservableProperty]
        private bool isModifiedSelectedTrack;

        [ObservableProperty]
        private string applyButtonText = "Apply to Beatmap (Ranked)";

        public bool IsUserSeeking { get; set; }

        public DeckViewModel(
            SettingsService settingsService,
            DatabaseService databaseService,
            OsuLibraryScanner scanner,
            LibraryWatcherService watcherService,
            AudioPlayerService audioPlayerService)
        {
            _settingsService = settingsService;
            _databaseService = databaseService;
            _scanner = scanner;
            _watcherService = watcherService;
            _audioPlayerService = audioPlayerService;

            Volume = _settingsService.Settings.MasterVolume;
            _positionTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _positionTimer.Tick += PositionTimer_Tick;

            _watcherService.LibraryChanged += WatcherService_LibraryChanged;
        }

        public async Task InitializeAsync()
        {
            await LoadPresetsAsync();
            await LoadCachedTracksAsync();
            ApplyPresetToAudio(SelectedPreset ?? Presets.FirstOrDefault());
            StartWatcher();
        }

        public void HandleSongsPathChanged(string songsPath)
        {
            StartWatcher();
            _ = RescanLibraryAsync();
        }

        [RelayCommand]
        private async Task RescanLibrary()
        {
            await RescanLibraryAsync();
        }

        [RelayCommand]
        private void PlayPause()
        {
            if (!_audioPlayerService.IsLoaded)
            {
                if (SelectedTrack != null)
                {
                    _ = LoadAndPlayTrackAsync(SelectedTrack);
                }

                return;
            }

            _audioPlayerService.TogglePlayPause();
            IsPlaying = _audioPlayerService.IsPlaying;
            if (IsPlaying)
            {
                _positionTimer.Start();
            }
            else
            {
                _positionTimer.Stop();
            }
        }

        [RelayCommand]
        private void Stop()
        {
            _audioPlayerService.Stop();
            _audioPlayerService.Seek(TimeSpan.Zero);
            IsPlaying = false;
            _positionTimer.Stop();
            UpdatePositionReadout();
        }

        [RelayCommand]
        private void SeekToPreview()
        {
            if (SelectedTrack != null && SelectedTrack.PreviewTimeMs > 0)
            {
                _audioPlayerService.Seek(TimeSpan.FromMilliseconds(SelectedTrack.PreviewTimeMs));
                UpdatePositionReadout();
            }
        }

        [RelayCommand]
        private void ApplyPresetByName(string? presetName)
        {
            if (string.IsNullOrWhiteSpace(presetName))
            {
                return;
            }

            AudioPreset? preset = Presets.FirstOrDefault(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase));
            if (preset != null)
            {
                SelectedPreset = preset;
                ApplyPresetToAudio(preset);
            }
        }

        [RelayCommand]
        private async Task SaveCustomPreset()
        {
            string name = (CustomPresetName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                ScanStatus = "Enter a name before saving a custom preset.";
                return;
            }

            if (Presets.Any(p => p.IsBuiltIn && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                ScanStatus = "Built-in preset names are reserved.";
                return;
            }

            AudioPreset preset = new AudioPreset
            {
                Name = name,
                PitchSemitones = PitchSemitones,
                Tempo = Tempo,
                PunchPercent = PunchPercent,
                ReverbMixPercent = ReverbMixPercent,
                IsBuiltIn = false
            };

            await _databaseService.SaveCustomPresetAsync(preset);
            await LoadPresetsAsync();
            SelectedPreset = Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            ScanStatus = $"Saved preset '{name}'.";
        }

        partial void OnSelectedTrackChanged(Track? value)
        {
            UpdateNowPlaying(value);
            if (value != null)
            {
                _ = LoadAndPlayTrackAsync(value);
            }
        }

        partial void OnSearchTextChanged(string value)
        {
            ApplyFilter();
        }

        partial void OnVolumeChanged(double value)
        {
            _audioPlayerService.Volume = value;
            _settingsService.Settings.MasterVolume = value;
            _ = _settingsService.SaveAsync();
        }

        partial void OnPitchSemitonesChanged(double value)
        {
            if (_suppressSliderEvents)
            {
                return;
            }

            _audioPlayerService.SetPitch(value);
            MarkCustomIfNeeded();
        }

        partial void OnTempoChanged(double value)
        {
            if (_suppressSliderEvents)
            {
                return;
            }

            _audioPlayerService.SetTempo(value);
            MarkCustomIfNeeded();
        }

        partial void OnPunchPercentChanged(double value)
        {
            if (_suppressSliderEvents)
            {
                return;
            }

            _audioPlayerService.SetPunch(value);
            MarkCustomIfNeeded();
        }

        partial void OnReverbMixPercentChanged(double value)
        {
            if (_suppressSliderEvents)
            {
                return;
            }

            _audioPlayerService.SetReverbMix(value);
            MarkCustomIfNeeded();
        }

        partial void OnPositionSecondsChanged(double value)
        {
            // Seek is handled explicitly by slider drag-complete via command binding in code-behind/event;
            // this property is used for display binding.
        }

        public void SeekFromSlider(double seconds)
        {
            _audioPlayerService.Seek(TimeSpan.FromSeconds(seconds));
            UpdatePositionReadout();
        }

        private async Task LoadPresetsAsync()
        {
            List<AudioPreset> loaded = await _databaseService.GetPresetsAsync();
            Presets = new ObservableCollection<AudioPreset>(loaded);

            string preferred = _settingsService.Settings.LastSelectedPreset;
            SelectedPreset = Presets.FirstOrDefault(p => string.Equals(p.Name, preferred, StringComparison.OrdinalIgnoreCase))
                ?? Presets.FirstOrDefault(p => string.Equals(p.Name, "Original", StringComparison.OrdinalIgnoreCase))
                ?? Presets.FirstOrDefault();
        }

        private async Task LoadCachedTracksAsync()
        {
            _allTracks = await _databaseService.GetAllTracksAsync();
            ApplyFilter();
            if (_allTracks.Count == 0)
            {
                if (!string.IsNullOrWhiteSpace(_settingsService.Settings.SongsPath) && Directory.Exists(_settingsService.Settings.SongsPath))
                {
                    ScanStatus = "Library cache is empty. Starting initial scan...";
                    await RescanLibraryAsync();
                }
                else
                {
                    ScanStatus = "Library cache is empty. Set your osu! Songs folder in Settings, then click Rescan.";
                }
            }
            else
            {
                ScanStatus = $"Loaded {_allTracks.Count} tracks from cache.";
            }
        }

        private async Task RescanLibraryAsync()
        {
            string songsPath = _settingsService.Settings.SongsPath;
            if (string.IsNullOrWhiteSpace(songsPath) || !Directory.Exists(songsPath))
            {
                ScanStatus = "Songs folder is not set or does not exist. Open Settings to configure it.";
                return;
            }

            if (IsScanning)
            {
                return;
            }

            IsScanning = true;
            ScanProgress = 0;
            _scanCts?.Cancel();
            _scanCts = new CancellationTokenSource();
            CancellationToken token = _scanCts.Token;

            try
            {
                Progress<OsuLibraryScanner.ScanProgress> progress = new Progress<OsuLibraryScanner.ScanProgress>(p =>
                {
                    double percent = p.TotalFolders == 0 ? 0 : (double)p.FoldersProcessed / p.TotalFolders * 100.0;
                    ScanProgress = percent;
                    ScanStatus = $"Scanning {p.FoldersProcessed}/{p.TotalFolders} folders... {p.TracksFound} tracks found";
                });

                List<Track> scanned = await Task.Run(() => _scanner.ScanAsync(songsPath, progress, token), token);
                await _databaseService.ReplaceTrackCacheAsync(scanned);
                _allTracks = scanned;
                ApplyFilter();
                ScanStatus = $"Scan complete. Indexed {_allTracks.Count} tracks.";
            }
            catch (OperationCanceledException)
            {
                ScanStatus = "Scan canceled.";
            }
            catch (Exception ex)
            {
                ScanStatus = $"Scan failed: {ex.Message}";
            }
            finally
            {
                IsScanning = false;
                ScanProgress = 0;
            }
        }

        private void ApplyFilter()
        {
            string query = (SearchText ?? string.Empty).Trim();
            IEnumerable<Track> filtered = _allTracks;
            if (!string.IsNullOrWhiteSpace(query))
            {
                filtered = filtered.Where(t =>
                    ContainsIgnoreCase(t.DisplayTitle, query) ||
                    ContainsIgnoreCase(t.DisplayArtist, query) ||
                    ContainsIgnoreCase(t.Creator, query) ||
                    ContainsIgnoreCase(t.Source, query) ||
                    ContainsIgnoreCase(t.Difficulties, query) ||
                    ContainsIgnoreCase(t.AudioFilename, query));
            }

            Tracks = new ObservableCollection<Track>(filtered.Take(2000));
        }

        private static bool ContainsIgnoreCase(string? source, string query)
        {
            if (string.IsNullOrEmpty(source))
            {
                return false;
            }

            return source.Contains(query, StringComparison.OrdinalIgnoreCase);
        }

        private async Task LoadAndPlayTrackAsync(Track track)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(track.AudioFullPath) || !File.Exists(track.AudioFullPath))
                {
                    ScanStatus = "Audio file is missing for this track.";
                    return;
                }

                await Task.Run(() => _audioPlayerService.LoadAsync(track.AudioFullPath, Volume));
                ApplyDspToPlayer();
                _audioPlayerService.Play();
                IsPlaying = true;
                DurationSeconds = Math.Max(1, _audioPlayerService.TotalTime.TotalSeconds);
                UpdatePositionReadout();
                _positionTimer.Start();
            }
            catch (Exception ex)
            {
                IsPlaying = false;
                ScanStatus = $"Could not play track: {ex.Message}";
            }
        }

        private void ApplyPresetToAudio(AudioPreset? preset)
        {
            if (preset == null)
            {
                return;
            }

            _isApplyingPreset = true;
            _suppressSliderEvents = true;
            PitchSemitones = preset.PitchSemitones;
            Tempo = preset.Tempo;
            PunchPercent = preset.PunchPercent;
            ReverbMixPercent = preset.ReverbMixPercent;
            _suppressSliderEvents = false;
            _isApplyingPreset = false;

            ApplyDspToPlayer();
            _settingsService.Settings.LastSelectedPreset = preset.Name;
            _ = _settingsService.SaveAsync();
        }

        private void ApplyDspToPlayer()
        {
            _audioPlayerService.SetPitch(PitchSemitones);
            _audioPlayerService.SetTempo(Tempo);
            _audioPlayerService.SetPunch(PunchPercent);
            _audioPlayerService.SetReverbMix(ReverbMixPercent);
        }

        private void MarkCustomIfNeeded()
        {
            if (_isApplyingPreset)
            {
                return;
            }

            if (SelectedPreset != null && !SelectedPreset.IsBuiltIn && string.Equals(SelectedPreset.Name, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            AudioPreset? matching = Presets.FirstOrDefault(p =>
                Math.Abs(p.PitchSemitones - PitchSemitones) < 0.01 &&
                Math.Abs(p.Tempo - Tempo) < 0.01 &&
                Math.Abs(p.PunchPercent - PunchPercent) < 0.01 &&
                Math.Abs(p.ReverbMixPercent - ReverbMixPercent) < 0.01);

            if (matching != null)
            {
                if (!ReferenceEquals(SelectedPreset, matching))
                {
                    SelectedPreset = matching;
                }
            }
            else
            {
                SelectedPreset = null;
            }
        }

        private void UpdateNowPlaying(Track? track)
        {
            if (track == null)
            {
                NowPlayingTitle = "No track selected";
                NowPlayingArtist = "Select a song from your osu! library";
                NowPlayingDetails = "BPM — • Mapper —";
                NowPlayingBackgroundPath = string.Empty;
                IsModifiedSelectedTrack = false;
                ApplyButtonText = "Apply to Beatmap (Ranked)";
                return;
            }

            NowPlayingTitle = track.DisplayTitle;
            NowPlayingArtist = track.DisplayArtist;
            NowPlayingDetails = $"{track.DisplayBpm} • {track.DisplayMapper}";
            NowPlayingBackgroundPath = track.BackgroundFullPath;
            IsModifiedSelectedTrack = track.IsModified;
            ApplyButtonText = track.IsModified ? "Restore Original" : "Apply to Beatmap (Ranked)";
        }

        private void PositionTimer_Tick(object? sender, EventArgs e)
        {
            if (!_audioPlayerService.IsLoaded)
            {
                return;
            }

            UpdatePositionReadout();

            if (!_audioPlayerService.IsPlaying)
            {
                IsPlaying = false;
                _positionTimer.Stop();
            }
        }

        private void UpdatePositionReadout()
        {
            TimeSpan current = _audioPlayerService.CurrentTime;
            TimeSpan total = _audioPlayerService.TotalTime;
            if (!IsUserSeeking)
            {
                PositionSeconds = current.TotalSeconds;
            }

            DurationSeconds = Math.Max(1, total.TotalSeconds);
            PositionText = FormatTime(current);
            DurationText = FormatTime(total);
        }

        private static string FormatTime(TimeSpan time)
        {
            if (time.TotalHours >= 1)
            {
                return time.ToString(@"h\:mm\:ss");
            }

            return time.ToString(@"m\:ss");
        }

        private void StartWatcher()
        {
            string songsPath = _settingsService.Settings.SongsPath;
            if (!string.IsNullOrWhiteSpace(songsPath) && Directory.Exists(songsPath))
            {
                _watcherService.Start(songsPath);
            }
        }

        private void WatcherService_LibraryChanged(object? sender, EventArgs e)
        {
            // Debounced watcher event comes from a timer thread; marshal to UI via dispatcher.
            System.Windows.Application.Current?.Dispatcher?.InvokeAsync(async () =>
            {
                if (!IsScanning)
                {
                    ScanStatus = "Library changes detected. Refreshing index...";
                    await RescanLibraryAsync();
                }
            });
        }
    }
}
