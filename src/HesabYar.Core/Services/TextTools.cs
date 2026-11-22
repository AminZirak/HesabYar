using System.Globalization;
using System.Text;

namespace HesabYar.Core.Services;

/// <summary>Digit conversion, amount formatting/parsing and Persian text normalisation.</summary>
public static class TextTools
{
    private const char PersianThousands = '٬';

    /// <summary>Converts Persian (۰-۹) and Arabic-Indic (٠-٩) digits to ASCII digits.</summary>
    public static string ToLatinDigits(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (ch >= '۰' && ch <= '۹') sb.Append((char)('0' + (ch - '۰')));
            else if (ch >= '٠' && ch <= '٩') sb.Append((char)('0' + (ch - '٠')));
            else sb.Append(ch);
        }
        return sb.ToString();
    }

    public static string ToPersianDigits(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
            sb.Append(ch >= '0' && ch <= '9' ? (char)('۰' + (ch - '0')) : ch);
        return sb.ToString();
    }

    /// <summary>Whole Toman with thousands separators and Persian digits, e.g. ۱٬۲۳۴٬۰۰۰.</summary>
    public static string FormatAmount(long amount)
    {
        var s = amount.ToString("N0", CultureInfo.InvariantCulture).Replace(',', PersianThousands);
        return ToPersianDigits(s);
    }

    public static string FormatToman(long amount) => FormatAmount(amount) + " " + AppTerms.Currency;

    public static string FormatInt(int n) => ToPersianDigits(n.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Parses user input like "۱٬۲۳۴٬۵۰۰" or "1,234,500" into whole Toman.
    /// Returns false for empty input, letters, decimals or negative numbers.
    /// </summary>
    public static bool TryParseAmount(string? text, out long amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var latin = ToLatinDigits(text);
        var sb = new StringBuilder();
        foreach (var ch in latin)
        {
            if (char.IsDigit(ch)) sb.Append(ch);
            else if (ch is ',' or '٬' or '،' or ' ' or ' ' or '‌') continue;
            else return false;
        }
        if (sb.Length == 0 || sb.Length > 15) return false;
        return long.TryParse(sb.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out amount);
    }

    /// <summary>Only digits (ASCII) of the text; used for phone numbers and ids.</summary>
    public static string DigitsOnly(string? s)
    {
        var latin = ToLatinDigits(s);
        var sb = new StringBuilder();
        foreach (var ch in latin) if (char.IsDigit(ch)) sb.Append(ch);
        return sb.ToString();
    }

    /// <summary>Unifies Arabic/Persian letter variants, drops ZWNJ and lowercases, for searching.</summary>
    public static string NormalizeForSearch(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Trim())
        {
            switch (ch)
            {
                case 'ي': case 'ى': sb.Append('ی'); break;
                case 'ك': sb.Append('ک'); break;
                case '‌': case '‍': case '‏': case '‎': break;
                default: sb.Append(char.ToLowerInvariant(ch)); break;
            }
        }
        return ToLatinDigits(sb.ToString());
    }

    public static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
