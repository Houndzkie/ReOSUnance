using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Resonance.Services;

namespace Resonance.ViewModels
{
    public sealed partial class MainViewModel : ViewModelBase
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

        public MainViewModel()
        {
            _settingsService = new SettingsService();
            _databaseService = new DatabaseService();
            _ffmpegService = new FfmpegService();

            OsuLibraryScanner scanner = new OsuLibraryScanner();
            LibraryWatcherService watcher = new LibraryWatcherService();
            AudioPlayerService audio = new AudioPlayerService();

            Deck = new DeckViewModel(_settingsService, _databaseService, scanner, watcher, audio);
            Settings = new SettingsViewModel(_settingsService, _ffmpegService, OnSongsPathChanged);
            Vault = new VaultViewModel(_databaseService);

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
        private void NavigateDeck()
        {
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
                ? "osu! Songs: not configured"
                : $"osu! Songs: {songsPath}";

            FfmpegStatusText = Settings.IsFfmpegAvailable
                ? "FFmpeg: ready"
                : "FFmpeg: missing (Inject Mode limited)";
        }
    }
}
