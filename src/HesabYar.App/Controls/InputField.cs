using Microsoft.Maui.Controls.Shapes;

namespace HesabYar.App.Controls;

/// <summary>Shared look of text inputs: white rounded box, soft grey outline that turns blue while typing.</summary>
public static class InputStyle
{
    private static readonly Color Normal = Color.FromArgb("#B8C4D0");
    private static readonly Color Focus = Color.FromArgb("#1F4E79");

    public static Border Wrap(InputView input)
    {
        var border = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = new SolidColorBrush(Normal),
            StrokeThickness = 1.5,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(12, 2),
            Content = input
        };
        input.Focused += (_, _) =>
        {
            border.Stroke = new SolidColorBrush(Focus);
            border.StrokeThickness = 2;
        };
        input.Unfocused += (_, _) =>
        {
            border.Stroke = new SolidColorBrush(Normal);
            border.StrokeThickness = 1.5;
        };
        return border;
    }
}

/// <summary>A text box (single line, or multi-line with <see cref="IsMultiline"/>) with the app's outlined look.</summary>
public sealed class InputField : ContentView
{
    public static readonly BindableProperty TextProperty = BindableProperty.Create(
        nameof(Text), typeof(string), typeof(InputField), "", BindingMode.TwoWay,
        propertyChanged: (b, _, n) => ((InputField)b).OnTextSet((string?)n));

    public static readonly BindableProperty PlaceholderProperty = BindableProperty.Create(
        nameof(Placeholder), typeof(string), typeof(InputField), "",
        propertyChanged: (b, _, n) => ((InputField)b)._input.Placeholder = (string?)n);

    public static readonly BindableProperty KeyboardProperty = BindableProperty.Create(
        nameof(Keyboard), typeof(Keyboard), typeof(InputField), Keyboard.Default,
        propertyChanged: (b, _, n) => ((InputField)b)._input.Keyboard = (Keyboard)n);

    public static readonly BindableProperty MaxLengthProperty = BindableProperty.Create(
        nameof(MaxLength), typeof(int), typeof(InputField), int.MaxValue,
        propertyChanged: (b, _, n) => ((InputField)b)._input.MaxLength = (int)n);

    public static readonly BindableProperty IsMultilineProperty = BindableProperty.Create(
        nameof(IsMultiline), typeof(bool), typeof(InputField), false,
        propertyChanged: (b, _, _) => ((InputField)b).Build());

    private InputView _input = null!;
    private bool _syncing;

    public InputField() => Build();

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public Keyboard Keyboard { get => (Keyboard)GetValue(KeyboardProperty); set => SetValue(KeyboardProperty, value); }
    public int MaxLength { get => (int)GetValue(MaxLengthProperty); set => SetValue(MaxLengthProperty, value); }
    public bool IsMultiline { get => (bool)GetValue(IsMultilineProperty); set => SetValue(IsMultilineProperty, value); }

    private void Build()
    {
        _input = IsMultiline
            ? new Editor { AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 84 }
            : new Entry { HorizontalTextAlignment = TextAlignment.Start };

        _input.Text = Text;
        _input.Placeholder = Placeholder;
        _input.Keyboard = Keyboard;
        _input.MaxLength = MaxLength;
        _input.TextChanged += (_, e) =>
        {
            if (_syncing) return;
            _syncing = true;
            try { Text = e.NewTextValue ?? ""; }
            finally { _syncing = false; }
        };
        Content = InputStyle.Wrap(_input);
    }

    private void OnTextSet(string? value)
    {
        if (_syncing || _input == null) return;
        _syncing = true;
        try { if (_input.Text != value) _input.Text = value ?? ""; }
        finally { _syncing = false; }
    }
}
