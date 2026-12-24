using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FlyleafLib;
using FlyleafLib.MediaPlayer;
using ReOSUnance.ViewModels;

namespace ReOSUnance.Views
{
    public partial class DeckView : UserControl
    {
        private DeckViewModel? _vm;
        private Player? _videoPlayer;
        private string _openedVideoPath = string.Empty;

        public DeckView()
        {
            InitializeComponent();
            EnsurePlayer();
            DataContextChanged += DeckView_DataContextChanged;
            Unloaded += DeckView_Unloaded;
        }

        private void EnsurePlayer()
        {
            try
            {
                EnsureEngineStarted();
                if (!_engineStarted)
                {
                    LogVideo("engine not started; video background disabled");
                    return;
                }

                _videoPlayer = new Player();
                try { _videoPlayer.Config.Audio.VolumeMax = 0; } catch { }
                videoHost.Player = _videoPlayer;
            }
            catch (Exception ex)
            {
                LogVideo($"player init failed: {ex.Message}");
            }
        }

        private static bool _engineStarted;
        private static readonly object _engineLock = new object();
        private static void EnsureEngineStarted()
        {
            lock (_engineLock)
            {
                if (_engineStarted) return;
                try
                {
                    string ffmpegDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReOSUnance", "ffmpeg");
                    Directory.CreateDirectory(ffmpegDir);
                    Engine.Start(new EngineConfig
                    {
                        FFmpegPath = ffmpegDir
                    });
                    _engineStarted = true;
                    LogVideo($"engine started. FFmpegPath={ffmpegDir}");
                }
                catch (Exception ex)
                {
                    LogVideo($"engine start failed: {ex.Message}");
                    try { Engine.Start(new EngineConfig()); _engineStarted = true; } catch { }
                }
            }
        }

        private void DeckView_Unloaded(object sender, RoutedEventArgs e)
        {
            try { _videoPlayer?.Stop(); } catch { }
        }

        private void DeckView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_vm != null)
            {
                _vm.PropertyChanged -= Vm_PropertyChanged;
            }

            _vm = e.NewValue as DeckViewModel;
            if (_vm != null)
            {
                _vm.PropertyChanged += Vm_PropertyChanged;
            }

            SyncVideo(forceSeek: true);
        }

        private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DeckViewModel.ShouldShowVideoBackground)
                || e.PropertyName == nameof(DeckViewModel.CurrentVideoPath)
                || e.PropertyName == nameof(DeckViewModel.IsPlaying)
                || e.PropertyName == nameof(DeckViewModel.PositionSeconds))
            {
                Dispatcher.InvokeAsync(() => SyncVideo(forceSeek: e.PropertyName == nameof(DeckViewModel.PositionSeconds) || e.PropertyName == nameof(DeckViewModel.CurrentVideoPath)));
            }
        }

        private void SyncVideo(bool forceSeek)
        {
            if (_vm == null || _videoPlayer == null || !_vm.ShouldShowVideoBackground)
            {
                try { _videoPlayer?.Pause(); } catch { }
                return;
            }

            try
            {
                string rawPath = _vm.CurrentVideoPath ?? string.Empty;
                if (string.IsNullOrWhiteSpace(rawPath) || !File.Exists(rawPath))
                {
                    try { _videoPlayer.Pause(); } catch { }
                    return;
                }

                string sourcePath = ResolvePlayableVideoPath(rawPath);
                if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return;

                if (!string.Equals(_openedVideoPath, sourcePath, StringComparison.OrdinalIgnoreCase))
                {
                    LogVideo($"open source='{sourcePath}' raw='{rawPath}' startMs={_vm.CurrentVideoStartMs}");
                    _videoPlayer.OpenAsync(sourcePath);
                    _openedVideoPath = sourcePath;
                }

                long targetMs = (long)((_vm.PositionSeconds * 1000.0) - _vm.CurrentVideoStartMs);
                if (targetMs < 0) targetMs = 0;

                if (forceSeek)
                {
                    long curMs = _videoPlayer.CurTime / 10000; // ticks -> ms
                    if (Math.Abs(curMs - targetMs) > 750)
                    {
                        _videoPlayer.Seek((int)Math.Min(int.MaxValue, targetMs));
                    }
                }

                if (_vm.IsPlaying)
                {
                    if (!_videoPlayer.IsPlaying) _videoPlayer.Play();
                }
                else
                {
                    if (_videoPlayer.IsPlaying) _videoPlayer.Pause();
                }
            }
            catch (Exception ex)
            {
                LogVideo($"sync error: {ex}");
            }
        }

        private string ResolvePlayableVideoPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath) || !File.Exists(rawPath)) return string.Empty;

            string ext = Path.GetExtension(rawPath);
            if (!string.IsNullOrWhiteSpace(ext)) return rawPath;

            string originalExt = Path.GetExtension(_vm?.CurrentVideoFilename ?? string.Empty);
            if (string.IsNullOrWhiteSpace(originalExt)) originalExt = ".mp4";

            string cacheDir = Path.Combine(Path.GetTempPath(), "ReOSUnance", "video-cache");
            Directory.CreateDirectory(cacheDir);
            string cachePath = Path.Combine(cacheDir, Path.GetFileName(rawPath) + originalExt);
            try
            {
                if (!File.Exists(cachePath))
                {
                    File.Copy(rawPath, cachePath, overwrite: false);
                }
                return cachePath;
            }
            catch (Exception ex)
            {
                LogVideo($"cache copy failed: {ex.Message}");
                return rawPath;
            }
        }

        private static void LogVideo(string message)
        {
            try
            {
                string logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReOSUnance", "debug.log");
                File.AppendAllText(logPath, $"{DateTime.Now:HH:mm:ss.fff} [video] {message}{Environment.NewLine}");
            }
            catch { }
        }

        private void Slider_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is not Slider slider) return;
            Track? track = slider.Template.FindName("PART_Track", slider) as Track;
            if (track == null) return;
            if (track.Thumb?.IsMouseOver == true) return;

            Point pt = e.GetPosition(track);
            double newValue = track.ValueFromPoint(pt);
            if (double.IsNaN(newValue) || double.IsInfinity(newValue)) return;

            slider.Value = Math.Clamp(newValue, slider.Minimum, slider.Maximum);
            e.Handled = true;
            track.Thumb?.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(e.MouseDevice, e.Timestamp, System.Windows.Input.MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
                Source = e.Source
            });
        }
    }
}




