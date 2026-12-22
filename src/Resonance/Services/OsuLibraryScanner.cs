using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Resonance.Models;

namespace Resonance.Services
{
    public sealed class OsuLibraryScanner
    {
        public sealed class ScanProgress
        {
            public int FoldersProcessed { get; set; }
            public int TotalFolders { get; set; }
            public int TracksFound { get; set; }
            public string CurrentFolder { get; set; } = string.Empty;
        }

        private sealed class OsuFileInfo
        {
            public string FolderPath { get; set; } = string.Empty;
            public string AudioFilename { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public string TitleUnicode { get; set; } = string.Empty;
            public string Artist { get; set; } = string.Empty;
            public string ArtistUnicode { get; set; } = string.Empty;
            public string Creator { get; set; } = string.Empty;
            public string Source { get; set; } = string.Empty;
            public string Version { get; set; } = string.Empty;
            public string BackgroundImage { get; set; } = string.Empty;
            public int PreviewTimeMs { get; set; }
            public double Bpm { get; set; }
        }

        public async Task<List<Track>> ScanAsync(string songsPath, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
        {
            List<Track> results = new List<Track>();
            if (string.IsNullOrWhiteSpace(songsPath) || !Directory.Exists(songsPath))
            {
                return results;
            }

            string[] directories = Directory.GetDirectories(songsPath);
            int total = directories.Length;
            int processed = 0;
            object gate = new object();

            // Process folders sequentially-ish but parse files per folder; keep it simple and safe.
            foreach (string directory in directories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                processed++;

                try
                {
                    List<OsuFileInfo> infos = await ParseFolderAsync(directory, cancellationToken);
                    if (infos.Count > 0)
                    {
                        IEnumerable<Track> grouped = GroupToTracks(infos);
                        lock (gate)
                        {
                            results.AddRange(grouped);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Ignore malformed folders and continue scanning.
                }

                if (progress != null && (processed % 10 == 0 || processed == total))
                {
                    progress.Report(new ScanProgress
                    {
                        FoldersProcessed = processed,
                        TotalFolders = total,
                        TracksFound = results.Count,
                        CurrentFolder = Path.GetFileName(directory) ?? directory
                    });
                }
            }

            return results
                .OrderBy(t => t.DisplayTitle, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(t => t.DisplayArtist, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private static async Task<List<OsuFileInfo>> ParseFolderAsync(string folderPath, CancellationToken cancellationToken)
        {
            List<OsuFileInfo> list = new List<OsuFileInfo>();
            string[] osuFiles = Directory.GetFiles(folderPath, "*.osu", SearchOption.TopDirectoryOnly);
            foreach (string osuFile in osuFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                OsuFileInfo? info = await ParseOsuFileAsync(osuFile, folderPath, cancellationToken);
                if (info != null && !string.IsNullOrWhiteSpace(info.AudioFilename))
                {
                    list.Add(info);
                }
            }

            return list;
        }

        private static async Task<OsuFileInfo?> ParseOsuFileAsync(string osuFilePath, string folderPath, CancellationToken cancellationToken)
        {
            try
            {
                using FileStream stream = new FileStream(osuFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using StreamReader reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                string content = await reader.ReadToEndAsync(cancellationToken);
                return ParseOsuContent(content, folderPath);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        private static OsuFileInfo? ParseOsuContent(string content, string folderPath)
        {
            OsuFileInfo info = new OsuFileInfo
            {
                FolderPath = folderPath
            };

            string section = string.Empty;
            bool hasGeneral = false;
            bool hasMetadata = false;
            bool foundBpm = false;

            using StringReader reader = new StringReader(content);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }

                if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
                {
                    section = trimmed;
                    continue;
                }

                if (string.Equals(section, "[General]", StringComparison.OrdinalIgnoreCase))
                {
                    hasGeneral = true;
                    int colon = trimmed.IndexOf(':');
                    if (colon > 0)
                    {
                        string key = trimmed.Substring(0, colon).Trim();
                        string value = trimmed.Substring(colon + 1).Trim();
                        if (key.Equals("AudioFilename", StringComparison.OrdinalIgnoreCase))
                        {
                            info.AudioFilename = value;
                        }
                        else if (key.Equals("PreviewTime", StringComparison.OrdinalIgnoreCase) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int preview))
                        {
                            info.PreviewTimeMs = preview;
                        }
                    }
                }
                else if (string.Equals(section, "[Metadata]", StringComparison.OrdinalIgnoreCase))
                {
                    hasMetadata = true;
                    int colon = trimmed.IndexOf(':');
                    if (colon > 0)
                    {
                        string key = trimmed.Substring(0, colon).Trim();
                        string value = trimmed.Substring(colon + 1).Trim();
                        switch (key.ToLowerInvariant())
                        {
                            case "title":
                                info.Title = value;
                                break;
                            case "titleunicode":
                                info.TitleUnicode = value;
                                break;
                            case "artist":
                                info.Artist = value;
                                break;
                            case "artistunicode":
                                info.ArtistUnicode = value;
                                break;
                            case "creator":
                                info.Creator = value;
                                break;
                            case "version":
                                info.Version = value;
                                break;
                            case "source":
                                info.Source = value;
                                break;
                        }
                    }
                }
                else if (string.Equals(section, "[Events]", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(info.BackgroundImage))
                    {
                        string? bg = TryParseBackgroundFilename(trimmed);
                        if (!string.IsNullOrWhiteSpace(bg))
                        {
                            info.BackgroundImage = bg;
                        }
                    }
                }
                else if (string.Equals(section, "[TimingPoints]", StringComparison.OrdinalIgnoreCase) && !foundBpm)
                {
                    double? bpm = TryParseBpm(trimmed);
                    if (bpm.HasValue && bpm.Value > 0)
                    {
                        info.Bpm = bpm.Value;
                        foundBpm = true;
                    }
                }
                else if (string.Equals(section, "[HitObjects]", StringComparison.OrdinalIgnoreCase))
                {
                    // We've passed all metadata sections we care about.
                    break;
                }
            }

            if (!hasGeneral && !hasMetadata && string.IsNullOrWhiteSpace(info.AudioFilename))
            {
                return null;
            }

            return info;
        }

        private static string? TryParseBackgroundFilename(string line)
        {
            // Common formats:
            // 0,0,"bg.jpg",0,0
            // 0,0,"bg.jpg"
            if (!line.StartsWith("0,", StringComparison.Ordinal))
            {
                return null;
            }

            Match match = Regex.Match(line, "^0,0,\"(?<file>[^\"]+)\"", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                return match.Groups["file"].Value.Trim();
            }

            // Fallback for unquoted (rare)
            string[] parts = line.Split(',');
            if (parts.Length >= 3)
            {
                string candidate = parts[2].Trim().Trim('"');
                if (candidate.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                    candidate.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                    candidate.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static double? TryParseBpm(string line)
        {
            // Timing point format: time,beatLength,meter,sampleSet,sampleIndex,volume,uninherited,effects
            // Uninherited = 1 means BPM-defining line.
            string[] parts = line.Split(',');
            if (parts.Length < 2)
            {
                return null;
            }

            if (!double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                return null;
            }

            if (!double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double beatLength))
            {
                return null;
            }

            bool uninherited = true;
            if (parts.Length >= 7)
            {
                string flag = parts[6].Trim();
                if (flag == "0")
                {
                    uninherited = false;
                }
                else if (flag == "1")
                {
                    uninherited = true;
                }
            }

            if (!uninherited || beatLength <= 0)
            {
                return null;
            }

            double bpm = 60000.0 / beatLength;
            if (bpm < 10 || bpm > 1000)
            {
                return null;
            }

            return bpm;
        }

        private static IEnumerable<Track> GroupToTracks(List<OsuFileInfo> infos)
        {
            Dictionary<string, List<OsuFileInfo>> groups = new Dictionary<string, List<OsuFileInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (OsuFileInfo info in infos)
            {
                string key = info.AudioFilename.Trim();
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                if (!groups.TryGetValue(key, out List<OsuFileInfo>? list))
                {
                    list = new List<OsuFileInfo>();
                    groups[key] = list;
                }

                list.Add(info);
            }

            foreach (KeyValuePair<string, List<OsuFileInfo>> group in groups)
            {
                List<OsuFileInfo> items = group.Value;
                OsuFileInfo first = items[0];
                string audioFileName = group.Key;
                string folderPath = first.FolderPath;
                string audioFullPath = Path.Combine(folderPath, audioFileName);
                string backgroundFullPath = ResolveBackgroundPath(folderPath, items);
                IEnumerable<string> difficultyNames = items
                    .Select(i => i.Version)
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .Distinct(StringComparer.OrdinalIgnoreCase);

                yield return new Track
                {
                    FolderPath = folderPath,
                    AudioFilename = audioFileName,
                    Title = first.Title,
                    TitleUnicode = string.IsNullOrWhiteSpace(first.TitleUnicode) ? first.Title : first.TitleUnicode,
                    Artist = first.Artist,
                    ArtistUnicode = string.IsNullOrWhiteSpace(first.ArtistUnicode) ? first.Artist : first.ArtistUnicode,
                    Creator = first.Creator,
                    Source = first.Source,
                    BackgroundImage = items.Select(i => i.BackgroundImage).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? string.Empty,
                    PreviewTimeMs = items.Select(i => i.PreviewTimeMs).FirstOrDefault(p => p > 0),
                    Bpm = items.Select(i => i.Bpm).FirstOrDefault(b => b > 0),
                    Difficulties = string.Join(", ", difficultyNames),
                    AudioFullPath = audioFullPath,
                    BackgroundFullPath = backgroundFullPath,
                    LastScannedUtc = DateTime.UtcNow,
                    IsModified = false,
                    ActivePresetName = string.Empty
                };
            }
        }

        private static string ResolveBackgroundPath(string folderPath, List<OsuFileInfo> items)
        {
            foreach (OsuFileInfo item in items)
            {
                if (string.IsNullOrWhiteSpace(item.BackgroundImage))
                {
                    continue;
                }

                string candidate = Path.Combine(folderPath, item.BackgroundImage);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return string.Empty;
        }
    }
}
