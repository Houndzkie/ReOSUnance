using System.IO;

namespace ReOSUnance.Services
{
    public static class AppPaths
    {
        private static string? _appDataRoot;

        public static string AppDataRoot
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(_appDataRoot))
                {
                    return _appDataRoot;
                }

                string preferred = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReOSUnance");
                string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Resonance");

                if (!Directory.Exists(preferred) && Directory.Exists(legacy))
                {
                    try
                    {
                        Directory.Move(legacy, preferred);
                    }
                    catch
                    {
                        // If move fails (in use/permissions), keep using the legacy folder.
                        _appDataRoot = legacy;
                        Directory.CreateDirectory(_appDataRoot);
                        return _appDataRoot;
                    }
                }

                Directory.CreateDirectory(preferred);
                _appDataRoot = preferred;
                return _appDataRoot;
            }
        }

        public static string DatabasePath => Path.Combine(AppDataRoot, "ReOSUnance.db");
        public static string SettingsPath => Path.Combine(AppDataRoot, "settings.json");
        public static string VaultRoot
        {
            get
            {
                string root = Path.Combine(AppDataRoot, "Vault");
                Directory.CreateDirectory(root);
                return root;
            }
        }

        public static string DefaultOsuLazerDataPath
        {
            get
            {
                string roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osu");
                return ResolveLazerDataPath(roaming);
            }
        }

        // Backward-compatible alias (older code paths).
        public static string DefaultOsuSongsPath => DefaultOsuLazerDataPath;

        public static string ResolveLazerDataPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmed = path.Trim();
            if (!Directory.Exists(trimmed))
            {
                return trimmed;
            }

            // osu!lazer can redirect its data folder via storage.ini (FullPath = ...).
            // Follow it so scanning/playback uses the real client.realm/files location.
            string iniPath = Path.Combine(trimmed, "storage.ini");
            if (File.Exists(iniPath))
            {
                try
                {
                    foreach (string line in File.ReadAllLines(iniPath))
                    {
                        string current = line.Trim();
                        if (!current.StartsWith("FullPath", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        int equalsIndex = current.IndexOf('=');
                        if (equalsIndex <= 0)
                        {
                            continue;
                        }

                        string redirected = current.Substring(equalsIndex + 1).Trim().Trim('"');
                        if (!string.IsNullOrWhiteSpace(redirected) && Directory.Exists(redirected))
                        {
                            return redirected;
                        }
                    }
                }
                catch
                {
                    // Fall back to the selected path.
                }
            }

            return trimmed;
        }

        public static string ToolsFfmpegPath
        {
            get
            {
                string baseDir = AppContext.BaseDirectory;
                return Path.Combine(baseDir, "tools", "ffmpeg.exe");
            }
        }
    }
}


