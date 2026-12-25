using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReOSUnance.Models;
using ReOSUnance.Services;

namespace ReOSUnance.ViewModels
{
    public sealed partial class DeckViewModel : ViewModelBase, IDisposable
    {
        private readonly SettingsService _settingsService;
        private readonly DatabaseService _databaseService;
        private readonly OsuLibraryScanner _scanner;
        private readonly LibraryWatcherService _watcherService;
        private readonly AudioPlayerService _audioPlayerService;
        private readonly VaultService _vaultService;
        private readonly AudioRenderService _audioRenderService;
        private readonly FfmpegService _ffmpegService;
        private readonly DispatcherTimer _positionTimer;
        private List<Track> _allTracks = new List<Track>();
        private bool _isApplyingPreset;
        private bool _suppressSliderEvents;
        private CancellationTokenSource? _scanCts;
        private int _loadVersion;
        private string _loadedTrackKey = string.Empty;
        private double _appliedPitch;
        private double _appliedTempo = 1.0;
        private double _appliedPunch;
        private double _appliedReverb;
        private string _appliedPresetName = string.Empty;
        private readonly Random _random = new Random();
        private List<Track> _queue = new List<Track>();
        private int _queueIndex = -1;
        private bool _suppressAutoAdvance;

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
        private string nowPlayingTitleSecondary = string.Empty;

        [ObservableProperty]
        private string nowPlayingArtist = "Select a song from your osu! library";

        [ObservableProperty]
        private string nowPlayingDetails = "BPM -- â€¢ Mapper --";

        [ObservableProperty]
        private string nowPlayingBackgroundPath = string.Empty;

        [ObservableProperty]
        private bool isPlaying;

        public string PlayPauseButtonText => IsPlaying ? "⏸" : "▶";
        partial void OnIsPlayingChanged(bool value) => OnPropertyChanged(nameof(PlayPauseButtonText));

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
        private bool isRandomEnabled;

        [ObservableProperty]
        private bool isLoopEnabled;

        [ObservableProperty]
        private bool isAutoPlayEnabled;

        [ObservableProperty]
        private bool showVideoBackground = true;

        [ObservableProperty]
        private string currentVideoPath = string.Empty;

        [ObservableProperty]
        private string currentVideoFilename = string.Empty;

        [ObservableProperty]
        private int currentVideoStartMs;

        public bool HasVideoBackground => !string.IsNullOrWhiteSpace(CurrentVideoPath) && File.Exists(CurrentVideoPath);
        public bool ShouldShowVideoBackground => HasVideoBackground && ShowVideoBackground;

        partial void OnShowVideoBackgroundChanged(bool value) => OnPropertyChanged(nameof(ShouldShowVideoBackground));
        partial void OnCurrentVideoPathChanged(string value)
        {
            OnPropertyChanged(nameof(HasVideoBackground));
            OnPropertyChanged(nameof(ShouldShowVideoBackground));
        }

        [ObservableProperty]
        private string applyButtonText = "Apply to Beatmap (Ranked)";

        [ObservableProperty]
        private bool isApplying;

        [ObservableProperty]
        private string actionStatusMessage = string.Empty;

        public bool IsNotApplying => !IsApplying;

        public bool CanApplyCurrentPreset =>
            SelectedTrack != null && !IsApplying && !IsCurrentPresetSameAsApplied;

        private bool IsCurrentPresetSameAsApplied =>
            Math.Abs(PitchSemitones - _appliedPitch) < 0.01
            && Math.Abs(Tempo - _appliedTempo) < 0.001
            && Math.Abs(PunchPercent - _appliedPunch) < 0.01
            && Math.Abs(ReverbMixPercent - _appliedReverb) < 0.01;

        private static bool IsOriginalPresetValues(double pitch, double tempo, double punch, double reverb) =>
            Math.Abs(pitch) < 0.01
            && Math.Abs(tempo - 1.0) < 0.001
            && Math.Abs(punch) < 0.01
            && Math.Abs(reverb) < 0.01;

        partial void OnIsApplyingChanged(bool value)
        {
            OnPropertyChanged(nameof(IsNotApplying));
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
        }

        public bool IsUserSeeking { get; set; }

        public DeckViewModel(
            SettingsService settingsService,
            DatabaseService databaseService,
            OsuLibraryScanner scanner,
            LibraryWatcherService watcherService,
            AudioPlayerService audioPlayerService,
            VaultService vaultService,
            AudioRenderService audioRenderService,
            FfmpegService ffmpegService)
        {
            _settingsService = settingsService;
            _databaseService = databaseService;
            _scanner = scanner;
            _watcherService = watcherService;
            _audioPlayerService = audioPlayerService;
            _vaultService = vaultService;
            _audioRenderService = audioRenderService;
            _ffmpegService = ffmpegService;

            Volume = _settingsService.Settings.MasterVolume;
            _positionTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _positionTimer.Tick += PositionTimer_Tick;

            _watcherService.LibraryChanged += WatcherService_LibraryChanged;
            _audioPlayerService.PlaybackStopped += AudioPlayerService_PlaybackStopped;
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
            Log($"PlayPause clicked. loaded={_audioPlayerService.IsLoaded} selected={(SelectedTrack?.DisplayTitle ?? "null")}");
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
            _ = RefreshAppliedPresetStateAsync(value);
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
            if (value != null)
            {
                EnsureQueueForCurrentTrack();
                Log($"Selected: {value.DisplayTitle} | path={value.AudioFullPath} | exists={System.IO.File.Exists(value.AudioFullPath)}");
                string key = GetTrackKey(value);
                if (string.Equals(key, _loadedTrackKey, StringComparison.OrdinalIgnoreCase) && _audioPlayerService.IsLoaded)
                {
                    return;
                }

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

        partial void OnSelectedPresetChanged(AudioPreset? value)
        {
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
        }

        partial void OnPitchSemitonesChanged(double value)
        {
            if (_suppressSliderEvents)
            {
                return;
            }

            _audioPlayerService.SetPitch(value);
            MarkCustomIfNeeded();
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
        }

        partial void OnTempoChanged(double value)
        {
            if (_suppressSliderEvents)
            {
                return;
            }

            _audioPlayerService.SetTempo(value);
            MarkCustomIfNeeded();
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
        }

        partial void OnPunchPercentChanged(double value)
        {
            if (_suppressSliderEvents)
            {
                return;
            }

            _audioPlayerService.SetPunch(value);
            MarkCustomIfNeeded();
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
        }

        partial void OnReverbMixPercentChanged(double value)
        {
            if (_suppressSliderEvents)
            {
                return;
            }

            _audioPlayerService.SetReverbMix(value);
            MarkCustomIfNeeded();
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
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

        public void StopPlaybackForPath(string? path)
        {
            if (!_audioPlayerService.IsLoaded)
            {
                return;
            }

            bool shouldStop = string.IsNullOrWhiteSpace(path)
                || string.Equals(_audioPlayerService.CurrentPath, path, StringComparison.OrdinalIgnoreCase);
            if (shouldStop)
            {
                _loadVersion++;
                _suppressAutoAdvance = true; try { _audioPlayerService.StopAndDispose(); } finally { _suppressAutoAdvance = false; }
                _loadedTrackKey = string.Empty;
                IsPlaying = false;
                _positionTimer.Stop();
            }
        }

        public async Task RefreshFromCacheAsync()
        {
            _allTracks = await _databaseService.GetAllTracksAsync();
            ApplyFilter();

            if (SelectedTrack != null)
            {
                Track selected = SelectedTrack;
                Track? match = Tracks.FirstOrDefault(t =>
                    string.Equals(t.FolderPath, selected.FolderPath, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(t.AudioFilename, selected.AudioFilename, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    SelectedTrack = match;
                }
                UpdateNowPlaying(SelectedTrack);
            }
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
                    ScanStatus = "Library cache is empty. Set your osu!lazer data folder in Settings, then click Rescan.";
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
                ScanStatus = "osu!lazer data folder is not set or does not exist. Open Settings to configure it.";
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
                _allTracks = await _databaseService.GetAllTracksAsync();
                ApplyFilter();

                if (SelectedTrack != null)
                {
                    Track? selected = SelectedTrack;
                    SelectedTrack = Tracks.FirstOrDefault(t =>
                        string.Equals(t.FolderPath, selected.FolderPath, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(t.AudioFilename, selected.AudioFilename, StringComparison.OrdinalIgnoreCase));
                }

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
                    ContainsIgnoreCase(t.Title, query) ||
                    ContainsIgnoreCase(t.TitleUnicode, query) ||
                    ContainsIgnoreCase(t.Artist, query) ||
                    ContainsIgnoreCase(t.ArtistUnicode, query) ||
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

        private static string GetTrackKey(Track track)
        {
            return $"{track.FolderPath}|{track.AudioFilename}";
        }

        private async Task LoadAndPlayTrackAsync(Track track, bool forceReload = false)
        {
            int loadVersion = ++_loadVersion;
            string trackKey = GetTrackKey(track);
            try
            {
                Log($"LoadAndPlay start: {track.AudioFullPath}");
                if (string.IsNullOrWhiteSpace(track.AudioFullPath) || !File.Exists(track.AudioFullPath))
                {
                    ScanStatus = "Audio file is missing for this track.";
                    Log("LoadAndPlay missing file");
                    return;
                }

                if (forceReload && string.Equals(trackKey, _loadedTrackKey, StringComparison.OrdinalIgnoreCase) && _audioPlayerService.IsLoaded)
                {
                    _audioPlayerService.Seek(TimeSpan.Zero);
                    _audioPlayerService.Play();
                    IsPlaying = true;
                    UpdatePositionReadout();
                    _positionTimer.Start();
                    return;
                }

                await Task.Run(() => _audioPlayerService.LoadAsync(track.AudioFullPath, Volume));
                if (loadVersion != _loadVersion)
                {
                    Log("LoadAndPlay stale load ignored.");
                    return;
                }

                ApplyDspToPlayer();
                _audioPlayerService.Play();
                _loadedTrackKey = trackKey;
                IsPlaying = true;
                DurationSeconds = Math.Max(1, _audioPlayerService.TotalTime.TotalSeconds);
                UpdatePositionReadout();
                _positionTimer.Start();
                Log($"LoadAndPlay OK. duration={_audioPlayerService.TotalTime} playing={_audioPlayerService.IsPlaying} vol={Volume} providerVol={_audioPlayerService.Volume} deviceState=playing");
                _ = Task.Run(async () =>
                {
                    try
                    {
                        int watchedVersion = loadVersion;
                        await Task.Delay(1500);
                        if (watchedVersion != _loadVersion) return;
                        Log($"After1.5s pos={_audioPlayerService.CurrentTime} playing={_audioPlayerService.IsPlaying} loaded={_audioPlayerService.IsLoaded}");
                        await Task.Delay(2000);
                        if (watchedVersion != _loadVersion) return;
                        Log($"After3.5s pos={_audioPlayerService.CurrentTime} playing={_audioPlayerService.IsPlaying} loaded={_audioPlayerService.IsLoaded}");
                    }
                    catch (Exception ex)
                    {
                        Log("PosWatch ERROR: " + ex.Message);
                    }
                });
            }
            catch (Exception ex)
            {
                if (loadVersion != _loadVersion)
                {
                    return;
                }

                IsPlaying = false;
                _loadedTrackKey = string.Empty;
                ScanStatus = $"Could not play track: {ex.Message}";
                Log("LoadAndPlay ERROR: " + ex);
            }
        }

        private async Task RefreshAppliedPresetStateAsync(Track? track)
        {
            if (track == null)
            {
                ApplyStateToUi(string.Empty, 0, 1.0, 0, 0);
                return;
            }

            string key = GetTrackKey(track);
            try
            {
                string presetName = string.Empty;
                double pitch = 0;
                double tempo = 1.0;
                double punch = 0;
                double reverb = 0;

                if (track.IsModified)
                {
                    ModifiedTrackRecord? record = await _databaseService.GetModifiedTrackAsync(track.FolderPath, track.AudioFilename);
                    if (SelectedTrack == null || !string.Equals(GetTrackKey(SelectedTrack), key, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }

                    if (record != null)
                    {
                        presetName = record.PresetName ?? string.Empty;
                        pitch = record.PitchSemitones;
                        tempo = record.Tempo;
                        punch = record.PunchPercent;
                        reverb = 0; // not stored in ModifiedTrackRecord

                        AudioPreset? matchedPreset = Presets.FirstOrDefault(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase));
                        if (matchedPreset != null
                            && Math.Abs(matchedPreset.PitchSemitones - pitch) < 0.01
                            && Math.Abs(matchedPreset.Tempo - tempo) < 0.001
                            && Math.Abs(matchedPreset.PunchPercent - punch) < 0.01)
                        {
                            reverb = matchedPreset.ReverbMixPercent;
                        }
                    }
                    else
                    {
                        presetName = track.ActivePresetName ?? string.Empty;
                    }
                }

                if (SelectedTrack == null || !string.Equals(GetTrackKey(SelectedTrack), key, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                ApplyStateToUi(presetName, pitch, tempo, punch, reverb);
            }
            catch
            {
                // Keep UI responsive; apply button will still work.
            }
        }

        private void ApplyStateToUi(string presetName, double pitch, double tempo, double punch, double reverb)
        {
            _appliedPresetName = presetName ?? string.Empty;
            _appliedPitch = pitch;
            _appliedTempo = tempo;
            _appliedPunch = punch;
            _appliedReverb = reverb;

            _isApplyingPreset = true;
            _suppressSliderEvents = true;

            PitchSemitones = pitch;
            Tempo = tempo;
            PunchPercent = punch;
            ReverbMixPercent = reverb;

            AudioPreset? matching = null;
            if (!string.IsNullOrWhiteSpace(_appliedPresetName))
            {
                matching = Presets.FirstOrDefault(p => string.Equals(p.Name, _appliedPresetName, StringComparison.OrdinalIgnoreCase));
            }

            if (matching == null)
            {
                matching = Presets.FirstOrDefault(p =>
                    Math.Abs(p.PitchSemitones - pitch) < 0.01 &&
                    Math.Abs(p.Tempo - tempo) < 0.001 &&
                    Math.Abs(p.PunchPercent - punch) < 0.01 &&
                    Math.Abs(p.ReverbMixPercent - reverb) < 0.01);
            }

            if (matching == null && Math.Abs(pitch) < 0.01 && Math.Abs(tempo - 1.0) < 0.001 && Math.Abs(punch) < 0.01 && Math.Abs(reverb) < 0.01)
            {
                matching = Presets.FirstOrDefault(p => string.Equals(p.Name, "Original", StringComparison.OrdinalIgnoreCase));
            }

            SelectedPreset = matching;

            _suppressSliderEvents = false;
            _isApplyingPreset = false;

            ApplyDspToPlayer();
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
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
            OnPropertyChanged(nameof(CanApplyCurrentPreset));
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
                NowPlayingTitleSecondary = string.Empty;
                NowPlayingArtist = "Select a song from your osu! library";
                NowPlayingDetails = "BPM • Mapper";
                NowPlayingBackgroundPath = string.Empty;
                CurrentVideoPath = string.Empty;
                CurrentVideoFilename = string.Empty;
                CurrentVideoStartMs = 0;
                IsModifiedSelectedTrack = false;
                ApplyButtonText = "Apply to Beatmap (Ranked)";
                return;
            }

            NowPlayingTitle = track.DisplayTitle;
            NowPlayingTitleSecondary = track.DisplayTitleSecondary;
            NowPlayingArtist = track.DisplayArtist;
            NowPlayingDetails = $"{track.DisplayBpm} • {track.DisplayMapper}";
            NowPlayingBackgroundPath = track.BackgroundFullPath;
            CurrentVideoPath = track.VideoFullPath ?? string.Empty;
            CurrentVideoFilename = track.VideoFilename ?? string.Empty;
            CurrentVideoStartMs = track.VideoStartMs;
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
            string songsPath = AppPaths.ResolveLazerDataPath(_settingsService.Settings.SongsPath);
            if (!string.IsNullOrWhiteSpace(songsPath) && Directory.Exists(songsPath))
            {
                _watcherService.Start(songsPath);
            }
        }

                private void AudioPlayerService_PlaybackStopped(object? sender, EventArgs e)
        {
            System.Windows.Application.Current?.Dispatcher?.InvokeAsync(() =>
            {
                if (_suppressAutoAdvance) return;

                TimeSpan total = _audioPlayerService.TotalTime;
                TimeSpan current = _audioPlayerService.CurrentTime;
                bool endedNaturally = total.TotalSeconds > 1 && (total - current).TotalSeconds <= 2.0;
                if (!endedNaturally) return;

                if (IsLoopEnabled)
                {
                    if (SelectedTrack != null)
                    {
                        _ = LoadAndPlayTrackAsync(SelectedTrack, forceReload: true);
                    }
                    return;
                }

                if (!IsAutoPlayEnabled) return;

                EnsureQueueForCurrentTrack();
                NextTrack(auto: true);
            });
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

        [RelayCommand]
        private async Task ApplyOrRestoreCurrentTrack()
        {
            if (SelectedTrack == null || IsApplying)
            {
                return;
            }

            if (SelectedTrack.IsModified)
            {
                await RestoreSelectedTrackAsync();
            }
            else
            {
                await ApplySelectedTrackAsync();
            }
        }

        [RelayCommand]
        private async Task ApplyCurrentPreset()
        {
            if (SelectedTrack == null || IsApplying)
            {
                return;
            }

            await ApplySelectedTrackAsync();
        }

        [RelayCommand]
        private async Task RestoreOriginal()
        {
            if (SelectedTrack == null || IsApplying || !SelectedTrack.IsModified)
            {
                return;
            }

            await RestoreSelectedTrackAsync();
        }

        private async Task ApplySelectedTrackAsync()
        {
            if (SelectedTrack == null)
            {
                return;
            }

            string ffmpegPath = _settingsService.Settings.FfmpegPath;
            if (string.IsNullOrWhiteSpace(ffmpegPath) || !File.Exists(ffmpegPath))
            {
                FfmpegService.FfmpegStatus status = await _ffmpegService.ProbeAsync(ffmpegPath);
                if (!status.IsAvailable)
                {
                    ActionStatusMessage = "FFmpeg not found. Open Settings and configure ffmpeg.exe before applying.";
                    ScanStatus = ActionStatusMessage;
                    return;
                }

                ffmpegPath = status.ResolvedPath;
                _settingsService.Settings.FfmpegPath = ffmpegPath;
                await _settingsService.SaveAsync();
            }

            Track track = SelectedTrack;
            AudioPreset preset = new AudioPreset
            {
                Name = SelectedPreset?.Name ?? "Custom",
                PitchSemitones = PitchSemitones,
                Tempo = Tempo,
                PunchPercent = PunchPercent,
                ReverbMixPercent = ReverbMixPercent,
                IsBuiltIn = false
            };

            // If user sets sliders back to original on a modified track, restore the real original file.
            if (track.IsModified && IsOriginalPresetValues(preset.PitchSemitones, preset.Tempo, preset.PunchPercent, preset.ReverbMixPercent))
            {
                await RestoreSelectedTrackAsync();
                return;
            }

            // No-op for unmodified tracks already at original.
            if (!track.IsModified && IsOriginalPresetValues(preset.PitchSemitones, preset.Tempo, preset.PunchPercent, preset.ReverbMixPercent))
            {
                ActionStatusMessage = "Track is already at original settings.";
                return;
            }

            bool proceed = true;
            while (proceed)
            {
                try
                {
                    IsApplying = true;
                    ActionStatusMessage = "Rendering preset and applying to beatmap audio...";
                    ScanStatus = ActionStatusMessage;

                    // If we are currently previewing this same file, stop playback to avoid file lock.
                    if (_audioPlayerService.IsLoaded && string.Equals(_audioPlayerService.CurrentPath, track.AudioFullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        _loadVersion++;
                        _suppressAutoAdvance = true; try { _audioPlayerService.StopAndDispose(); } finally { _suppressAutoAdvance = false; }
                        _loadedTrackKey = string.Empty;
                        IsPlaying = false;
                        _positionTimer.Stop();
                    }

                    FfmpegService.FfmpegStatus ffmpegStatus = await _ffmpegService.ProbeAsync(ffmpegPath);
                    bool supportsRubberband = ffmpegStatus.SupportsRubberband;
                    string resolvedFfmpeg = ffmpegStatus.IsAvailable ? ffmpegStatus.ResolvedPath : ffmpegPath;

                    await Task.Run(async () =>
                    {
                        ModifiedTrackRecord backup = await _vaultService.EnsureBackupAsync(track);
                        await _audioRenderService.RenderFileAsync(backup.VaultPath, track.AudioFullPath, preset, resolvedFfmpeg, supportsRubberband, CancellationToken.None);

                        backup.PresetName = preset.Name;
                        backup.PitchSemitones = preset.PitchSemitones;
                        backup.Tempo = preset.Tempo;
                        backup.PunchPercent = preset.PunchPercent;
                        backup.ModifiedUtc = DateTime.UtcNow;
                        backup.DisplayName = $"{track.DisplayArtist} - {track.DisplayTitle}";
                        await _databaseService.UpsertModifiedTrackAsync(backup);
                        await _databaseService.SetTrackModifiedStateAsync(track.FolderPath, track.AudioFilename, true, preset.Name);
                    });

                    track.IsModified = true;
                    track.ActivePresetName = preset.Name;
                    _appliedPresetName = preset.Name;
                    _appliedPitch = preset.PitchSemitones;
                    _appliedTempo = preset.Tempo;
                    _appliedPunch = preset.PunchPercent;
                    _appliedReverb = preset.ReverbMixPercent;
                    UpdateTrackInCollections(track);
                    UpdateNowPlaying(track);
                    OnPropertyChanged(nameof(CanApplyCurrentPreset));

                    ActionStatusMessage = "Done! Reload the map in osu!lazer (re-enter the song or restart playback) to hear the change.";
                    ScanStatus = ActionStatusMessage;
                    return;
                }
                catch (FileNotFoundException ex)
                {
                    IsApplying = false;
                    ActionStatusMessage = $"Apply failed: {ex.Message}";
                    ScanStatus = ActionStatusMessage;
                    System.Windows.MessageBox.Show(ex.Message, "ReOSUnance - Apply Failed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
                catch (IOException ex) when (IsFileLock(ex))
                {
                    IsApplying = false;
                    bool retry = AskRetry($"The audio file is locked (osu! may be using it).\n\n{ex.Message}\n\nClose osu! or wait, then retry.");
                    if (!retry)
                    {
                        ActionStatusMessage = "Apply canceled because the file is locked.";
                        ScanStatus = ActionStatusMessage;
                        return;
                    }
                }
                catch (IOException ex)
                {
                    IsApplying = false;
                    ActionStatusMessage = $"Apply failed: {ex.Message}";
                    ScanStatus = ActionStatusMessage;
                    System.Windows.MessageBox.Show(ex.Message, "ReOSUnance - Apply Failed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
                catch (Exception ex)
                {
                    IsApplying = false;
                    ActionStatusMessage = $"Apply failed: {ex.Message}";
                    ScanStatus = ActionStatusMessage;
                    return;
                }
                finally
                {
                    IsApplying = false;
                }
            }
        }

        private async Task RestoreSelectedTrackAsync()
        {
            if (SelectedTrack == null)
            {
                return;
            }

            Track track = SelectedTrack;
            bool proceed = true;
            while (proceed)
            {
                try
                {
                    IsApplying = true;
                    ActionStatusMessage = "Restoring original audio from Vault...";
                    ScanStatus = ActionStatusMessage;

                    if (_audioPlayerService.IsLoaded && string.Equals(_audioPlayerService.CurrentPath, track.AudioFullPath, StringComparison.OrdinalIgnoreCase))
                    {
                        _loadVersion++;
                        _suppressAutoAdvance = true; try { _audioPlayerService.StopAndDispose(); } finally { _suppressAutoAdvance = false; }
                        _loadedTrackKey = string.Empty;
                        IsPlaying = false;
                        _positionTimer.Stop();
                    }

                    ModifiedTrackRecord? record = await _databaseService.GetModifiedTrackAsync(track.FolderPath, track.AudioFilename);
                    if (record == null)
                    {
                        track.IsModified = false;
                        track.ActivePresetName = string.Empty;
                        _appliedPresetName = string.Empty;
                        _appliedPitch = 0;
                        _appliedTempo = 1.0;
                        _appliedPunch = 0;
                        _appliedReverb = 0;
                        UpdateTrackInCollections(track);
                        UpdateNowPlaying(track);
                        OnPropertyChanged(nameof(CanApplyCurrentPreset));
                        ActionStatusMessage = "No vault record found for this track.";
                        ScanStatus = ActionStatusMessage;
                        return;
                    }

                    await Task.Run(() => _vaultService.RestoreAsync(record));

                    track.IsModified = false;
                    track.ActivePresetName = string.Empty;
                    _appliedPresetName = string.Empty;
                    _appliedPitch = 0;
                    _appliedTempo = 1.0;
                    _appliedPunch = 0;
                    _appliedReverb = 0;
                    UpdateTrackInCollections(track);
                    UpdateNowPlaying(track);
                    OnPropertyChanged(nameof(CanApplyCurrentPreset));

                    ActionStatusMessage = "Original audio restored. Reload the map in osu!lazer to hear the change.";
                    ScanStatus = ActionStatusMessage;
                    return;
                }
                catch (FileNotFoundException ex)
                {
                    IsApplying = false;
                    await _databaseService.DeleteModifiedTrackAsync(track.FolderPath, track.AudioFilename);
                    await _databaseService.SetTrackModifiedStateAsync(track.FolderPath, track.AudioFilename, false, string.Empty);
                    track.IsModified = false;
                    track.ActivePresetName = string.Empty;
                    _appliedPresetName = string.Empty;
                    _appliedPitch = 0;
                    _appliedTempo = 1.0;
                    _appliedPunch = 0;
                    _appliedReverb = 0;
                    UpdateTrackInCollections(track);
                    UpdateNowPlaying(track);
                    OnPropertyChanged(nameof(CanApplyCurrentPreset));
                    ActionStatusMessage = $"Restore failed: {ex.Message} Stale vault record was removed.";
                    ScanStatus = ActionStatusMessage;
                    System.Windows.MessageBox.Show(ActionStatusMessage, "ReOSUnance - Restore Failed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
                catch (IOException ex) when (IsFileLock(ex))
                {
                    IsApplying = false;
                    bool retry = AskRetry($"The audio file is locked (osu! may be using it).\n\n{ex.Message}\n\nClose osu! or wait, then retry.");
                    if (!retry)
                    {
                        ActionStatusMessage = "Restore canceled because the file is locked.";
                        ScanStatus = ActionStatusMessage;
                        return;
                    }
                }
                catch (IOException ex)
                {
                    IsApplying = false;
                    ActionStatusMessage = $"Restore failed: {ex.Message}";
                    ScanStatus = ActionStatusMessage;
                    System.Windows.MessageBox.Show(ex.Message, "ReOSUnance - Restore Failed", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
                catch (Exception ex)
                {
                    IsApplying = false;
                    ActionStatusMessage = $"Restore failed: {ex.Message}";
                    ScanStatus = ActionStatusMessage;
                    return;
                }
                finally
                {
                    IsApplying = false;
                }
            }
        }

                [RelayCommand]
        private void ShufflePlay()
        {
            List<Track> source = Tracks.Count > 0 ? Tracks.ToList() : _allTracks;
            if (source.Count == 0) return;
            IsRandomEnabled = true;
            Track start = SelectedTrack ?? source[_random.Next(source.Count)];
            _queue = BuildQueue(start);
            _queueIndex = 0;
            PlayQueueIndex();
        }

        [RelayCommand]
        private void NextTrack()
        {
            NextTrack(auto: false);
        }

        private void NextTrack(bool auto)
        {
            EnsureQueueForCurrentTrack();
            if (_queue.Count == 0)
            {
                List<Track> source = Tracks.Count > 0 ? Tracks.ToList() : _allTracks;
                if (source.Count == 0) return;
                Track start = SelectedTrack ?? source[0];
                _queue = BuildQueue(start);
                _queueIndex = 0;
            }

            if (_queueIndex < 0 || _queueIndex >= _queue.Count)
            {
                _queueIndex = 0;
            }

            if (_queueIndex < _queue.Count - 1)
            {
                _queueIndex++;
                PlayQueueIndex();
            }
            else if (_queue.Count > 0)
            {
                // End of queue: wrap for manual next/random navigation.
                _queueIndex = 0;
                PlayQueueIndex();
            }
        }

        [RelayCommand]
        private void PreviousTrack()
        {
            EnsureQueueForCurrentTrack();
            if (_queue.Count == 0) return;

            if (_audioPlayerService.CurrentTime.TotalSeconds > 3)
            {
                _audioPlayerService.Seek(TimeSpan.Zero);
                UpdatePositionReadout();
                return;
            }

            if (_queueIndex > 0)
            {
                _queueIndex--;
                PlayQueueIndex();
            }
            else if (_queue.Count > 0)
            {
                _queueIndex = _queue.Count - 1;
                PlayQueueIndex();
            }
        }

        [RelayCommand]
        private void ToggleLoop()
        {
            IsLoopEnabled = !IsLoopEnabled;
        }

        [RelayCommand]
        private void ToggleAutoPlay()
        {
            IsAutoPlayEnabled = !IsAutoPlayEnabled;
        }

        [RelayCommand]
        private void ToggleRandom()
        {
            IsRandomEnabled = !IsRandomEnabled;
            if (SelectedTrack != null)
            {
                _queue = BuildQueue(SelectedTrack);
                _queueIndex = 0;
            }
        }

        [RelayCommand]
        private void ToggleVideoBackground()
        {
            ShowVideoBackground = !ShowVideoBackground;
        }

                private List<Track> BuildQueue(Track start)
        {
            List<Track> source = _allTracks.Count > 0 ? _allTracks.ToList() : Tracks.ToList();
            if (source.Count == 0) return new List<Track> { start };

            if (!IsRandomEnabled)
            {
                List<Track> ordered = source
                    .OrderBy(t => t.DisplayTitle, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.DisplayArtist, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                // Ensure start exists in queue
                if (!ordered.Any(t => SameTrack(t, start)))
                {
                    ordered.Insert(0, start);
                }
                return ordered;
            }

            List<Track> queue = new List<Track> { start };
            List<Track> rest = source.Where(t => !SameTrack(t, start)).ToList();
            for (int i = rest.Count - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                (rest[i], rest[j]) = (rest[j], rest[i]);
            }
            queue.AddRange(rest);
            return queue;
        }

                private void PlayQueueIndex()
        {
            if (_queueIndex < 0 || _queueIndex >= _queue.Count) return;
            Track track = _queue[_queueIndex];
            if (ReferenceEquals(SelectedTrack, track))
            {
                // Same selection won't trigger OnSelectedTrackChanged; force reload/play.
                _ = LoadAndPlayTrackAsync(track, forceReload: true);
            }
            else
            {
                SelectedTrack = track; // OnSelectedTrackChanged will load/play
            }
        }

        private void EnsureQueueForCurrentTrack()
        {
            Track? current = SelectedTrack;
            if (current == null) return;

            if (_queue.Count == 0)
            {
                _queue = BuildQueue(current);
                _queueIndex = 0;
                return;
            }

            int idx = _queue.FindIndex(t => SameTrack(t, current));
            if (idx >= 0)
            {
                _queueIndex = idx;
            }
            else
            {
                _queue = BuildQueue(current);
                _queueIndex = 0;
            }
        }
        private static bool SameTrack(Track a, Track b)
        {
            return string.Equals(a.FolderPath, b.FolderPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.AudioFilename, b.AudioFilename, StringComparison.OrdinalIgnoreCase);
        }

        private void UpdateTrackInCollections(Track track)
        {
            for (int i = 0; i < _allTracks.Count; i++)
            {
                if (string.Equals(_allTracks[i].FolderPath, track.FolderPath, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_allTracks[i].AudioFilename, track.AudioFilename, StringComparison.OrdinalIgnoreCase))
                {
                    _allTracks[i].IsModified = track.IsModified;
                    _allTracks[i].ActivePresetName = track.ActivePresetName;
                    break;
                }
            }

            Track? visibleMatch = Tracks.FirstOrDefault(t =>
                string.Equals(t.FolderPath, track.FolderPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(t.AudioFilename, track.AudioFilename, StringComparison.OrdinalIgnoreCase));
            if (visibleMatch != null)
            {
                visibleMatch.IsModified = track.IsModified;
                visibleMatch.ActivePresetName = track.ActivePresetName;
            }

            if (SelectedTrack != null
                && string.Equals(SelectedTrack.FolderPath, track.FolderPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(SelectedTrack.AudioFilename, track.AudioFilename, StringComparison.OrdinalIgnoreCase))
            {
                SelectedTrack.IsModified = track.IsModified;
                SelectedTrack.ActivePresetName = track.ActivePresetName;
            }
            else if (visibleMatch != null)
            {
                SelectedTrack = visibleMatch;
            }
        }

        private static bool AskRetry(string message)
        {
            System.Windows.MessageBoxResult result = System.Windows.MessageBox.Show(
                message,
                "ReOSUnance - File Locked",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning);
            return result == System.Windows.MessageBoxResult.Yes;
        }

        private static bool IsFileLock(IOException ex)
        {
            int hr = ex.HResult & 0xFFFF;
            return hr == 32 || hr == 33;
        }

        private static void Log(string msg)
        {
            try
            {
                string logPath = System.IO.Path.Combine(AppPaths.AppDataRoot, "debug.log");
                System.IO.File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + Environment.NewLine);
            }
            catch
            {
                // Never fail playback because of logging.
            }
        }

        public void Dispose()
        {
            _positionTimer.Stop();
            _positionTimer.Tick -= PositionTimer_Tick;
            _watcherService.LibraryChanged -= WatcherService_LibraryChanged;
            _watcherService.Dispose();

            _scanCts?.Cancel();
            _scanCts?.Dispose();
            _scanCts = null;

            _audioPlayerService.Dispose();
        }
    }
}


















