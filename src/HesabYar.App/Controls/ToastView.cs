using HesabYar.App.Services;
using Microsoft.Maui.Controls.Shapes;

namespace HesabYar.App.Controls;

/// <summary>Bottom-of-page message bar. Put one at the end of each page's root Grid.</summary>
public sealed class ToastView : ContentView
{
    private readonly Label _label;
    private readonly Border _box;
    private CancellationTokenSource? _cts;

    public ToastView()
    {
        _label = new Label
        {
            TextColor = Colors.White,
            FontFamily = "Vazir",
            FontSize = 14,
            HorizontalTextAlignment = TextAlignment.Center
        };
        _box = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(18, 10),
            Content = _label,
            IsVisible = false,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.End,
            Margin = new Thickness(16, 0, 16, 24)
        };
        Content = _box;
        VerticalOptions = LayoutOptions.End;
        InputTransparent = true;
        CascadeInputTransparent = true;

        Loaded += (_, _) => Toast.Requested += OnRequested;
        Unloaded += (_, _) => Toast.Requested -= OnRequested;
    }

    private async void OnRequested(string message, bool isError)
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        _label.Text = message;
        _box.BackgroundColor = isError ? Palette.Debt : Color.FromArgb("#263238");
        _box.IsVisible = true;
        try
        {
            await Task.Delay(isError ? 4000 : 2500, cts.Token);
            _box.IsVisible = false;
        }
        catch (TaskCanceledException) { }
    }
}
