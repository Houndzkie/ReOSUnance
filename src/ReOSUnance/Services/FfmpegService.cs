using System.Diagnostics;
using System.IO;
using System.Text;

namespace ReOSUnance.Services
{
    public sealed class FfmpegService
    {
        public sealed class FfmpegStatus
        {
            public bool IsAvailable { get; set; }
            public string ResolvedPath { get; set; } = string.Empty;
            public bool SupportsRubberband { get; set; }
            public string Message { get; set; } = string.Empty;
        }

        public async Task<FfmpegStatus> ProbeAsync(string? configuredPath)
        {
            string? resolved = ResolveFfmpegPath(configuredPath);
            if (string.IsNullOrWhiteSpace(resolved))
            {
                return new FfmpegStatus
                {
                    IsAvailable = false,
                    ResolvedPath = string.Empty,
                    SupportsRubberband = false,
                    Message = "ffmpeg.exe not found. Place it in ./tools/ffmpeg.exe or install it on PATH."
                };
            }

            bool supportsRubberband = await SupportsRubberbandAsync(resolved);
            return new FfmpegStatus
            {
                IsAvailable = true,
                ResolvedPath = resolved,
                SupportsRubberband = supportsRubberband,
                Message = supportsRubberband
                    ? $"ffmpeg found. rubberband filter available. ({resolved})"
                    : $"ffmpeg found. rubberband filter not available; fallback will be used. ({resolved})"
            };
        }

        public string? ResolveFfmpegPath(string? configuredPath)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                string trimmed = configuredPath.Trim().Trim('"');
                if (File.Exists(trimmed))
                {
                    return Path.GetFullPath(trimmed);
                }
            }

            string toolsPath = AppPaths.ToolsFfmpegPath;
            if (File.Exists(toolsPath))
            {
                return Path.GetFullPath(toolsPath);
            }

            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(pathEnv))
            {
                return null;
            }

            string[] parts = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (string part in parts)
            {
                try
                {
                    string candidate = Path.Combine(part, "ffmpeg.exe");
                    if (File.Exists(candidate))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
                catch
                {
                    // Ignore malformed PATH entries.
                }
            }

            return null;
        }

        private static async Task<bool> SupportsRubberbandAsync(string ffmpegPath)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = "-hide_banner -filters",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using Process? process = Process.Start(psi);
                if (process == null)
                {
                    return false;
                }

                string output = await process.StandardOutput.ReadToEndAsync();
                string err = await process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();

                string combined = output + "\n" + err;
                return combined.Contains("rubberband", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}

