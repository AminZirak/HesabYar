using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HesabYar.App.Services;

namespace HesabYar.Wpf;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.6) };

    public MainWindow()
    {
        InitializeComponent();
        DataContext = Navigator.Instance;
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBox.Visibility = Visibility.Collapsed;
        };
        Toast.Requested += OnToast;
        Closed += (_, _) => Toast.Requested -= OnToast;
    }

    private void OnToast(string message, bool isError)
    {
        ToastText.Text = message;
        ToastBox.Background = new SolidColorBrush(isError ? System.Windows.Media.Color.FromArgb(0xEE, 0xB7, 0x1C, 0x1C)
                                                          : System.Windows.Media.Color.FromArgb(0xE6, 0x20, 0x30, 0x40));
        ToastBox.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }
}
