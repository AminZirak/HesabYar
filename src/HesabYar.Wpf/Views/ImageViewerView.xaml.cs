using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HesabYar.Core.Services;

namespace HesabYar.Wpf.Views;

public partial class ImageViewerView : UserControl
{
    private double _zoom = 1;
    private ScrollViewer? _outer;

    public ImageViewerView() { InitializeComponent(); }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // the app window scrolls pages; the viewer takes the visible height itself
        DependencyObject? p = this;
        while (p != null && p is not ScrollViewer) p = VisualTreeHelper.GetParent(p);
        _outer = p as ScrollViewer;
        if (_outer != null) { _outer.SizeChanged += OnOuterSize; Fit(); }
        else Height = 560;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_outer != null) _outer.SizeChanged -= OnOuterSize;
    }

    private void OnOuterSize(object sender, SizeChangedEventArgs e) => Fit();

    private void Fit()
    {
        if (_outer != null) Height = Math.Max(300, _outer.ViewportHeight - 50);
    }

    private void SetZoom(double z)
    {
        _zoom = Math.Max(0.25, Math.Min(6, z));
        Scale.ScaleX = Scale.ScaleY = _zoom;
        Percent.Text = TextTools.ToPersianDigits(Math.Round(_zoom * 100).ToString()) + "٪";
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => SetZoom(_zoom * 1.25);
    private void OnZoomOut(object sender, RoutedEventArgs e) => SetZoom(_zoom / 1.25);

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        SetZoom(e.Delta > 0 ? _zoom * 1.15 : _zoom / 1.15);
        e.Handled = true;
    }
}
