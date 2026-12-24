using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Realms;
using ReOSUnance.Models;

namespace ReOSUnance.Services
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

        public Task<List<Track>> ScanAsync(string songsPath, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
        {
            // songsPath is the osu!lazer data folder (contains client.realm and files/).
            return Task.Run(() => ScanInternal(songsPath, progress, cancellationToken), cancellationToken);
        }

        private static List<Track> ScanInternal(string dataPath, IProgress<ScanProgress>? progress, CancellationToken cancellationToken)
        {
            List<Track> results = new List<Track>();
            if (string.IsNullOrWhiteSpace(dataPath) || !Directory.Exists(dataPath))
            {
                return results;
            }

            string resolvedDataPath = AppPaths.ResolveLazerDataPath(dataPath);
            string realmPath = Path.Combine(resolvedDataPath, "client.realm");
            if (!File.Exists(realmPath))
            {
                return results;
            }

            string filesRoot = Path.Combine(resolvedDataPath, "files");

            RealmConfiguration config = new RealmConfiguration(realmPath)
            {
                IsReadOnly = true,
                IsDynamic = true
            };

            using Realm realm = Realm.GetInstance(config);
            var sets = realm.DynamicApi.All("BeatmapSet");
            var setList = sets.ToList();
            int total = setList.Count;
            int processed = 0;

            foreach (var set in setList)
            {
                cancellationToken.ThrowIfCancellationRequested();
                processed++;

                try
                {
                    Track? track = BuildTrackFromSet(set, filesRoot);
                    if (track != null)
                    {
                        results.Add(track);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Ignore malformed set and continue.
                }

                if (progress != null && (processed % 25 == 0 || processed == total))
                {
                    progress.Report(new ScanProgress
                    {
                        FoldersProcessed = processed,
                        TotalFolders = total,
                        TracksFound = results.Count,
                        CurrentFolder = processed.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture)
                    });
                }
            }

            return results
                .OrderBy(t => t.DisplayTitle, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(t => t.DisplayArtist, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private static Track? BuildTrackFromSet(dynamic set, string filesRoot)
        {
            IList<IRealmObjectBase> beatmaps = GetObjectList(set, "Beatmaps");
            if (beatmaps.Count == 0)
            {
                return null;
            }

            IList<IRealmObjectBase> files = GetObjectList(set, "Files");
            Dictionary<string, string> fileMap = BuildFileMap(files, filesRoot);

            IRealmObjectBase? representative = beatmaps.FirstOrDefault();
            if (representative == null)
            {
                return null;
            }

            IRealmObjectBase? metadata = GetObject(representative, "Metadata");
            string title = GetString(metadata, "Title");
            string titleUnicode = GetString(metadata, "TitleUnicode");
            string artist = GetString(metadata, "Artist");
            string artistUnicode = GetString(metadata, "ArtistUnicode");
            string source = GetString(metadata, "Source");
            string audioFilename = GetString(metadata, "AudioFile");
            string backgroundFilename = GetString(metadata, "BackgroundFile");
            int previewTime = GetInt(metadata, "PreviewTime");

            string creator = GetAuthorUsername(metadata);
            if (string.IsNullOrWhiteSpace(creator))
            {
                // Fallback: try to read username from first beatmap's metadata author if present.
                creator = string.Empty;
            }

            if (string.IsNullOrWhiteSpace(audioFilename))
            {
                // Some sets may have audio name on a different diff; search.
                foreach (IRealmObjectBase b in beatmaps)
                {
                    IRealmObjectBase? md = GetObject(b, "Metadata");
                    string candidate = GetString(md, "AudioFile");
                    if (!string.IsNullOrWhiteSpace(candidate))
                    {
                        audioFilename = candidate;
                        if (string.IsNullOrWhiteSpace(title)) title = GetString(md, "Title");
                        if (string.IsNullOrWhiteSpace(titleUnicode)) titleUnicode = GetString(md, "TitleUnicode");
                        if (string.IsNullOrWhiteSpace(artist)) artist = GetString(md, "Artist");
                        if (string.IsNullOrWhiteSpace(artistUnicode)) artistUnicode = GetString(md, "ArtistUnicode");
                        if (string.IsNullOrWhiteSpace(backgroundFilename)) backgroundFilename = GetString(md, "BackgroundFile");
                        if (previewTime <= 0) previewTime = GetInt(md, "PreviewTime");
                        if (string.IsNullOrWhiteSpace(creator)) creator = GetAuthorUsername(md);
                        break;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(audioFilename))
            {
                return null;
            }

            if (!fileMap.TryGetValue(audioFilename, out string? audioFullPath) || string.IsNullOrWhiteSpace(audioFullPath) || !File.Exists(audioFullPath))
            {
                // Try case-insensitive match.
                string? key = fileMap.Keys.FirstOrDefault(k => string.Equals(k, audioFilename, StringComparison.OrdinalIgnoreCase));
                if (key == null || !fileMap.TryGetValue(key, out audioFullPath) || string.IsNullOrWhiteSpace(audioFullPath) || !File.Exists(audioFullPath))
                {
                    return null;
                }
            }

            string backgroundFullPath = string.Empty;
            if (!string.IsNullOrWhiteSpace(backgroundFilename) && fileMap.TryGetValue(backgroundFilename, out string? bgPath) && File.Exists(bgPath))
            {
                backgroundFullPath = bgPath;
            }
            else if (!string.IsNullOrWhiteSpace(backgroundFilename))
            {
                string? key = fileMap.Keys.FirstOrDefault(k => string.Equals(k, backgroundFilename, StringComparison.OrdinalIgnoreCase));
                if (key != null && fileMap.TryGetValue(key, out string? bgPath2) && File.Exists(bgPath2))
                {
                    backgroundFullPath = bgPath2;
                }
            }

            string videoFilename = string.Empty;
            string videoFullPath = string.Empty;
            foreach (KeyValuePair<string, string> kv in fileMap)
            {
                string ext = Path.GetExtension(kv.Key);
                if (IsVideoExtension(ext) && File.Exists(kv.Value))
                {
                    // Prefer the largest video file if multiple exist.
                    if (string.IsNullOrWhiteSpace(videoFullPath) || new FileInfo(kv.Value).Length > new FileInfo(videoFullPath).Length)
                    {
                        videoFilename = kv.Key;
                        videoFullPath = kv.Value;
                    }
                }
            }

            double bpm = 0;
            foreach (IRealmObjectBase b in beatmaps)
            {
                double bBpm = GetDouble(b, "BPM");
                if (bBpm > 0)
                {
                    bpm = bBpm;
                    break;
                }
            }

            List<string> difficulties = new List<string>();
            foreach (IRealmObjectBase b in beatmaps)
            {
                string diff = GetString(b, "DifficultyName");
                if (!string.IsNullOrWhiteSpace(diff) && !difficulties.Contains(diff, StringComparer.OrdinalIgnoreCase))
                {
                    difficulties.Add(diff);
                }
            }

            string setId = GetGuidString(set, "ID");
            if (string.IsNullOrWhiteSpace(setId))
            {
                // Fallback identity.
                setId = "set-" + Math.Abs((title + "|" + artist + "|" + audioFilename).GetHashCode(StringComparison.OrdinalIgnoreCase)).ToString(CultureInfo.InvariantCulture);
            }

            return new Track
            {
                FolderPath = setId,
                AudioFilename = audioFilename,
                Title = title ?? string.Empty,
                TitleUnicode = string.IsNullOrWhiteSpace(titleUnicode) ? (title ?? string.Empty) : titleUnicode,
                Artist = artist ?? string.Empty,
                ArtistUnicode = string.IsNullOrWhiteSpace(artistUnicode) ? (artist ?? string.Empty) : artistUnicode,
                Creator = creator ?? string.Empty,
                Source = source ?? string.Empty,
                BackgroundImage = backgroundFilename ?? string.Empty,
                VideoFilename = videoFilename,
                PreviewTimeMs = previewTime < 0 ? 0 : previewTime,
                Bpm = bpm,
                Difficulties = string.Join(", ", difficulties),
                AudioFullPath = audioFullPath,
                BackgroundFullPath = backgroundFullPath,
                VideoFullPath = videoFullPath,
                LastScannedUtc = DateTime.UtcNow,
                IsModified = false,
                ActivePresetName = string.Empty
            };
        }

        private static Dictionary<string, string> BuildFileMap(IList<IRealmObjectBase> files, string filesRoot)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (IRealmObjectBase usage in files)
            {
                string filename = GetString(usage, "Filename");
                IRealmObjectBase? fileObj = GetObject(usage, "File");
                string hash = GetString(fileObj, "Hash");
                if (string.IsNullOrWhiteSpace(filename) || string.IsNullOrWhiteSpace(hash))
                {
                    continue;
                }

                string? resolved = ResolveHashedFilePath(filesRoot, hash);
                if (!string.IsNullOrWhiteSpace(resolved))
                {
                    map[filename] = resolved;
                }
            }

            return map;
        }

        private static string? ResolveHashedFilePath(string filesRoot, string hash)
        {
            if (string.IsNullOrWhiteSpace(hash) || hash.Length < 2)
            {
                return null;
            }

            // osu!lazer store layout: files/<first char>/<first two chars>/<hash>
            string first = hash.Substring(0, 1).ToLowerInvariant();
            string second = hash.Substring(0, 2).ToLowerInvariant();
            string path = Path.Combine(filesRoot, first, second, hash.ToLowerInvariant());
            if (File.Exists(path))
            {
                return path;
            }

            // Fallback: try without lowercasing / alternate nesting.
            string alt = Path.Combine(filesRoot, first, second, hash);
            if (File.Exists(alt))
            {
                return alt;
            }

            return null;
        }

        private static IList<IRealmObjectBase> GetObjectList(dynamic obj, string propertyName)
        {
            try
            {
                return obj.DynamicApi.GetList<IRealmObjectBase>(propertyName);
            }
            catch
            {
                return new List<IRealmObjectBase>();
            }
        }

        private static IRealmObjectBase? GetObject(dynamic? obj, string propertyName)
        {
            if (obj == null)
            {
                return null;
            }

            try
            {
                return obj.DynamicApi.Get<IRealmObjectBase?>(propertyName);
            }
            catch
            {
                return null;
            }
        }

        private static bool IsVideoExtension(string? ext)
        {
            if (string.IsNullOrWhiteSpace(ext)) return false;
            return ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".avi", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".flv", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".wmv", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".m4v", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".webm", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".mpg", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".mpeg", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetString(dynamic? obj, string propertyName)
        {
            if (obj == null)
            {
                return string.Empty;
            }

            try
            {
                return obj.DynamicApi.Get<string?>(propertyName) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static int GetInt(dynamic? obj, string propertyName)
        {
            if (obj == null)
            {
                return 0;
            }

            try
            {
                return obj.DynamicApi.Get<int>(propertyName);
            }
            catch
            {
                try
                {
                    return obj.DynamicApi.Get<int?>(propertyName) ?? 0;
                }
                catch
                {
                    return 0;
                }
            }
        }

        private static double GetDouble(dynamic? obj, string propertyName)
        {
            if (obj == null)
            {
                return 0;
            }

            try
            {
                return obj.DynamicApi.Get<double>(propertyName);
            }
            catch
            {
                try
                {
                    return obj.DynamicApi.Get<double?>(propertyName) ?? 0;
                }
                catch
                {
                    return 0;
                }
            }
        }

        private static string GetGuidString(dynamic? obj, string propertyName)
        {
            if (obj == null)
            {
                return string.Empty;
            }

            try
            {
                object? value = obj.DynamicApi.Get<object?>(propertyName);
                return value?.ToString() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetAuthorUsername(dynamic? metadata)
        {
            dynamic? author = GetObject(metadata, "Author");
            if (author == null)
            {
                return string.Empty;
            }

            string username = GetString(author, "Username");
            return username;
        }
    }
}







