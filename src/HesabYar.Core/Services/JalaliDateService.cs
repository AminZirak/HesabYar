using System.Globalization;

namespace HesabYar.Core.Services;

/// <summary>
/// The only place that converts between Gregorian (stored) and Jalali (shown) dates.
/// Uses the framework's PersianCalendar, so no extra package is needed.
/// </summary>
public sealed class JalaliDateService
{
    public const int MinYear = 1300;
    public const int MaxYear = 1600;

    private static readonly PersianCalendar Pc = new();

    public static readonly string[] MonthNames =
    {
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    };

    public DateTime Today => DateTime.Today;

    public (int Year, int Month, int Day) ToJalali(DateTime date) =>
        (Pc.GetYear(date), Pc.GetMonth(date), Pc.GetDayOfMonth(date));

    /// <summary>Jalali "yyyy/MM/dd" with ASCII digits (useful for searching).</summary>
    public string ToJalaliAscii(DateTime date)
    {
        var (y, m, d) = ToJalali(date);
        return $"{y:0000}/{m:00}/{d:00}";
    }

    /// <summary>Jalali "yyyy/MM/dd" with Persian digits, as shown in the UI.</summary>
    public string Format(DateTime date) => TextTools.ToPersianDigits(ToJalaliAscii(date));

    public string FormatLong(DateTime date)
    {
        var (y, m, d) = ToJalali(date);
        return TextTools.ToPersianDigits($"{d} {MonthNames[m - 1]} {y}");
    }

    public bool TryFromJalali(int year, int month, int day, out DateTime date)
    {
        date = default;
        if (year < MinYear || year > MaxYear) return false;
        if (month < 1 || month > 12) return false;
        if (day < 1 || day > Pc.GetDaysInMonth(year, month)) return false;
        date = Pc.ToDateTime(year, month, day, 0, 0, 0, 0);
        return true;
    }

    /// <summary>Parses "1405/08/25" (Persian or ASCII digits, '/', '-' or '.' separators).</summary>
    public bool TryParse(string? text, out DateTime date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = TextTools.ToLatinDigits(text).Split(new[] { '/', '-', '.', '٫' });
        for (var i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
        if (parts.Length != 3) return false;
        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var y)) return false;
        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m)) return false;
        if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var d)) return false;
        return TryFromJalali(y, m, d, out date);
    }

    /// <summary>Safe for storage: a plausible Gregorian date.</summary>
    public bool IsStorable(DateTime date) => date.Year >= 1921 && date.Year <= 2221;

    public string FormatTimestamp(DateTime utc)
    {
        var local = utc.Kind == DateTimeKind.Utc ? utc.ToLocalTime() : DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
        return TextTools.ToPersianDigits($"{ToJalaliAscii(local)} {local:HH:mm}");
    }
}
