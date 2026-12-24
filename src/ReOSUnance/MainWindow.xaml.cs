using System.Windows;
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
    }
}

