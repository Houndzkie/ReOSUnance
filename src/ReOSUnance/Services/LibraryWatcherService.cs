using System.IO;
using Timer = System.Threading.Timer;

namespace ReOSUnance.Services
{
    public sealed class LibraryWatcherService : IDisposable
    {
        private FileSystemWatcher? _watcher;
        private Timer? _debounceTimer;
        private readonly object _lock = new object();
        private string _songsPath = string.Empty;

        public event EventHandler? LibraryChanged;

        public void Start(string songsPath)
        {
            Stop();
            if (string.IsNullOrWhiteSpace(songsPath) || !Directory.Exists(songsPath))
            {
                return;
            }

            _songsPath = songsPath;
            _watcher = new FileSystemWatcher(songsPath)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                Filter = "*.*"
            };

            _watcher.Created += OnChanged;
            _watcher.Changed += OnChanged;
            _watcher.Deleted += OnChanged;
            _watcher.Renamed += OnRenamed;
            _watcher.EnableRaisingEvents = true;
        }

        public void Stop()
        {
            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Created -= OnChanged;
                _watcher.Changed -= OnChanged;
                _watcher.Deleted -= OnChanged;
                _watcher.Renamed -= OnRenamed;
                _watcher.Dispose();
                _watcher = null;
            }

            lock (_lock)
            {
                _debounceTimer?.Dispose();
                _debounceTimer = null;
            }
        }

        private void OnChanged(object sender, FileSystemEventArgs e)
        {
            if (!IsRelevantPath(e.FullPath))
            {
                return;
            }

            ScheduleDebounce();
        }

        private void OnRenamed(object sender, RenamedEventArgs e)
        {
            if (!IsRelevantPath(e.FullPath) && !IsRelevantPath(e.OldFullPath))
            {
                return;
            }

            ScheduleDebounce();
        }

        private static bool IsRelevantPath(string path)
        {
            string ext = Path.GetExtension(path);
            return ext.Equals(".osu", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".osz", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".wav", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrEmpty(ext); // directory events
        }

        private void ScheduleDebounce()
        {
            lock (_lock)
            {
                if (_debounceTimer == null)
                {
                    _debounceTimer = new Timer(DebounceCallback, null, TimeSpan.FromMilliseconds(1500), Timeout.InfiniteTimeSpan);
                }
                else
                {
                    _debounceTimer.Change(TimeSpan.FromMilliseconds(1500), Timeout.InfiniteTimeSpan);
                }
            }
        }

        private void DebounceCallback(object? state)
        {
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            Stop();
        }
    }
}

