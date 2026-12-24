using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ReOSUnance.Services;

namespace ReOSUnance.ViewModels
{
    public sealed partial class SettingsViewModel : ViewModelBase
    {
        private readonly SettingsService _settingsService;
        private readonly FfmpegService _ffmpegService;
        private readonly Action<string> _songsPathChanged;

        [ObservableProperty]
        private string songsPath = string.Empty;

        [ObservableProperty]
        private string ffmpegStatusMessage = "ffmpeg status not checked yet.";

        [ObservableProperty]
        private bool isFfmpegAvailable;

        [ObservableProperty]
        private string ffmpegResolvedPath = string.Empty;

        [ObservableProperty]
        private string statusMessage = string.Empty;

        public SettingsViewModel(SettingsService settingsService, FfmpegService ffmpegService, Action<string> songsPathChanged)
        {
            _settingsService = settingsService;
            _ffmpegService = ffmpegService;
            _songsPathChanged = songsPathChanged;
            songsPath = _settingsService.Settings.SongsPath;
        }

        public async Task InitializeAsync()
        {
            SongsPath = _settingsService.Settings.SongsPath;
            await RefreshFfmpegStatusAsync();
        }

        [RelayCommand]
        private async Task BrowseSongsPath()
        {
            OpenFolderDialog dialog = new OpenFolderDialog
            {
                Title = "Select your osu! Songs folder",
                Multiselect = false
            };

            if (!string.IsNullOrWhiteSpace(SongsPath) && System.IO.Directory.Exists(SongsPath))
            {
                dialog.InitialDirectory = SongsPath;
            }

            bool? result = dialog.ShowDialog();
            if (result == true)
            {
                SongsPath = dialog.FolderName;
                await SaveSongsPathAsync();
            }
        }

        [RelayCommand]
        private async Task SaveSongsPath()
        {
            await SaveSongsPathAsync();
        }

        [RelayCommand]
        private async Task DetectSongsPath()
        {
            string detected = AppPaths.DefaultOsuSongsPath;
            if (System.IO.Directory.Exists(detected))
            {
                SongsPath = detected;
                await SaveSongsPathAsync();
                StatusMessage = "Detected default osu! Songs folder.";
            }
            else
            {
                StatusMessage = "Default osu! Songs folder was not found.";
            }
        }

        [RelayCommand]
        private async Task RefreshFfmpegStatus()
        {
            await RefreshFfmpegStatusAsync();
        }

        private async Task SaveSongsPathAsync()
        {
            _settingsService.Settings.SongsPath = SongsPath?.Trim() ?? string.Empty;
            await _settingsService.SaveAsync();
            StatusMessage = "Songs path saved.";
            _songsPathChanged(_settingsService.Settings.SongsPath);
        }

        private async Task RefreshFfmpegStatusAsync()
        {
            FfmpegService.FfmpegStatus status = await _ffmpegService.ProbeAsync(_settingsService.Settings.FfmpegPath);
            IsFfmpegAvailable = status.IsAvailable;
            FfmpegResolvedPath = status.ResolvedPath;
            FfmpegStatusMessage = status.Message;

            if (status.IsAvailable)
            {
                _settingsService.Settings.FfmpegPath = status.ResolvedPath;
                await _settingsService.SaveAsync();
            }
        }
    }
}

