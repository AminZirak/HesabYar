using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace HesabYar.Wpf;

public enum DialogKind { Primary, Secondary, Danger, Plain }

public sealed class DialogButton
{
    public DialogButton(string text, DialogKind kind) { Text = text; Kind = kind; }
    public string Text { get; }
    public DialogKind Kind { get; }
}

/// <summary>A simple right-to-left message box with custom button texts (used for confirmations and choice lists).</summary>
public sealed class DialogWindow : Window
{
    private string? _result;

    private DialogWindow(string title, string message, DialogButton[] buttons, bool vertical)
    {
        Title = title;
        FlowDirection = FlowDirection.RightToLeft;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        MinWidth = 340;
        MaxWidth = 560;
        SetResourceReference(BackgroundProperty, "SurfaceBrush");
        FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("AppFont");
        FontSize = 14;
        Owner = Application.Current.MainWindow;

        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
        root.Children.Add(new TextBlock
        {
            Text = title, FontSize = 17, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, message.Length > 0 ? 10 : 12)
        });
        if (message.Length > 0)
            root.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 24, Margin = new Thickness(0, 0, 0, 18) });

        Panel row = vertical ? new StackPanel() : new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var b in buttons)
        {
            var btn = new Button
            {
                Content = b.Text,
                MinWidth = vertical ? 0 : 110,
                Margin = vertical ? new Thickness(0, 0, 0, 6) : new Thickness(0, 0, 8, 0),
                IsDefault = b.Kind == DialogKind.Primary
            };
            var key = b.Kind switch
            {
                DialogKind.Danger => "DangerButton",
                DialogKind.Secondary => "SecondaryButton",
                DialogKind.Plain => "SecondaryButton",
                _ => "PrimaryButton"
            };
            btn.Style = (Style)Application.Current.FindResource(key);
            var text = b.Text;
            btn.Click += (_, _) => { _result = text; DialogResult = true; };
            row.Children.Add(btn);
        }
        root.Children.Add(row);
        Content = root;

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { _result = null; DialogResult = false; } };
    }

    /// <returns>The text of the clicked button, or null if the window was closed.</returns>
    public static string? Show(string title, string message, DialogButton[] buttons, bool vertical)
    {
        var w = new DialogWindow(title, message, buttons, vertical);
        w.ShowDialog();
        return w._result;
    }
}
