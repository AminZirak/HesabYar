using HesabYar.Core.Services;

namespace HesabYar.App.Controls;

/// <summary>
/// Date input in the Jalali calendar: year / month / day boxes plus a "today" button.
/// <see cref="Date"/> is the Gregorian date (or null while empty/invalid).
/// </summary>
public sealed class JalaliDateField : ContentView
{
    public static readonly BindableProperty DateProperty = BindableProperty.Create(
        nameof(Date), typeof(DateTime?), typeof(JalaliDateField), null, BindingMode.TwoWay,
        propertyChanged: (b, _, n) => ((JalaliDateField)b).OnDateChanged((DateTime?)n));

    public static readonly BindableProperty ShowTodayButtonProperty = BindableProperty.Create(
        nameof(ShowTodayButton), typeof(bool), typeof(JalaliDateField), true,
        propertyChanged: (b, _, n) => ((JalaliDateField)b)._today.IsVisible = (bool)n);

    private static readonly JalaliDateService Dates = new();

    private readonly Entry _year = new() { Placeholder = "سال", Keyboard = Keyboard.Numeric, MaxLength = 4, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Entry _month = new() { Placeholder = "ماه", Keyboard = Keyboard.Numeric, MaxLength = 2, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Entry _day = new() { Placeholder = "روز", Keyboard = Keyboard.Numeric, MaxLength = 2, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Button _today = new() { Text = "امروز", FontSize = 12, MinimumHeightRequest = 36, Padding = new Thickness(10, 0) };
    private readonly Label _hint = new() { FontSize = 12, IsVisible = false };
    private bool _updating;

    public JalaliDateField()
    {
        if (Application.Current?.Resources.TryGetValue("SecondaryButton", out var style) == true && style is Style st)
            _today.Style = st;

        var row = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(1.4, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(GridLength.Auto)
            }
        };
        row.Add(InputStyle.Wrap(_year), 0);
        row.Add(InputStyle.Wrap(_month), 1);
        row.Add(InputStyle.Wrap(_day), 2);
        row.Add(_today, 3);

        Content = new VerticalStackLayout { Spacing = 2, Children = { row, _hint } };

        _year.TextChanged += (_, _) => OnTextChanged();
        _month.TextChanged += (_, _) => OnTextChanged();
        _day.TextChanged += (_, _) => OnTextChanged();
        _today.Clicked += (_, _) => Date = Dates.Today;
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

    private void OnDateChanged(DateTime? date)
    {
        if (_updating) return;
        _updating = true;
        try
        {
            if (date.HasValue)
            {
                var (y, m, d) = Dates.ToJalali(date.Value);
                _year.Text = TextTools.ToPersianDigits(y.ToString("0000"));
                _month.Text = TextTools.ToPersianDigits(m.ToString("00"));
                _day.Text = TextTools.ToPersianDigits(d.ToString("00"));
                _hint.IsVisible = true;
                _hint.TextColor = Color.FromArgb("#65727F");
                _hint.Text = Dates.FormatLong(date.Value);
            }
            else
            {
                _year.Text = _month.Text = _day.Text = "";
                _hint.IsVisible = false;
            }
        }
        finally { _updating = false; }
    }

    private void OnTextChanged()
    {
        if (_updating) return;
        _updating = true;
        try
        {
            var ys = TextTools.ToLatinDigits(_year.Text).Trim();
            var ms = TextTools.ToLatinDigits(_month.Text).Trim();
            var ds = TextTools.ToLatinDigits(_day.Text).Trim();

            if (ys.Length == 0 && ms.Length == 0 && ds.Length == 0)
            {
                _hint.IsVisible = false;
                Date = null;
                return;
            }

            if (int.TryParse(ys, out var y) && int.TryParse(ms, out var m) && int.TryParse(ds, out var d) &&
                Dates.TryFromJalali(y, m, d, out var g))
            {
                _hint.IsVisible = true;
                _hint.TextColor = Color.FromArgb("#65727F");
                _hint.Text = Dates.FormatLong(g);
                Date = g;
            }
            else
            {
                _hint.IsVisible = true;
                _hint.TextColor = Color.FromArgb("#C62828");
                _hint.Text = "تاریخ معتبر نیست";
                Date = null;
            }
        }
        finally { _updating = false; }
    }
}
