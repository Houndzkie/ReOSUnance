using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ReOSUnance.ViewModels;

namespace ReOSUnance.Views
{
    public partial class ListenView : UserControl
    {
        private ListenViewModel? _vm;

        public ListenView()
        {
            InitializeComponent();
            DataContextChanged += ListenView_DataContextChanged;
            Unloaded += ListenView_Unloaded;
        }

        private void ListenView_Unloaded(object sender, RoutedEventArgs e)
        {
            try { mediaVideoBackground.Stop(); } catch { }
        }

        private void ListenView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_vm != null) _vm.PropertyChanged -= Vm_PropertyChanged;
            _vm = e.NewValue as ListenViewModel;
            if (_vm != null) _vm.PropertyChanged += Vm_PropertyChanged;
            SyncVideo();
        }

        private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ListenViewModel.ShouldShowVideoBackground)
                || e.PropertyName == nameof(ListenViewModel.CurrentVideoPath)
                || e.PropertyName == nameof(ListenViewModel.NowPlaying))
            {
                Dispatcher.InvokeAsync(SyncVideo);
            }
        }

        private void SyncVideo()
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
                    mediaVideoBackground.Position = TimeSpan.Zero;
                }
                mediaVideoBackground.Play();
            }
            catch { }
        }

        private void MediaVideoBackground_MediaEnded(object sender, RoutedEventArgs e)
        {
            try
            {
                mediaVideoBackground.Position = TimeSpan.Zero;
                mediaVideoBackground.Play();
            }
            catch { }
        }
    }
}
