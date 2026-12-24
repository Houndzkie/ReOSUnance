using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReOSUnance.Services;

namespace ReOSUnance.ViewModels
{
    public sealed partial class MainViewModel : ViewModelBase, IDisposable
    {
        private readonly SettingsService _settingsService;
        private readonly DatabaseService _databaseService;
        private readonly FfmpegService _ffmpegService;

        public DeckViewModel Deck { get; }
        public SettingsViewModel Settings { get; }
        public VaultViewModel Vault { get; }
        public ListenViewModel Listen { get; }

        [ObservableProperty]
        private ViewModelBase currentView;

        [ObservableProperty]
        private string currentPageTitle = "Deck Mode";

        [ObservableProperty]
        private string osuStatusText = "osu! Songs: not configured";

        [ObservableProperty]
        private string ffmpegStatusText = "FFmpeg: checking...";

        public bool IsListenActive => ReferenceEquals(CurrentView, Listen);

        private bool _isSyncingNowPlaying;
        private string _activeNowPlayingTitle = "No track selected";
        public string ActiveNowPlayingTitle { get => _activeNowPlayingTitle; private set { if (_activeNowPlayingTitle != value) { _activeNowPlayingTitle = value; OnPropertyChanged(); } } }
        private string _activeNowPlayingArtist = "Select a song from your osu! library";
        public string ActiveNowPlayingArtist { get => _activeNowPlayingArtist; private set { if (_activeNowPlayingArtist != value) { _activeNowPlayingArtist = value; OnPropertyChanged(); } } }
        private string _activeNowPlayingBackgroundPath = string.Empty;
        public string ActiveNowPlayingBackgroundPath { get => _activeNowPlayingBackgroundPath; private set { if (_activeNowPlayingBackgroundPath != value) { _activeNowPlayingBackgroundPath = value; OnPropertyChanged(); } } }

        public MainViewModel()
        {
            _settingsService = new SettingsService();
            _databaseService = new DatabaseService();
            _ffmpegService = new FfmpegService();

            OsuLibraryScanner scanner = new OsuLibraryScanner();
            LibraryWatcherService watcher = new LibraryWatcherService();
            AudioPlayerService audio = new AudioPlayerService();
            VaultService vault = new VaultService(_databaseService);
            AudioRenderService render = new AudioRenderService(_ffmpegService);

            Deck = new DeckViewModel(_settingsService, _databaseService, scanner, watcher, audio, vault, render, _ffmpegService);
            Settings = new SettingsViewModel(_settingsService, _ffmpegService, OnSongsPathChanged);
            Vault = new VaultViewModel(_databaseService, vault, Deck.StopPlaybackForPath);
            Listen = new ListenViewModel(_databaseService, audio);

            Deck.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DeckViewModel.NowPlayingTitle) || e.PropertyName == nameof(DeckViewModel.NowPlayingArtist) || e.PropertyName == nameof(DeckViewModel.NowPlayingBackgroundPath))
                    SyncNowPlayingFromDeck();
            };
            Listen.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ListenViewModel.NowPlayingTitle) || e.PropertyName == nameof(ListenViewModel.NowPlayingArtist) || e.PropertyName == nameof(ListenViewModel.NowPlayingBackgroundPath))
                    SyncNowPlayingFromListen();
            };

            currentView = Deck;
        }

        public async Task InitializeAsync()
        {
            await _settingsService.LoadAsync();
            await _databaseService.InitializeAsync();
            await Settings.InitializeAsync();
            await Deck.InitializeAsync();
            await Vault.RefreshAsync();
            UpdateStatusBadges();
        }

        [RelayCommand]
        private async Task NavigateDeck()
        {
            await Deck.RefreshFromCacheAsync();
            CurrentView = Deck;
            CurrentPageTitle = "Deck Mode";
        }

        [RelayCommand]
        private async Task NavigateVault()
        {
            await Vault.RefreshAsync();
            CurrentView = Vault;
            CurrentPageTitle = "Modified Vault";
        }

        [RelayCommand]
        private async Task NavigateListen()
        {
            await Listen.RefreshAsync();
            CurrentView = Listen;
            CurrentPageTitle = "Listen";
        }

        [RelayCommand]
        private void NavigateSettings()
        {
            CurrentView = Settings;
            CurrentPageTitle = "Settings";
            UpdateStatusBadges();
            OnPropertyChanged(nameof(IsListenActive));
        }

        private void SyncNowPlayingFromDeck()
        {
            if (_isSyncingNowPlaying) return;
            if (string.IsNullOrWhiteSpace(Deck.NowPlayingTitle) || Deck.NowPlayingTitle == "No track selected") return;

            try
            {
                _isSyncingNowPlaying = true;
                ActiveNowPlayingTitle = Deck.NowPlayingTitle;
                ActiveNowPlayingArtist = Deck.NowPlayingArtist;
                ActiveNowPlayingBackgroundPath = Deck.NowPlayingBackgroundPath;

                // Keep Listen view visuals in sync with the same current song.
                if (Listen.NowPlayingTitle != Deck.NowPlayingTitle) Listen.NowPlayingTitle = Deck.NowPlayingTitle;
                if (Listen.NowPlayingArtist != Deck.NowPlayingArtist) Listen.NowPlayingArtist = Deck.NowPlayingArtist;
                if (Listen.NowPlayingBackgroundPath != Deck.NowPlayingBackgroundPath) Listen.NowPlayingBackgroundPath = Deck.NowPlayingBackgroundPath;
                if (Listen.CurrentVideoPath != Deck.CurrentVideoPath) Listen.CurrentVideoPath = Deck.CurrentVideoPath;
                if (Listen.NowPlaying != $"{Deck.NowPlayingArtist} - {Deck.NowPlayingTitle}") Listen.NowPlaying = $"{Deck.NowPlayingArtist} - {Deck.NowPlayingTitle}";
            }
            finally
            {
                _isSyncingNowPlaying = false;
            }
        }

        private void SyncNowPlayingFromListen()
        {
            if (_isSyncingNowPlaying) return;
            if (string.IsNullOrWhiteSpace(Listen.NowPlayingTitle) || Listen.NowPlayingTitle == "Nothing playing") return;

            try
            {
                _isSyncingNowPlaying = true;
                ActiveNowPlayingTitle = Listen.NowPlayingTitle;
                ActiveNowPlayingArtist = Listen.NowPlayingArtist;
                ActiveNowPlayingBackgroundPath = Listen.NowPlayingBackgroundPath;

                // Keep Deck visuals in sync with the same current song.
                if (Deck.NowPlayingTitle != Listen.NowPlayingTitle) Deck.NowPlayingTitle = Listen.NowPlayingTitle;
                if (Deck.NowPlayingArtist != Listen.NowPlayingArtist) Deck.NowPlayingArtist = Listen.NowPlayingArtist;
                if (Deck.NowPlayingBackgroundPath != Listen.NowPlayingBackgroundPath) Deck.NowPlayingBackgroundPath = Listen.NowPlayingBackgroundPath;
                if (Deck.CurrentVideoPath != Listen.CurrentVideoPath) Deck.CurrentVideoPath = Listen.CurrentVideoPath;
            }
            finally
            {
                _isSyncingNowPlaying = false;
            }
        }

        private void OnSongsPathChanged(string path)
        {
            UpdateStatusBadges();
            Deck.HandleSongsPathChanged(path);
        }

        partial void OnCurrentViewChanged(ViewModelBase value)
        {
            OnPropertyChanged(nameof(IsListenActive));
        }

        private void UpdateStatusBadges()
        {
            string songsPath = _settingsService.Settings.SongsPath;
            OsuStatusText = string.IsNullOrWhiteSpace(songsPath)
                ? "osu!lazer: not configured"
                : $"osu!lazer: {songsPath}";

            FfmpegStatusText = Settings.IsFfmpegAvailable
                ? "FFmpeg: ready"
                : "FFmpeg: missing (Apply limited)";
        }

        public void Dispose()
        {
            Deck.Dispose();
            Listen.Dispose();
        }
    }
}

