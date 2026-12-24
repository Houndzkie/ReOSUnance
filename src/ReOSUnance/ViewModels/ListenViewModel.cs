using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReOSUnance.Models;
using ReOSUnance.Services;

namespace ReOSUnance.ViewModels
{
    public sealed partial class ListenViewModel : ViewModelBase, IDisposable
    {
        private readonly DatabaseService _databaseService;
        private readonly AudioPlayerService _audioPlayerService;
        private readonly Random _random = new Random();
        private List<Track> _allTracks = new List<Track>();
        private List<Track> _queue = new List<Track>();
        private int _queueIndex = -1;
        private bool _isLoadingTrack;

        [ObservableProperty]
        private ObservableCollection<Track> tracks = new ObservableCollection<Track>();

        [ObservableProperty]
        private Track? selectedTrack;

        [ObservableProperty]
        private string searchText = string.Empty;

        [ObservableProperty]
        private string statusMessage = "Load your library, then press Shuffle Play.";

        [ObservableProperty]
        private bool isShuffleEnabled = true;

        [ObservableProperty]
        private bool isRepeatEnabled;

        [ObservableProperty]
        private string nowPlaying = "Nothing playing";

        [ObservableProperty]
        private string nowPlayingTitle = "Nothing playing";

        [ObservableProperty]
        private string nowPlayingArtist = "Listen mode";

        [ObservableProperty]
        private string nowPlayingBackgroundPath = string.Empty;

        [ObservableProperty]
        private bool showVideoBackground = true;

        [ObservableProperty]
        private string currentVideoPath = string.Empty;

        public bool HasVideoBackground => !string.IsNullOrWhiteSpace(CurrentVideoPath) && File.Exists(CurrentVideoPath);
        public bool ShouldShowVideoBackground => HasVideoBackground && ShowVideoBackground;
        partial void OnShowVideoBackgroundChanged(bool value) => OnPropertyChanged(nameof(ShouldShowVideoBackground));
        partial void OnCurrentVideoPathChanged(string value) { OnPropertyChanged(nameof(HasVideoBackground)); OnPropertyChanged(nameof(ShouldShowVideoBackground)); }

        private readonly Action<Track>? _onTrackPlayed;

        public ListenViewModel(DatabaseService databaseService, AudioPlayerService audioPlayerService, Action<Track>? onTrackPlayed = null)
        {
            _databaseService = databaseService;
            _audioPlayerService = audioPlayerService;
            _onTrackPlayed = onTrackPlayed;
            _audioPlayerService.PlaybackStopped += AudioPlayerService_PlaybackStopped;
        }

        public async Task RefreshAsync()
        {
            _allTracks = await _databaseService.GetAllTracksAsync();
            ApplyFilter();
            if (_allTracks.Count == 0)
            {
                StatusMessage = "No tracks found. Scan your osu!lazer library in Deck Mode first.";
            }
            else
            {
                StatusMessage = $"{_allTracks.Count} tracks ready. Shuffle Play for a random vibe.";
            }
        }

        partial void OnSearchTextChanged(string value)
        {
            ApplyFilter();
        }

        [RelayCommand]
        private void PlaySelected()
        {
            if (SelectedTrack == null)
            {
                return;
            }

            _queue = BuildQueue(SelectedTrack);
            _queueIndex = 0;
            PlayCurrent();
        }

        [RelayCommand]
        private void ShufflePlay()
        {
            List<Track> source = Tracks.Count > 0 ? Tracks.ToList() : _allTracks;
            if (source.Count == 0)
            {
                StatusMessage = "No tracks to play. Scan your library first.";
                return;
            }

            Track start = source[_random.Next(source.Count)];
            _queue = BuildQueue(start);
            _queueIndex = 0;
            PlayCurrent();
        }

        [RelayCommand]
        private void Next()
        {
            if (_queue.Count == 0)
            {
                ShufflePlay();
                return;
            }

            if (_queueIndex < _queue.Count - 1)
            {
                _queueIndex++;
                PlayCurrent();
            }
            else if (IsRepeatEnabled && _queue.Count > 0)
            {
                _queueIndex = 0;
                PlayCurrent();
            }
            else
            {
                StatusMessage = "End of queue. Turn on Repeat or press Shuffle Play.";
            }
        }

        [RelayCommand]
        private void Previous()
        {
            if (_queue.Count == 0)
            {
                return;
            }

            if (_audioPlayerService.CurrentTime.TotalSeconds > 3)
            {
                _audioPlayerService.Seek(TimeSpan.Zero);
                return;
            }

            if (_queueIndex > 0)
            {
                _queueIndex--;
                PlayCurrent();
            }
        }

        [RelayCommand]
        private void ToggleShuffle()
        {
            IsShuffleEnabled = !IsShuffleEnabled;
            StatusMessage = IsShuffleEnabled ? "Shuffle is on." : "Shuffle is off.";
        }

        [RelayCommand]
        private void ToggleRepeat()
        {
            IsRepeatEnabled = !IsRepeatEnabled;
            StatusMessage = IsRepeatEnabled ? "Repeat is on." : "Repeat is off.";
        }

        private List<Track> BuildQueue(Track start)
        {
            List<Track> source = _allTracks.Count > 0 ? _allTracks.ToList() : Tracks.ToList();
            if (source.Count == 0)
            {
                return new List<Track> { start };
            }

            List<Track> queue = new List<Track>();
            queue.Add(start);

            List<Track> rest = source
                .Where(t => !SameTrack(t, start))
                .ToList();

            if (IsShuffleEnabled)
            {
                // Fisher-Yates shuffle
                for (int i = rest.Count - 1; i > 0; i--)
                {
                    int j = _random.Next(i + 1);
                    (rest[i], rest[j]) = (rest[j], rest[i]);
                }
            }

            queue.AddRange(rest);
            return queue;
        }

        private void PlayCurrent()
        {
            if (_queueIndex < 0 || _queueIndex >= _queue.Count)
            {
                return;
            }

            Track track = _queue[_queueIndex];
            try
            {
                if (string.IsNullOrWhiteSpace(track.AudioFullPath) || !File.Exists(track.AudioFullPath))
                {
                    StatusMessage = $"Missing audio: {track.DisplayTitle}";
                    // Try next automatically.
                    if (_queueIndex < _queue.Count - 1)
                    {
                        _queueIndex++;
                        PlayCurrent();
                    }
                    return;
                }

                _audioPlayerService.StopAndDispose();
                _audioPlayerService.LoadAsync(track.AudioFullPath, _audioPlayerService.Volume).GetAwaiter().GetResult();
                // Listen mode should play the file as-is (saved/applied audio) without Deck DSP preview effects.
                _audioPlayerService.SetPitch(0);
                _audioPlayerService.SetTempo(1.0);
                _audioPlayerService.SetPunch(0);
                _audioPlayerService.SetReverbMix(0);
                _audioPlayerService.Play();
                CurrentVideoPath = track.VideoFullPath ?? string.Empty;
                NowPlaying = $"{track.DisplayArtist} - {track.DisplayTitle}";
                NowPlayingTitle = track.DisplayTitle;
                NowPlayingArtist = track.DisplayArtist;
                NowPlayingBackgroundPath = track.BackgroundFullPath ?? string.Empty;
                StatusMessage = $"Playing: {NowPlaying}";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Could not play track: {ex.Message}";
            }
        }

        private void AudioPlayerService_PlaybackStopped(object? sender, EventArgs e)
        {
            // Auto-advance only when we have an active queue and playback naturally ended.
            // If the user manually stopped, CurrentTime may be at start; still safe to advance in listen mode.
            System.Windows.Application.Current?.Dispatcher?.InvokeAsync(() =>
            {
                if (_queue.Count == 0 || _queueIndex < 0)
                {
                    return;
                }

                // If near end, advance.
                TimeSpan remaining = _audioPlayerService.TotalTime - _audioPlayerService.CurrentTime;
                if (_audioPlayerService.TotalTime.TotalSeconds > 1 && remaining.TotalSeconds <= 2)
                {
                    Next();
                }
            });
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

        private static bool SameTrack(Track a, Track b)
        {
            return string.Equals(a.FolderPath, b.FolderPath, StringComparison.OrdinalIgnoreCase)
                && string.Equals(a.AudioFilename, b.AudioFilename, StringComparison.OrdinalIgnoreCase);
        }

        public void Dispose()
        {
            _audioPlayerService.PlaybackStopped -= AudioPlayerService_PlaybackStopped;
        }
    }
}




