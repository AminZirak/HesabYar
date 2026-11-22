using HesabYar.App.ViewModels;
using HesabYar.Core.Services;

namespace HesabYar.App.Views;

public partial class ImageViewerPage : PageBase
{
    private const double MinZoom = 1.0;
    private const double MaxZoom = 6.0;
    private const double Step = 1.25;

    private double _zoom = 1.0;

    public ImageViewerPage(ImageViewerViewModel vm) : base(vm)
    {
        InitializeComponent();
        ToolTipProperties.SetText(ZoomInButton, "بزرگ‌نمایی");
        ToolTipProperties.SetText(ZoomOutButton, "کوچک‌نمایی");
    }

    private void OnZoomIn(object? sender, EventArgs e) => SetZoom(_zoom * Step);

    private void OnZoomOut(object? sender, EventArgs e) => SetZoom(_zoom / Step);

    private void OnHostSizeChanged(object? sender, EventArgs e) => ApplyZoom();

    private void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        ApplyZoom();
    }

    /// <summary>At 100% the picture fits the screen; larger values enlarge it inside the scroll view (scroll to pan).</summary>
    private void ApplyZoom()
    {
        var w = Host.Width;
        var h = Host.Height;
        if (w <= 0 || h <= 0) return;
        Pic.WidthRequest = w * _zoom;
        Pic.HeightRequest = h * _zoom;
        ZoomLabel.Text = TextTools.ToPersianDigits(Math.Round(_zoom * 100).ToString("0")) + "٪";
        ZoomOutButton.IsEnabled = _zoom > MinZoom + 0.001;
        ZoomInButton.IsEnabled = _zoom < MaxZoom - 0.001;
    }
}
