using System.IO;

namespace Resonance.Services
{
    public static class AppPaths
    {
        public static string AppDataRoot
        {
            get
            {
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Resonance");
                Directory.CreateDirectory(root);
                return root;
            }
        }

        public static string DatabasePath => Path.Combine(AppDataRoot, "resonance.db");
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

        public static string DefaultOsuSongsPath
        {
            get
            {
                string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "osu!", "Songs");
                return local;
            }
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
