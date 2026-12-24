# ReOSUnance

ReOSUnance is a Windows desktop audio studio for your **osu!lazer** music library.

The main purpose is to let you **modify/tune osu!lazer beatmap audio** (pitch/tempo/effects) without changing gameplay timing. For example, you can make a map sound like **Nightcore** but keep it at normal speed (instead of using Double Time/Nightcore mods), so you can play the beatmap normally while keeping the vibe you want. ReOSUnance applies changes to the audio file (with backup/restore) and does **not** touch `.osu` chart files.

It also works as a simple **Spotify-like player for your downloaded osu! beatmaps/songs**, so you can browse and listen to your library with shuffle/random, loop, and autoplay controls.

## Features

- **osu!lazer library scanning**
  - Reads beatmap metadata from osu!lazer's `client.realm` (read-only).
  - Resolves audio/background/video files from the lazer hashed `files/` store.
  - Supports library refresh/watching so the track list stays up to date.

- **Deck mode (playback + DSP)**
  - Play/pause, seek, preview jump, previous/next controls.
  - Playback controls: **Random** (`🔀`), **Loop** (`🔁`), and **Autoplay** (toggle buttons).
  - Random plays the next track in random order (lexicographic when off).
  - Loop repeats the current track when it ends.
  - Real-time effects:
    - Pitch (semitones)
    - Tempo
    - Punch (EQ)
    - Reverb mix
  - Built-in presets: `Original`, `Nightcore 1.0x`, `Soft NC`, `Daycore`.
  - Save custom presets.

- **Beatmap video background (optional)**
  - When a beatmap has a video, ReOSUnance can show it in Deck mode (muted, synced to audio position).
  - Video background is on by default when available and can be toggled with the **Video BG** button.
  - Static background image remains the fallback.

- **Apply to beatmap audio (with backup)**
  - Render the current preset to a beatmap's audio file using FFmpeg.
  - Creates a vault backup before modifying audio.
  - Restore the original audio from the vault.
  - Designed to modify audio only (never touches `.osu` files).

- **Modified Vault**
  - View tracks that were modified.
  - Restore original audio files (single or all).

- **Settings & status**
  - Configure the osu!lazer data/songs path.
  - FFmpeg availability/status indicator (required for rendering/apply).

## Tech Stack

- **UI:** WPF (XAML) with `CommunityToolkit.Mvvm`
- **Audio playback/DSP:** NAudio, NAudio.Vorbis, SoundTouch.Net
- **Video background:** Flyleaf (`FlyleafLib` / `FlyleafLib.Controls.WPF`) + FFmpeg shared binaries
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
    ViewModels/     # MVVM view models (Deck/Vault/Settings/Main)
    Views/          # WPF views
    Themes/         # Dark theme resources
```

## Requirements

- Windows (WPF desktop app)
- .NET SDK compatible with the project target: `net11.0-windows` (see `src/ReOSUnance/ReOSUnance.csproj`)
- A local **osu!lazer** installation/data folder (contains `client.realm` and `files/`)
- **FFmpeg** (`ffmpeg.exe`) for "Apply Preset" rendering (preview/playback works without rendering)
- For video backgrounds: Flyleaf-compatible FFmpeg **shared** DLLs in `%AppData%\ReOSUnance\ffmpeg`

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
3. Make sure FFmpeg is available/configured if you want to use **Apply Preset** rendering.
4. Rescan the library after first setup (and after updates that add new scanned metadata).

## How It Works (High Level)

- **Scanning:** `OsuLibraryScanner` opens `client.realm` in read-only mode and builds a track list from beatmap sets.
- **Playback:** `AudioPlayerService` loads audio (including `.ogg` via Vorbis) and applies SoundTouch/punch/reverb processing in real time.
- **Video:** Deck mode resolves beatmap video events from `.osu` files and plays video via Flyleaf (muted, synced to audio).
- **Rendering:** `AudioRenderService` uses FFmpeg to render the selected preset to an output audio file.
- **Safety:** `VaultService` stores original audio backups so modified tracks can be restored.

## Notes / Limitations

- This project targets `net11.0-windows` as configured in the `.csproj`. If you don't have that SDK installed, install a compatible Windows .NET SDK.
- Rendering depends on FFmpeg; if FFmpeg is missing, apply/render features are limited.
- Video background playback depends on Flyleaf + FFmpeg shared binaries; if they are missing, the app still runs but video background may be unavailable.
- ReOSUnance modifies beatmap audio files (with backup/restore). It does not modify `.osu` chart files.

## Development

- Solution: `ReOSUnance.slnx`
- Main app project: `src/ReOSUnance/ReOSUnance.csproj`
- App entry/UI: `src/ReOSUnance/MainWindow.xaml`, `src/ReOSUnance/MainWindow.xaml.cs`

## License

No license file is currently included in this repository.
