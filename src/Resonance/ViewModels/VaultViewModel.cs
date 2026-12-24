using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Resonance.Models;
using Resonance.Services;

namespace Resonance.ViewModels
{
    public sealed partial class VaultViewModel : ViewModelBase
    {
        private readonly DatabaseService _databaseService;
        private readonly VaultService _vaultService;
        private readonly Action<string?>? _stopPlaybackForPath;

        [ObservableProperty]
        private ObservableCollection<ModifiedTrackRecord> modifiedTracks = new ObservableCollection<ModifiedTrackRecord>();

        [ObservableProperty]
        private string statusMessage = "No modified tracks yet. Apply a preset in Deck Mode to create a backup.";

        [ObservableProperty]
        private bool isRestoring;

        public VaultViewModel(DatabaseService databaseService, VaultService vaultService, Action<string?>? stopPlaybackForPath = null)
        {
            _databaseService = databaseService;
            _vaultService = vaultService;
            _stopPlaybackForPath = stopPlaybackForPath;
        }

        public async Task RefreshAsync()
        {
            List<ModifiedTrackRecord> records = await _databaseService.GetModifiedTracksAsync();
            ModifiedTracks = new ObservableCollection<ModifiedTrackRecord>(records);
            StatusMessage = records.Count == 0
                ? "No modified tracks yet. Apply a preset in Deck Mode to create a backup."
                : $"{records.Count} modified track(s) in the vault. Backup total: {FormatBytes(records.Sum(r => r.BackupSizeBytes))}.";
        }

        [RelayCommand]
        private async Task RestoreTrack(ModifiedTrackRecord? record)
        {
            Log($"RestoreTrack invoked. record={(record?.DisplayName ?? "null")} isRestoring={IsRestoring}");
            if (record == null || IsRestoring)
            {
                return;
            }

            IsRestoring = true;
            try
            {
                string destination = System.IO.Path.Combine(record.FolderPath, record.AudioFilename);
                _stopPlaybackForPath?.Invoke(destination);

                bool completed = false;
                while (!completed)
                {
                    try
                    {
                        await Task.Run(() => _vaultService.RestoreAsync(record));
                        StatusMessage = $"Restored: {record.DisplayName}";
                        await RefreshAsync();
                        completed = true;
                    }
                    catch (IOException ex)
                    {
                        bool retry = AskRetry($"The audio file is locked (osu! may be using it).\n\n{ex.Message}\n\nClose osu! or wait, then retry.");
                        if (!retry)
                        {
                            StatusMessage = $"Restore canceled because the file is locked: {record.DisplayName}";
                            break;
                        }

                        _stopPlaybackForPath?.Invoke(destination);
                    }
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"Restore failed for '{record.DisplayName}': {ex.Message}";
            }
            finally
            {
                IsRestoring = false;
            }
        }

        [RelayCommand]
        private async Task RestoreAll()
        {
            Log("RestoreAll invoked.");
            if (IsRestoring)
            {
                return;
            }

            IsRestoring = true;
            try
            {
                // Stop any current preview playback to reduce file-lock failures when restoring.
                _stopPlaybackForPath?.Invoke(null);

                RestoreAllResult result = await Task.Run(() => _vaultService.RestoreAllAsync());
                if (result.Failed.Count == 0)
                {
                    StatusMessage = $"Restored {result.RestoredCount} track(s).";
                }
                else
                {
                    StatusMessage = $"Restored {result.RestoredCount} track(s). Failed: {string.Join(" | ", result.Failed.Take(3))}";
                }

                await RefreshAsync();
            }
            catch (Exception ex)
            {
                StatusMessage = $"Restore All failed: {ex.Message}";
            }
            finally
            {
                IsRestoring = false;
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024)
            {
                return bytes + " B";
            }

            double kb = bytes / 1024.0;
            if (kb < 1024)
            {
                return kb.ToString("0.0") + " KB";
            }

            double mb = kb / 1024.0;
            if (mb < 1024)
            {
                return mb.ToString("0.0") + " MB";
            }

            double gb = mb / 1024.0;
            return gb.ToString("0.00") + " GB";
        }

        private static bool AskRetry(string message)
        {
            System.Windows.MessageBoxResult result = System.Windows.MessageBox.Show(
                message,
                "ReOSUnance - File Locked",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning);
            return result == System.Windows.MessageBoxResult.Yes;
        }

        private static void Log(string msg)
        {
            try
            {
                string logPath = System.IO.Path.Combine(AppPaths.AppDataRoot, "debug.log");
                System.IO.File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " [Vault] " + msg + Environment.NewLine);
            }
            catch
            {
            }
        }
    }
}

