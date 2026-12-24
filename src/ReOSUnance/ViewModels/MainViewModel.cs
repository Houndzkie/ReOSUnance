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

        [ObservableProperty]
        private ViewModelBase currentView;

        [ObservableProperty]
        private string currentPageTitle = "Deck Mode";

        [ObservableProperty]
        private string osuStatusText = "osu! Songs: not configured";

        [ObservableProperty]
        private string ffmpegStatusText = "FFmpeg: checking...";

        public string ActiveNowPlayingTitle => string.IsNullOrWhiteSpace(Deck.NowPlayingTitle) ? "No track selected" : Deck.NowPlayingTitle;
        public string ActiveNowPlayingArtist => string.IsNullOrWhiteSpace(Deck.NowPlayingArtist) ? "Select a song from your osu! library" : Deck.NowPlayingArtist;
        public string ActiveNowPlayingBackgroundPath => Deck.NowPlayingBackgroundPath ?? string.Empty;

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

            Deck.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DeckViewModel.NowPlayingTitle) || e.PropertyName == nameof(DeckViewModel.NowPlayingArtist) || e.PropertyName == nameof(DeckViewModel.NowPlayingBackgroundPath))
                {
                    OnPropertyChanged(nameof(ActiveNowPlayingTitle));
                    OnPropertyChanged(nameof(ActiveNowPlayingArtist));
                    OnPropertyChanged(nameof(ActiveNowPlayingBackgroundPath));
                }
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
        private void NavigateSettings()
        {
            CurrentView = Settings;
            CurrentPageTitle = "Settings";
            UpdateStatusBadges();
        }

        private void OnSongsPathChanged(string path)
        {
            UpdateStatusBadges();
            Deck.HandleSongsPathChanged(path);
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
        }
    }
}
