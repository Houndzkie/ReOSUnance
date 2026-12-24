using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ReOSUnance.ViewModels;

namespace ReOSUnance.Views
{
    public partial class DeckView : UserControl
    {
        private DeckViewModel? _vm;

        public DeckView()
        {
            InitializeComponent();
            DataContextChanged += DeckView_DataContextChanged;
            Unloaded += DeckView_Unloaded;
        }

        private void DeckView_Unloaded(object sender, RoutedEventArgs e)
        {
            try { mediaVideoBackground.Stop(); } catch { }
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
            if (_vm == null || !_vm.ShouldShowVideoBackground)
            {
                try { mediaVideoBackground.Pause(); } catch { }
                return;
            }

            try
            {
                if (mediaVideoBackground.Source == null || mediaVideoBackground.Source.OriginalString != _vm.CurrentVideoPath)
                {
                    mediaVideoBackground.Source = new Uri(_vm.CurrentVideoPath);
                    mediaVideoBackground.Position = TimeSpan.FromSeconds(Math.Max(0, _vm.PositionSeconds));
                }

                if (forceSeek)
                {
                    TimeSpan target = TimeSpan.FromSeconds(Math.Max(0, _vm.PositionSeconds));
                    if (Math.Abs((mediaVideoBackground.Position - target).TotalSeconds) > 0.75)
                    {
                        mediaVideoBackground.Position = target;
                    }
                }

                if (_vm.IsPlaying)
                {
                    mediaVideoBackground.Play();
                }
                else
                {
                    mediaVideoBackground.Pause();
                }
            }
            catch
            {
                // ignore video playback errors
            }
        }

        private void MediaVideoBackground_MediaEnded(object sender, RoutedEventArgs e)
        {
            try
            {
                mediaVideoBackground.Position = TimeSpan.Zero;
                if (_vm?.IsPlaying == true)
                {
                    mediaVideoBackground.Play();
                }
            }
            catch { }
        }
    }
}
