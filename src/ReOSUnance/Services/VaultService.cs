using System.IO;
using System.Security.Cryptography;
using System.Text;
using ReOSUnance.Models;

namespace ReOSUnance.Services
{
    public sealed class VaultService
    {
        private readonly DatabaseService _databaseService;

        public VaultService(DatabaseService databaseService)
        {
            _databaseService = databaseService;
        }

        public async Task<ModifiedTrackRecord> EnsureBackupAsync(Track track)
        {
            ModifiedTrackRecord? existing = await _databaseService.GetModifiedTrackAsync(track.FolderPath, track.AudioFilename);
            if (existing != null && File.Exists(existing.VaultPath))
            {
                // Backfill path for older records if missing.
                if (string.IsNullOrWhiteSpace(existing.OriginalFullPath) && !string.IsNullOrWhiteSpace(track.AudioFullPath))
                {
                    existing.OriginalFullPath = track.AudioFullPath;
                    await _databaseService.UpsertModifiedTrackAsync(existing);
                }
                return existing;
            }

            string sourceAudioPath = !string.IsNullOrWhiteSpace(track.AudioFullPath)
                ? track.AudioFullPath
                : Path.Combine(track.FolderPath, track.AudioFilename);
            if (!File.Exists(sourceAudioPath))
            {
                throw new FileNotFoundException("Beatmap audio file not found.", sourceAudioPath);
            }

            string vaultId = ComputeVaultId(track.FolderPath, track.AudioFilename);
            string vaultDir = Path.Combine(AppPaths.VaultRoot, vaultId);
            Directory.CreateDirectory(vaultDir);

            string extension = Path.GetExtension(track.AudioFilename);
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = Path.GetExtension(track.AudioFullPath);
            }
            string vaultPath = Path.Combine(vaultDir, "original" + extension);

            // No valid DB record at this point.
            // If a vault file exists but DB record is missing, it's orphaned/untrusted (may be a modified file from a previous bad state).
            // When the track is not marked modified, treat current file as the original baseline and refresh the backup.
            if (File.Exists(vaultPath) && !track.IsModified)
            {
                try { File.Delete(vaultPath); } catch { /* best effort; copy below may fail and surface */ }
            }

            // Copy original to vault (first time / or recreated after orphan cleanup).
            if (!File.Exists(vaultPath))
            {
                File.Copy(sourceAudioPath, vaultPath, overwrite: false);
            }

            string hash = await ComputeSha256Async(vaultPath);
            long size = new FileInfo(vaultPath).Length;

            ModifiedTrackRecord record = new ModifiedTrackRecord
            {
                FolderPath = track.FolderPath,
                AudioFilename = track.AudioFilename,
                VaultPath = vaultPath,
                OriginalSha256 = hash,
                PresetName = string.Empty,
                PitchSemitones = 0,
                Tempo = 1.0,
                PunchPercent = 0,
                ModifiedUtc = DateTime.UtcNow,
                BackupSizeBytes = size,
                DisplayName = $"{track.DisplayArtist} - {track.DisplayTitle}",
                OriginalFullPath = track.AudioFullPath
            };

            await _databaseService.UpsertModifiedTrackAsync(record);
            return record;
        }

        public async Task RestoreAsync(ModifiedTrackRecord record)
        {
            if (!File.Exists(record.VaultPath))
            {
                throw new FileNotFoundException("Vault backup is missing. Cannot restore safely.", record.VaultPath);
            }

            string destination = !string.IsNullOrWhiteSpace(record.OriginalFullPath)
                ? record.OriginalFullPath
                : Path.Combine(record.FolderPath, record.AudioFilename);
            string? destinationDir = Path.GetDirectoryName(destination);
            if (string.IsNullOrWhiteSpace(destinationDir))
            {
                throw new InvalidOperationException("Could not determine the destination folder for restore.");
            }
            Directory.CreateDirectory(destinationDir);

            string tempPath = Path.Combine(destinationDir, "." + Path.GetFileName(destination) + ".ReOSUnance-restore.tmp");
            try
            {
                File.Copy(record.VaultPath, tempPath, overwrite: true);
                File.Move(tempPath, destination, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch
                    {
                        // Best-effort cleanup.
                    }
                }
            }

            await _databaseService.DeleteModifiedTrackAsync(record.FolderPath, record.AudioFilename);
            await _databaseService.SetTrackModifiedStateAsync(record.FolderPath, record.AudioFilename, false, string.Empty);
        }

        public async Task<RestoreAllResult> RestoreAllAsync()
        {
            List<ModifiedTrackRecord> records = await _databaseService.GetModifiedTracksAsync();
            RestoreAllResult result = new RestoreAllResult();
            foreach (ModifiedTrackRecord record in records)
            {
                try
                {
                    await RestoreAsync(record);
                    result.RestoredCount++;
                }
                catch (Exception ex)
                {
                    result.Failed.Add($"{record.DisplayName}: {ex.Message}");
                }
            }

            return result;
        }

        public static string ComputeVaultId(string folderPath, string audioFilename)
        {
            string input = (folderPath ?? string.Empty).Trim().ToLowerInvariant() + "|" + (audioFilename ?? string.Empty).Trim().ToLowerInvariant();
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes).ToLowerInvariant()[..24];
        }

        public static async Task<string> ComputeSha256Async(string filePath)
        {
            using FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            byte[] hash = await SHA256.HashDataAsync(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }

    public sealed class RestoreAllResult
    {
        public int RestoredCount { get; set; }
        public List<string> Failed { get; } = new List<string>();
    }
}

