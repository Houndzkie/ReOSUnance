using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Resonance.Models;
using Resonance.Services;

namespace Resonance.ViewModels
{
    public sealed partial class VaultViewModel : ViewModelBase
    {
        private readonly DatabaseService _databaseService;

        [ObservableProperty]
        private ObservableCollection<ModifiedTrackRecord> modifiedTracks = new ObservableCollection<ModifiedTrackRecord>();

        [ObservableProperty]
        private string statusMessage = "No modified tracks yet. Apply a preset in Deck Mode to create a backup.";

        public VaultViewModel(DatabaseService databaseService)
        {
            _databaseService = databaseService;
        }

        public async Task RefreshAsync()
        {
            List<ModifiedTrackRecord> records = await _databaseService.GetModifiedTracksAsync();
            ModifiedTracks = new ObservableCollection<ModifiedTrackRecord>(records);
            StatusMessage = records.Count == 0
                ? "No modified tracks yet. Apply a preset in Deck Mode to create a backup."
                : $"{records.Count} modified track(s) in the vault.";
        }
    }
}
