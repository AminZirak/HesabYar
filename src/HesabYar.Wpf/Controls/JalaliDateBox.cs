using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HesabYar.Core.Services;

namespace HesabYar.Wpf.Controls;

/// <summary>
/// Date input in the Jalali calendar: year / month / day boxes plus a "today" button.
/// <see cref="Date"/> is the Gregorian date (null while empty or invalid).
/// </summary>
public sealed class JalaliDateBox : UserControl
{
    public static readonly DependencyProperty DateProperty = DependencyProperty.Register(
        nameof(Date), typeof(DateTime?), typeof(JalaliDateBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, e) => ((JalaliDateBox)d).OnDateChanged((DateTime?)e.NewValue)));

    public static readonly DependencyProperty ShowTodayButtonProperty = DependencyProperty.Register(
        nameof(ShowTodayButton), typeof(bool), typeof(JalaliDateBox),
        new PropertyMetadata(true, (d, e) => ((JalaliDateBox)d)._today.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));

    private static readonly JalaliDateService Dates = new();

    private readonly TextBox _year = Make("سال", 4);
    private readonly TextBox _month = Make("ماه", 2);
    private readonly TextBox _day = Make("روز", 2);
    private readonly Button _today = new() { Content = "امروز", Padding = new Thickness(10, 5), Margin = new Thickness(6, 0, 0, 0) };
    private readonly TextBlock _hint = new() { FontSize = 12, Foreground = System.Windows.Media.Brushes.Firebrick, Visibility = Visibility.Collapsed };
    private bool _updating;

    private static TextBox Make(string tip, int max) => new()
    {
        MaxLength = max,
        ToolTip = tip,
        TextAlignment = TextAlignment.Center,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        // the digits are typed in any keyboard layout; Persian and Latin digits are both accepted
        InputScope = new InputScope { Names = { new InputScopeName(InputScopeNameValue.Number) } }
    };

    public JalaliDateBox()
    {
        FlowDirection = FlowDirection.LeftToRight; // reads "1405 / 08 / 25" the usual way
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Place(row, _year, 0);
        Place(row, Slash(), 1);
        Place(row, _month, 2);
        Place(row, Slash(), 3);
        Place(row, _day, 4);
        _today.Style = (Style)Application.Current.FindResource("SecondaryButton");
        _today.FlowDirection = FlowDirection.RightToLeft;
        Place(row, _today, 5);

        var panel = new StackPanel();
        panel.Children.Add(row);
        _hint.FlowDirection = FlowDirection.RightToLeft;
        panel.Children.Add(_hint);
        Content = panel;

        foreach (var box in new[] { _year, _month, _day })
        {
            box.TextChanged += (_, _) => OnTextChanged();
            box.GotKeyboardFocus += (s, _) => ((TextBox)s).SelectAll();
        }
        _today.Click += (_, _) => Date = Dates.Today;
    }

    private static TextBlock Slash() => new() { Text = "/", Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };

    private static void Place(Grid g, UIElement e, int col)
    {
        Grid.SetColumn(e, col);
        g.Children.Add(e);
    }

    public DateTime? Date
    {
        get => (DateTime?)GetValue(DateProperty);
        set => SetValue(DateProperty, value);
    }

    public bool ShowTodayButton
    {
        get => (bool)GetValue(ShowTodayButtonProperty);
        set => SetValue(ShowTodayButtonProperty, value);
    }

    private void OnDateChanged(DateTime? value)
    {
        if (_updating) return;
        _updating = true;
        try
        {
            if (value == null)
            {
                _year.Text = _month.Text = _day.Text = "";
            }
            else
            {
                var (y, m, d) = Dates.ToJalali(value.Value);
                _year.Text = TextTools.ToPersianDigits(y.ToString("0000"));
                _month.Text = TextTools.ToPersianDigits(m.ToString("00"));
                _day.Text = TextTools.ToPersianDigits(d.ToString("00"));
            }
            _hint.Visibility = Visibility.Collapsed;
        }
        finally { _updating = false; }
    }

    private void OnTextChanged()
    {
        if (_updating) return;
        _updating = true;
        try
        {
            var y = TextTools.ToLatinDigits(_year.Text).Trim();
            var m = TextTools.ToLatinDigits(_month.Text).Trim();
            var d = TextTools.ToLatinDigits(_day.Text).Trim();
            DateTime? result = null;
            var allEmpty = y.Length == 0 && m.Length == 0 && d.Length == 0;
            var invalid = false;
            if (!allEmpty)
            {
                if (int.TryParse(y, out var yi) && int.TryParse(m, out var mi) && int.TryParse(d, out var di)
                    && Dates.TryFromJalali(yi, mi, di, out var date))
                    result = date;
                else
                    invalid = y.Length == 4 && m.Length > 0 && d.Length > 0;
            }
            _hint.Text = invalid ? "تاریخ معتبر نیست" : "";
            _hint.Visibility = invalid ? Visibility.Visible : Visibility.Collapsed;
            SetCurrentValue(DateProperty, result);
        }
        finally { _updating = false; }
    }
}
