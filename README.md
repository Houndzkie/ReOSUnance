# ReOSUnance

ReOSUnance is a Windows desktop audio studio for your **osu!lazer** music library.  
It scans your local lazer data, lets you preview tracks with real-time effects, and can render those effects to beatmap audio files (with an automatic backup/restore flow).

> Built with WPF (.NET) and named `ReOSUnance` in this repository.

## Features

- **osu!lazer library scanning**
  - Reads beatmap metadata from osu!lazer's `client.realm`.
  - Resolves audio files from the lazer `files/` store.
  - Supports library refresh/watching so the track list stays up to date.

- **Deck mode (real-time playback + DSP)**
  - Play/pause/stop and seek controls.
  - Adjustable audio effects:
    - Pitch (semitones)
    - Tempo
    - Punch (EQ)
    - Reverb mix
  - Built-in presets: `Original`, `Nightcore 1.0x`, `Soft NC`, `Daycore`.
  - Save custom presets.

- **Apply to beatmap audio (with backup)**
  - Render the current preset to a beatmap's audio file using FFmpeg.
  - Creates a vault backup before modifying audio.
  - Restore the original audio from the vault.
  - Designed to modify audio only (the UI notes it never touches `.osu` files).

- **Modified Vault**
  - View tracks that were modified.
  - Restore original audio files.

- **Listen view**
  - Browse/listen to tracks from the library.

- **Settings & status**
  - Configure the osu!lazer data/songs path.
  - FFmpeg availability/status indicator (required for rendering/apply).

## Tech Stack

- **UI:** WPF (XAML) with `CommunityToolkit.Mvvm`
- **Audio playback/DSP:** NAudio, NAudio.Vorbis, SoundTouch.Net
- **osu!lazer data access:** Realm (`client.realm`, read-only dynamic access)
- **Storage:** SQLite (`Microsoft.Data.Sqlite`)
- **Rendering:** FFmpeg (external executable)

## Project Structure

```text
ReOSUnance.slnx
src/
  ReOSUnance/
    Audio/          # DSP/sample providers (filters, reverb, SoundTouch)
    Converters/     # WPF value converters
    Models/         # Track, presets, settings, vault records
    Services/       # Scanning, playback, rendering, vault, settings, DB
    ViewModels/     # MVVM view models (Deck/Vault/Listen/Settings/Main)
    Views/          # WPF views
    Themes/         # Dark theme resources
```

## Requirements

- Windows (WPF desktop app)
- .NET SDK compatible with the project target: `net11.0-windows` (see `src/ReOSUnance/ReOSUnance.csproj`)
- A local **osu!lazer** installation/data folder (contains `client.realm` and `files/`)
- **FFmpeg** (`ffmpeg.exe`) for "Apply to Beatmap" rendering (playback/effects preview can still work without rendering)

## Getting Started

### 1. Clone the repository

```bash
git clone https://github.com/<your-username>/ReOSUnance.git
cd ReOSUnance
```

### 2. Build and run

Using the .NET CLI:

```bash
dotnet build ReOSUnance.slnx
dotnet run --project src/ReOSUnance/ReOSUnance.csproj
```

Or open `ReOSUnance.slnx` in Visual Studio and run the `ReOSUnance` project.

### 3. Configure the app

1. Open **Settings**.
2. Set your osu!lazer data path (the folder that contains `client.realm`).
3. Make sure FFmpeg is available/configured if you want to use **Apply to Beatmap (Ranked)** / rendering.

## How It Works (High Level)

- **Scanning:** `OsuLibraryScanner` opens `client.realm` in read-only mode and builds a track list from beatmap sets.
- **Playback:** `AudioPlayerService` loads audio (including `.ogg` via Vorbis) and applies SoundTouch/punch/reverb processing in real time.
- **Rendering:** `AudioRenderService` uses FFmpeg to render the selected preset to an output audio file.
- **Safety:** `VaultService` stores original audio backups so modified tracks can be restored.

## Notes / Limitations

- This project targets `net11.0-windows` as configured in the `.csproj`. If you don't have that SDK installed, update the target framework to a locally installed Windows .NET SDK version.
- Rendering depends on FFmpeg; if FFmpeg is missing, apply/render features are limited.
- The repository currently includes some generated `bin/` and `obj/` files from earlier commits. You may want to clean/build locally depending on your environment.

## Development

- Solution: `ReOSUnance.slnx`
- Main app project: `src/ReOSUnance/ReOSUnance.csproj`
- App entry/UI: `src/ReOSUnance/MainWindow.xaml`, `src/ReOSUnance/MainWindow.xaml.cs`

## License

No license file is currently included in this repository.



