using System.IO;
using System.Text.Json;
using ReOSUnance.Models;

namespace ReOSUnance.Services
{
    public sealed class SettingsService
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        public AppSettings Settings { get; private set; } = new AppSettings();

        public async Task LoadAsync()
        {
            string path = AppPaths.SettingsPath;
            if (!File.Exists(path))
            {
                Settings = CreateDefaultSettings();
                await SaveAsync();
                return;
            }

            try
            {
                string json = await File.ReadAllTextAsync(path);
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                Settings = loaded ?? CreateDefaultSettings();
            }
            catch
            {
                Settings = CreateDefaultSettings();
            }

            if (string.IsNullOrWhiteSpace(Settings.SongsPath))
            {
                Settings.SongsPath = DetectDefaultSongsPath();
            }
        }

        public async Task SaveAsync()
        {
            string path = AppPaths.SettingsPath;
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(Settings, JsonOptions);
            await File.WriteAllTextAsync(path, json);
        }

        private static AppSettings CreateDefaultSettings()
        {
            return new AppSettings
            {
                SongsPath = DetectDefaultSongsPath(),
                FfmpegPath = string.Empty,
                MasterVolume = 0.8,
                LastSelectedPreset = "Original"
            };
        }

        private static string DetectDefaultSongsPath()
        {
            string defaultPath = AppPaths.DefaultOsuLazerDataPath;
            if (Directory.Exists(defaultPath))
            {
                return defaultPath;
            }

            return string.Empty;
        }
    }
}

