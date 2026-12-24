using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ReOSUnance.ViewModels;

namespace ReOSUnance
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private bool _isDraggingSeek;

        public MainWindow()
        {
            InitializeComponent();
            _viewModel = new MainViewModel();
            DataContext = _viewModel;
            Loaded += MainWindow_Loaded;
            Closed += MainWindow_Closed;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await _viewModel.InitializeAsync();
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            Loaded -= MainWindow_Loaded;
            Closed -= MainWindow_Closed;
            _viewModel.Dispose();
        }

        private void SliderSeek_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isDraggingSeek = true;
            _viewModel.Deck.IsUserSeeking = true;
            JumpSliderToMousePosition(sliderSeek, e);
        }

        private void SliderSeek_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDraggingSeek)
            {
                _isDraggingSeek = false;
                _viewModel.Deck.IsUserSeeking = false;
                _viewModel.Deck.SeekFromSlider(sliderSeek.Value);
            }
        }

        private void SliderVolume_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            JumpSliderToMousePosition(sender as Slider, e);
        }

        private static void JumpSliderToMousePosition(Slider? slider, MouseButtonEventArgs e)
        {
            if (slider == null) return;

            Track? track = slider.Template.FindName("PART_Track", slider) as Track;
            if (track == null) return;
            if (track.Thumb?.IsMouseOver == true) return;

            Point pt = e.GetPosition(track);
            double newValue = track.ValueFromPoint(pt);
            if (double.IsNaN(newValue) || double.IsInfinity(newValue)) return;

            slider.Value = Math.Clamp(newValue, slider.Minimum, slider.Maximum);

            // Allow immediate drag from clicked point.
            e.Handled = true;
            track.Thumb?.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
                Source = e.Source
            });
        }
    }
}
