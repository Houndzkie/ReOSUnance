using Microsoft.Data.Sqlite;
using Resonance.Models;

namespace Resonance.Services
{
    public sealed class DatabaseService
    {
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly string _connectionString;

        public DatabaseService()
        {
            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = AppPaths.DatabasePath,
                Mode = SqliteOpenMode.ReadWriteCreate
            }.ToString();
        }

        public async Task InitializeAsync()
        {
            await _gate.WaitAsync();
            try
            {
                using SqliteConnection connection = new SqliteConnection(_connectionString);
                await connection.OpenAsync();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = @"
CREATE TABLE IF NOT EXISTS Tracks (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    FolderPath TEXT NOT NULL,
    AudioFilename TEXT NOT NULL,
    Title TEXT NOT NULL,
    TitleUnicode TEXT NOT NULL,
    Artist TEXT NOT NULL,
    ArtistUnicode TEXT NOT NULL,
    Creator TEXT NOT NULL,
    Source TEXT NOT NULL,
    BackgroundImage TEXT NOT NULL,
    PreviewTimeMs INTEGER NOT NULL,
    Bpm REAL NOT NULL,
    Difficulties TEXT NOT NULL,
    AudioFullPath TEXT NOT NULL,
    BackgroundFullPath TEXT NOT NULL,
    LastScannedUtc TEXT NOT NULL,
    IsModified INTEGER NOT NULL DEFAULT 0,
    ActivePresetName TEXT NOT NULL DEFAULT ''
);
CREATE UNIQUE INDEX IF NOT EXISTS IX_Tracks_FolderAudio ON Tracks(FolderPath, AudioFilename);

CREATE TABLE IF NOT EXISTS ModifiedTracks (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    FolderPath TEXT NOT NULL,
    AudioFilename TEXT NOT NULL,
    VaultPath TEXT NOT NULL,
    OriginalSha256 TEXT NOT NULL,
    PresetName TEXT NOT NULL,
    PitchSemitones REAL NOT NULL,
    Tempo REAL NOT NULL,
    PunchPercent REAL NOT NULL,
    ModifiedUtc TEXT NOT NULL,
    BackupSizeBytes INTEGER NOT NULL,
    DisplayName TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS IX_ModifiedTracks_FolderAudio ON ModifiedTracks(FolderPath, AudioFilename);

CREATE TABLE IF NOT EXISTS Presets (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE,
    PitchSemitones REAL NOT NULL,
    Tempo REAL NOT NULL,
    PunchPercent REAL NOT NULL,
    ReverbMixPercent REAL NOT NULL,
    IsBuiltIn INTEGER NOT NULL
);";
                await command.ExecuteNonQueryAsync();
                await EnsureBuiltInPresetsAsync(connection);
            }
            finally
            {
                _gate.Release();
            }
        }

        private static async Task EnsureBuiltInPresetsAsync(SqliteConnection connection)
        {
            List<AudioPreset> builtIns = new List<AudioPreset>
            {
                AudioPreset.Original(),
                AudioPreset.Nightcore(),
                AudioPreset.SoftNightcore(),
                AudioPreset.Daycore()
            };

            foreach (AudioPreset preset in builtIns)
            {
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = @"
INSERT INTO Presets (Name, PitchSemitones, Tempo, PunchPercent, ReverbMixPercent, IsBuiltIn)
SELECT $name, $pitch, $tempo, $punch, $reverb, 1
WHERE NOT EXISTS (SELECT 1 FROM Presets WHERE Name = $name);";
                command.Parameters.AddWithValue("$name", preset.Name);
                command.Parameters.AddWithValue("$pitch", preset.PitchSemitones);
                command.Parameters.AddWithValue("$tempo", preset.Tempo);
                command.Parameters.AddWithValue("$punch", preset.PunchPercent);
                command.Parameters.AddWithValue("$reverb", preset.ReverbMixPercent);
                await command.ExecuteNonQueryAsync();
            }
        }

        public async Task<List<Track>> GetAllTracksAsync()
        {
            List<Track> tracks = new List<Track>();
            await _gate.WaitAsync();
            try
            {
                using SqliteConnection connection = new SqliteConnection(_connectionString);
                await connection.OpenAsync();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = @"SELECT Id, FolderPath, AudioFilename, Title, TitleUnicode, Artist, ArtistUnicode, Creator, Source, BackgroundImage,
PreviewTimeMs, Bpm, Difficulties, AudioFullPath, BackgroundFullPath, LastScannedUtc, IsModified, ActivePresetName
FROM Tracks ORDER BY TitleUnicode COLLATE NOCASE, Title COLLATE NOCASE;";
                using SqliteDataReader reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    tracks.Add(ReadTrack(reader));
                }
            }
            finally
            {
                _gate.Release();
            }

            return tracks;
        }

        public async Task UpsertTracksAsync(IEnumerable<Track> tracks)
        {
            await _gate.WaitAsync();
            try
            {
                using SqliteConnection connection = new SqliteConnection(_connectionString);
                await connection.OpenAsync();
                using SqliteTransaction transaction = (SqliteTransaction)await connection.BeginTransactionAsync();
                foreach (Track track in tracks)
                {
                    using SqliteCommand command = connection.CreateCommand();
                    command.Transaction = transaction;
                    command.CommandText = @"
INSERT INTO Tracks (FolderPath, AudioFilename, Title, TitleUnicode, Artist, ArtistUnicode, Creator, Source, BackgroundImage,
    PreviewTimeMs, Bpm, Difficulties, AudioFullPath, BackgroundFullPath, LastScannedUtc, IsModified, ActivePresetName)
VALUES ($folder, $audio, $title, $titleU, $artist, $artistU, $creator, $source, $bg, $preview, $bpm, $diffs, $audioFull, $bgFull, $scanned, $modified, $preset)
ON CONFLICT(FolderPath, AudioFilename) DO UPDATE SET
    Title = excluded.Title,
    TitleUnicode = excluded.TitleUnicode,
    Artist = excluded.Artist,
    ArtistUnicode = excluded.ArtistUnicode,
    Creator = excluded.Creator,
    Source = excluded.Source,
    BackgroundImage = excluded.BackgroundImage,
    PreviewTimeMs = excluded.PreviewTimeMs,
    Bpm = excluded.Bpm,
    Difficulties = excluded.Difficulties,
    AudioFullPath = excluded.AudioFullPath,
    BackgroundFullPath = excluded.BackgroundFullPath,
    LastScannedUtc = excluded.LastScannedUtc;";
                    command.Parameters.AddWithValue("$folder", track.FolderPath);
                    command.Parameters.AddWithValue("$audio", track.AudioFilename);
                    command.Parameters.AddWithValue("$title", track.Title ?? string.Empty);
                    command.Parameters.AddWithValue("$titleU", track.TitleUnicode ?? string.Empty);
                    command.Parameters.AddWithValue("$artist", track.Artist ?? string.Empty);
                    command.Parameters.AddWithValue("$artistU", track.ArtistUnicode ?? string.Empty);
                    command.Parameters.AddWithValue("$creator", track.Creator ?? string.Empty);
                    command.Parameters.AddWithValue("$source", track.Source ?? string.Empty);
                    command.Parameters.AddWithValue("$bg", track.BackgroundImage ?? string.Empty);
                    command.Parameters.AddWithValue("$preview", track.PreviewTimeMs);
                    command.Parameters.AddWithValue("$bpm", track.Bpm);
                    command.Parameters.AddWithValue("$diffs", track.Difficulties ?? string.Empty);
                    command.Parameters.AddWithValue("$audioFull", track.AudioFullPath ?? string.Empty);
                    command.Parameters.AddWithValue("$bgFull", track.BackgroundFullPath ?? string.Empty);
                    command.Parameters.AddWithValue("$scanned", track.LastScannedUtc.ToString("o"));
                    command.Parameters.AddWithValue("$modified", track.IsModified ? 1 : 0);
                    command.Parameters.AddWithValue("$preset", track.ActivePresetName ?? string.Empty);
                    await command.ExecuteNonQueryAsync();
                }

                await transaction.CommitAsync();
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task ReplaceTrackCacheAsync(IEnumerable<Track> tracks)
        {
            await _gate.WaitAsync();
            try
            {
                using SqliteConnection connection = new SqliteConnection(_connectionString);
                await connection.OpenAsync();
                using SqliteTransaction transaction = (SqliteTransaction)await connection.BeginTransactionAsync();

                using (SqliteCommand delete = connection.CreateCommand())
                {
                    delete.Transaction = transaction;
                    delete.CommandText = "DELETE FROM Tracks;";
                    await delete.ExecuteNonQueryAsync();
                }

                foreach (Track track in tracks)
                {
                    using SqliteCommand command = connection.CreateCommand();
                    command.Transaction = transaction;
                    command.CommandText = @"
INSERT INTO Tracks (FolderPath, AudioFilename, Title, TitleUnicode, Artist, ArtistUnicode, Creator, Source, BackgroundImage,
    PreviewTimeMs, Bpm, Difficulties, AudioFullPath, BackgroundFullPath, LastScannedUtc, IsModified, ActivePresetName)
VALUES ($folder, $audio, $title, $titleU, $artist, $artistU, $creator, $source, $bg, $preview, $bpm, $diffs, $audioFull, $bgFull, $scanned, $modified, $preset);";
                    command.Parameters.AddWithValue("$folder", track.FolderPath);
                    command.Parameters.AddWithValue("$audio", track.AudioFilename);
                    command.Parameters.AddWithValue("$title", track.Title ?? string.Empty);
                    command.Parameters.AddWithValue("$titleU", track.TitleUnicode ?? string.Empty);
                    command.Parameters.AddWithValue("$artist", track.Artist ?? string.Empty);
                    command.Parameters.AddWithValue("$artistU", track.ArtistUnicode ?? string.Empty);
                    command.Parameters.AddWithValue("$creator", track.Creator ?? string.Empty);
                    command.Parameters.AddWithValue("$source", track.Source ?? string.Empty);
                    command.Parameters.AddWithValue("$bg", track.BackgroundImage ?? string.Empty);
                    command.Parameters.AddWithValue("$preview", track.PreviewTimeMs);
                    command.Parameters.AddWithValue("$bpm", track.Bpm);
                    command.Parameters.AddWithValue("$diffs", track.Difficulties ?? string.Empty);
                    command.Parameters.AddWithValue("$audioFull", track.AudioFullPath ?? string.Empty);
                    command.Parameters.AddWithValue("$bgFull", track.BackgroundFullPath ?? string.Empty);
                    command.Parameters.AddWithValue("$scanned", track.LastScannedUtc.ToString("o"));
                    command.Parameters.AddWithValue("$modified", track.IsModified ? 1 : 0);
                    command.Parameters.AddWithValue("$preset", track.ActivePresetName ?? string.Empty);
                    await command.ExecuteNonQueryAsync();
                }

                using (SqliteCommand syncModified = connection.CreateCommand())
                {
                    syncModified.Transaction = transaction;
                    syncModified.CommandText = @"
UPDATE Tracks
SET IsModified = 1,
    ActivePresetName = COALESCE((SELECT PresetName FROM ModifiedTracks mt WHERE mt.FolderPath = Tracks.FolderPath AND mt.AudioFilename = Tracks.AudioFilename), '')
WHERE EXISTS (SELECT 1 FROM ModifiedTracks mt WHERE mt.FolderPath = Tracks.FolderPath AND mt.AudioFilename = Tracks.AudioFilename);";
                    await syncModified.ExecuteNonQueryAsync();
                }

                await transaction.CommitAsync();
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<List<AudioPreset>> GetPresetsAsync()
        {
            List<AudioPreset> presets = new List<AudioPreset>();
            await _gate.WaitAsync();
            try
            {
                using SqliteConnection connection = new SqliteConnection(_connectionString);
                await connection.OpenAsync();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "SELECT Id, Name, PitchSemitones, Tempo, PunchPercent, ReverbMixPercent, IsBuiltIn FROM Presets ORDER BY IsBuiltIn DESC, Name COLLATE NOCASE;";
                using SqliteDataReader reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    presets.Add(new AudioPreset
                    {
                        Id = reader.GetInt64(0),
                        Name = reader.GetString(1),
                        PitchSemitones = reader.GetDouble(2),
                        Tempo = reader.GetDouble(3),
                        PunchPercent = reader.GetDouble(4),
                        ReverbMixPercent = reader.GetDouble(5),
                        IsBuiltIn = reader.GetInt64(6) != 0
                    });
                }
            }
            finally
            {
                _gate.Release();
            }

            return presets;
        }

        public async Task SaveCustomPresetAsync(AudioPreset preset)
        {
            await _gate.WaitAsync();
            try
            {
                using SqliteConnection connection = new SqliteConnection(_connectionString);
                await connection.OpenAsync();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = @"
INSERT INTO Presets (Name, PitchSemitones, Tempo, PunchPercent, ReverbMixPercent, IsBuiltIn)
VALUES ($name, $pitch, $tempo, $punch, $reverb, 0)
ON CONFLICT(Name) DO UPDATE SET
    PitchSemitones = excluded.PitchSemitones,
    Tempo = excluded.Tempo,
    PunchPercent = excluded.PunchPercent,
    ReverbMixPercent = excluded.ReverbMixPercent,
    IsBuiltIn = 0;";
                command.Parameters.AddWithValue("$name", preset.Name);
                command.Parameters.AddWithValue("$pitch", preset.PitchSemitones);
                command.Parameters.AddWithValue("$tempo", preset.Tempo);
                command.Parameters.AddWithValue("$punch", preset.PunchPercent);
                command.Parameters.AddWithValue("$reverb", preset.ReverbMixPercent);
                await command.ExecuteNonQueryAsync();
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<List<ModifiedTrackRecord>> GetModifiedTracksAsync()
        {
            List<ModifiedTrackRecord> results = new List<ModifiedTrackRecord>();
            await _gate.WaitAsync();
            try
            {
                using SqliteConnection connection = new SqliteConnection(_connectionString);
                await connection.OpenAsync();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = @"SELECT Id, FolderPath, AudioFilename, VaultPath, OriginalSha256, PresetName, PitchSemitones, Tempo, PunchPercent, ModifiedUtc, BackupSizeBytes, DisplayName
FROM ModifiedTracks ORDER BY ModifiedUtc DESC;";
                using SqliteDataReader reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    results.Add(new ModifiedTrackRecord
                    {
                        Id = reader.GetInt64(0),
                        FolderPath = reader.GetString(1),
                        AudioFilename = reader.GetString(2),
                        VaultPath = reader.GetString(3),
                        OriginalSha256 = reader.GetString(4),
                        PresetName = reader.GetString(5),
                        PitchSemitones = reader.GetDouble(6),
                        Tempo = reader.GetDouble(7),
                        PunchPercent = reader.GetDouble(8),
                        ModifiedUtc = DateTime.TryParse(reader.GetString(9), out DateTime dt) ? dt : DateTime.UtcNow,
                        BackupSizeBytes = reader.GetInt64(10),
                        DisplayName = reader.GetString(11)
                    });
                }
            }
            finally
            {
                _gate.Release();
            }

            return results;
        }

        private static Track ReadTrack(SqliteDataReader reader)
        {
            return new Track
            {
                Id = reader.GetInt64(0),
                FolderPath = reader.GetString(1),
                AudioFilename = reader.GetString(2),
                Title = reader.GetString(3),
                TitleUnicode = reader.GetString(4),
                Artist = reader.GetString(5),
                ArtistUnicode = reader.GetString(6),
                Creator = reader.GetString(7),
                Source = reader.GetString(8),
                BackgroundImage = reader.GetString(9),
                PreviewTimeMs = reader.GetInt32(10),
                Bpm = reader.GetDouble(11),
                Difficulties = reader.GetString(12),
                AudioFullPath = reader.GetString(13),
                BackgroundFullPath = reader.GetString(14),
                LastScannedUtc = DateTime.TryParse(reader.GetString(15), out DateTime scanned) ? scanned : DateTime.MinValue,
                IsModified = reader.GetInt64(16) != 0,
                ActivePresetName = reader.GetString(17)
            };
        }
    }
}
