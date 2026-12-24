using System.IO;
using System.Windows;
using FlyleafLib;

namespace ReOSUnance;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            string ffmpegDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReOSUnance", "ffmpeg");
            Directory.CreateDirectory(ffmpegDir);

            Engine.Start(new EngineConfig
            {
                FFmpegPath = ffmpegDir,
                UIRefresh = false
            });
        }
        catch
        {
            // Don't block app startup; video background will just be unavailable.
            try { Engine.Start(new EngineConfig()); } catch { }
        }

        base.OnStartup(e);
    }
}
