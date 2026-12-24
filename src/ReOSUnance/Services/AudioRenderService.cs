using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using NAudio.Vorbis;
using NAudio.Wave;
using ReOSUnance.Models;

namespace ReOSUnance.Services
{
    public sealed class AudioRenderService
    {
        private readonly FfmpegService _ffmpegService;

        public AudioRenderService(FfmpegService ffmpegService)
        {
            _ffmpegService = ffmpegService;
        }

        public async Task RenderPresetToTrackAsync(Track track, AudioPreset preset, string sourcePath, string ffmpegPath, bool supportsRubberband, CancellationToken cancellationToken)
        {
            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            if (preset == null)
            {
                throw new ArgumentNullException(nameof(preset));
            }

            string targetPath = Path.Combine(track.FolderPath, track.AudioFilename);
            await RenderFileAsync(sourcePath, targetPath, preset, ffmpegPath, supportsRubberband, cancellationToken);
        }

        public async Task RenderFileAsync(string sourcePath, string destinationPath, AudioPreset preset, string ffmpegPath, bool supportsRubberband, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(ffmpegPath) || !File.Exists(ffmpegPath))
            {
                throw new FileNotFoundException("ffmpeg.exe was not found. Configure it in Settings.", ffmpegPath);
            }

            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("Source audio file was not found.", sourcePath);
            }

            string destinationDirectory = Path.GetDirectoryName(destinationPath) ?? throw new InvalidOperationException("Invalid destination path.");
            Directory.CreateDirectory(destinationDirectory);

            string extension = Path.GetExtension(destinationPath);
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = Path.GetExtension(sourcePath);
            }

            string tempOutput = Path.Combine(destinationDirectory, ".ReOSUnance-render-" + Guid.NewGuid().ToString("N") + extension);
            string tempScript = Path.Combine(Path.GetTempPath(), "ReOSUnance-ffmpeg-" + Guid.NewGuid().ToString("N") + ".log");

            try
            {
                int sampleRate = GetSampleRate(sourcePath);
                string filter = BuildFilterChain(preset, sampleRate, supportsRubberband);
                string args = BuildArguments(sourcePath, tempOutput, filter, extension);

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    StandardErrorEncoding = Encoding.UTF8,
                    StandardOutputEncoding = Encoding.UTF8
                };

                using Process process = new Process();
                process.StartInfo = psi;
                process.EnableRaisingEvents = false;

                if (!process.Start())
                {
                    throw new InvalidOperationException("Failed to start ffmpeg process.");
                }

                Task<string> stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
                Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);

                await process.WaitForExitAsync(cancellationToken);
                string stderr = await stderrTask;
                string stdout = await stdoutTask;

                if (process.ExitCode != 0)
                {
                    string message = TrimForDisplay(stderr + "\n" + stdout);
                    throw new InvalidOperationException($"FFmpeg failed (exit code {process.ExitCode}). {message}");
                }

                if (!File.Exists(tempOutput))
                {
                    throw new InvalidOperationException("FFmpeg did not produce an output file.");
                }

                await VerifyDurationAsync(sourcePath, tempOutput, preset);

                // Atomic-ish replace: copy/move temp into place.
                ReplaceFile(tempOutput, destinationPath);
            }
            finally
            {
                SafeDelete(tempOutput);
                SafeDelete(tempScript);
            }
        }

        private static string BuildArguments(string sourcePath, string outputPath, string filter, string extension)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("-hide_banner -loglevel error -y -i ");
            sb.Append(QuoteArgument(sourcePath));
            sb.Append(" -vn -sn -dn -map_metadata 0 ");

            if (!string.IsNullOrWhiteSpace(filter))
            {
                sb.Append("-af ");
                sb.Append(QuoteArgument(filter));
                sb.Append(' ');
            }

            sb.Append(GetEncoderArgs(extension));
            sb.Append(' ');
            sb.Append(QuoteArgument(outputPath));
            return sb.ToString();
        }

        public static string BuildFilterChain(AudioPreset preset, int sampleRate, bool supportsRubberband)
        {
            List<string> filters = new List<string>();
            double pitchRatio = Math.Pow(2.0, preset.PitchSemitones / 12.0);
            double tempo = Math.Clamp(preset.Tempo, 0.5, 2.0);
            bool needsPitch = Math.Abs(preset.PitchSemitones) > 0.001;
            bool needsTempo = Math.Abs(tempo - 1.0) > 0.001;

            if (needsPitch || needsTempo)
            {
                if (supportsRubberband)
                {
                    string pitchText = pitchRatio.ToString("0.######", CultureInfo.InvariantCulture);
                    string tempoText = tempo.ToString("0.######", CultureInfo.InvariantCulture);
                    filters.Add($"rubberband=pitch={pitchText}:tempo={tempoText}");
                }
                else
                {
                    filters.AddRange(BuildFallbackPitchTempoFilters(pitchRatio, tempo, sampleRate));
                }
            }

            if (preset.PunchPercent > 0.01)
            {
                filters.AddRange(BuildPunchFilters(preset.PunchPercent));
            }

            // Keep output timing/sample layout stable; no extra padding filters.
            return string.Join(",", filters);
        }

        private static IEnumerable<string> BuildFallbackPitchTempoFilters(double pitchRatio, double tempo, int sampleRate)
        {
            List<string> filters = new List<string>();
            int safeSampleRate = sampleRate > 0 ? sampleRate : 44100;
            string ratioText = pitchRatio.ToString("0.########", CultureInfo.InvariantCulture);

            // Change pitch by resampling rate, then compensate tempo so final duration matches requested tempo.
            filters.Add($"asetrate={safeSampleRate}*{ratioText}");

            double atempoRatio = tempo / pitchRatio;
            foreach (double part in SplitAtempoRatio(atempoRatio))
            {
                filters.Add($"atempo={part.ToString("0.########", CultureInfo.InvariantCulture)}");
            }

            filters.Add($"aresample={safeSampleRate}");
            return filters;
        }

        private static IEnumerable<double> SplitAtempoRatio(double ratio)
        {
            // ffmpeg atempo supports 0.5 to 2.0 per filter. Chain to reach target.
            List<double> parts = new List<double>();
            double remaining = ratio;

            if (remaining <= 0)
            {
                parts.Add(1.0);
                return parts;
            }

            while (remaining > 2.0)
            {
                parts.Add(2.0);
                remaining /= 2.0;
            }

            while (remaining < 0.5)
            {
                parts.Add(0.5);
                remaining /= 0.5;
            }

            parts.Add(remaining);
            return parts;
        }

        private static IEnumerable<string> BuildPunchFilters(double punchPercent)
        {
            double amount = Math.Clamp(punchPercent, 0, 100) / 100.0;
            double lowGain = 8.0 * amount;
            double presenceGain = 3.0 * amount;
            string low = lowGain.ToString("0.###", CultureInfo.InvariantCulture);
            string presence = presenceGain.ToString("0.###", CultureInfo.InvariantCulture);

            return new[]
            {
                $"bass=g={low}:f=110:w=0.7",
                $"equalizer=f=3200:t=q:w=1.0:g={presence}"
            };
        }

        private static string GetEncoderArgs(string extension)
        {
            string ext = extension.ToLowerInvariant();
            return ext switch
            {
                ".mp3" => "-c:a libmp3lame -b:a 320k",
                ".ogg" => "-c:a libvorbis -q:a 8",
                ".wav" => "-c:a pcm_s16le",
                _ => "-c:a libmp3lame -b:a 320k"
            };
        }

        private static int GetSampleRate(string path)
        {
            try
            {
                if (IsOggFile(path))
                {
                    using VorbisWaveReader oggReader = new VorbisWaveReader(path);
                    return oggReader.WaveFormat.SampleRate;
                }

                using AudioFileReader audioReader = new AudioFileReader(path);
                return audioReader.WaveFormat.SampleRate;
            }
            catch
            {
                return 44100;
            }
        }

        private static async Task VerifyDurationAsync(string sourcePath, string outputPath, AudioPreset preset)
        {
            if (Math.Abs(preset.Tempo - 1.0) > 0.001)
            {
                return;
            }

            try
            {
                TimeSpan sourceDuration = GetDuration(sourcePath);
                TimeSpan outputDuration = GetDuration(outputPath);
                double deltaMs = Math.Abs((sourceDuration - outputDuration).TotalMilliseconds);
                if (deltaMs > 50)
                {
                    // Not fatal; warn via exception message only when wildly off.
                    if (deltaMs > 250)
                    {
                        throw new InvalidOperationException($"Rendered audio duration drifted by {deltaMs:0} ms (expected <= 50 ms at 1.0x tempo).");
                    }
                }
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch
            {
                // If duration can't be read, don't block the render.
            }

            await Task.CompletedTask;
        }

        private static TimeSpan GetDuration(string path)
        {
            if (IsOggFile(path))
            {
                using VorbisWaveReader oggReader = new VorbisWaveReader(path);
                return oggReader.TotalTime;
            }

            using AudioFileReader audioReader = new AudioFileReader(path);
            return audioReader.TotalTime;
        }

        private static bool IsOggFile(string path)
        {
            string ext = Path.GetExtension(path);
            if (ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            try
            {
                using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (fs.Length < 4)
                {
                    return false;
                }

                byte[] header = new byte[4];
                int read = fs.Read(header, 0, header.Length);
                return read == 4 && header[0] == (byte)'O' && header[1] == (byte)'g' && header[2] == (byte)'g' && header[3] == (byte)'S';
            }
            catch
            {
                return false;
            }
        }

        private static void ReplaceFile(string tempOutput, string destinationPath)
        {
            string destinationDir = Path.GetDirectoryName(destinationPath) ?? AppPaths.AppDataRoot;
            string backupTemp = Path.Combine(destinationDir, ".ReOSUnance-swap-" + Guid.NewGuid().ToString("N") + Path.GetExtension(destinationPath));

            // We're replacing the file in place. The caller should have already backed up the original to the vault.
            // Use a swap to reduce risk of losing the destination if move fails mid-way.
            bool destinationExisted = File.Exists(destinationPath);
            try
            {
                if (destinationExisted)
                {
                    // Move current destination out of the way first.
                    File.Move(destinationPath, backupTemp);
                }

                try
                {
                    File.Move(tempOutput, destinationPath);
                }
                catch
                {
                    // Try to restore previous destination if swap failed.
                    if (File.Exists(backupTemp) && !File.Exists(destinationPath))
                    {
                        File.Move(backupTemp, destinationPath);
                    }

                    throw;
                }
            }
            finally
            {
                SafeDelete(backupTemp);
            }
        }

        private static void SafeDelete(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Best-effort cleanup.
            }
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string TrimForDisplay(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "No ffmpeg error output.";
            }

            string trimmed = text.Trim();
            if (trimmed.Length > 500)
            {
                return trimmed.Substring(0, 500) + "...";
            }

            return trimmed;
        }
    }
}

