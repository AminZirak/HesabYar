using HesabYar.Core.Services;
using Xunit;

namespace HesabYar.Tests;

public class TextAndDateTests
{
    [Fact]
    public void Digits_roundtrip()
    {
        Assert.Equal("1234567890", TextTools.ToLatinDigits("۱۲۳۴۵۶۷۸۹۰"));
        Assert.Equal("1234", TextTools.ToLatinDigits("١٢٣٤"));
        Assert.Equal("۱۲۳", TextTools.ToPersianDigits("123"));
    }

    [Fact]
    public void FormatAmount_uses_persian_digits_and_separator()
    {
        Assert.Equal("۱٬۲۳۴٬۰۰۰", TextTools.FormatAmount(1_234_000));
        Assert.Equal("۰", TextTools.FormatAmount(0));
        Assert.Equal("۱٬۲۳۴٬۰۰۰ تومان", TextTools.FormatToman(1_234_000));
    }

    [Theory]
    [InlineData("1234500", 1234500)]
    [InlineData("۱٬۲۳۴٬۵۰۰", 1234500)]
    [InlineData("1,234,500", 1234500)]
    [InlineData(" ۵۰۰ ", 500)]
    public void TryParseAmount_accepts(string text, long expected)
    {
        Assert.True(TextTools.TryParseAmount(text, out var v));
        Assert.Equal(expected, v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("12.5")]
    [InlineData("-100")]
    [InlineData("1234567890123456")]
    public void TryParseAmount_rejects(string text) => Assert.False(TextTools.TryParseAmount(text, out _));

    [Fact]
    public void Search_normalisation_unifies_arabic_letters_and_zwnj()
    {
        Assert.Equal(TextTools.NormalizeForSearch("علي"), TextTools.NormalizeForSearch("علی"));
        Assert.Equal(TextTools.NormalizeForSearch("كتاب"), TextTools.NormalizeForSearch("کتاب"));
        Assert.Equal(TextTools.NormalizeForSearch("می‌شود"), TextTools.NormalizeForSearch("میشود"));
    }

    [Fact]
    public void Jalali_known_dates()
    {
        var d = new JalaliDateService();
        // 1 Farvardin 1404 = 21 March 2025
        Assert.Equal((1404, 1, 1), d.ToJalali(new DateTime(2025, 3, 21)));
        Assert.Equal("1404/01/01", d.ToJalaliAscii(new DateTime(2025, 3, 21)));
        Assert.Equal("۱۴۰۴/۰۱/۰۱", d.Format(new DateTime(2025, 3, 21)));

        Assert.True(d.TryFromJalali(1404, 1, 1, out var g));
        Assert.Equal(new DateTime(2025, 3, 21), g.Date);
    }

    [Fact]
    public void Jalali_leap_year_and_invalid_dates()
    {
        var d = new JalaliDateService();
        Assert.True(d.TryFromJalali(1403, 12, 30, out _));  // 1403 is a leap year
        Assert.False(d.TryFromJalali(1404, 12, 30, out _)); // 1404 is not
        Assert.False(d.TryFromJalali(1404, 7, 31, out _));  // Mehr has 30 days
        Assert.True(d.TryFromJalali(1404, 6, 31, out _));   // Shahrivar has 31
        Assert.False(d.TryFromJalali(1404, 13, 1, out _));
        Assert.False(d.TryFromJalali(1404, 0, 1, out _));
    }

    [Fact]
    public void Jalali_parse_accepts_persian_digits_and_separators()
    {
        var d = new JalaliDateService();
        Assert.True(d.TryParse("۱۴۰۴/۰۱/۰۱", out var a));
        Assert.True(d.TryParse("1404-1-1", out var b));
        Assert.Equal(a, b);
        Assert.False(d.TryParse("1404/13/01", out _));
        Assert.False(d.TryParse("hello", out _));
        Assert.False(d.TryParse("1404/01", out _));
        Assert.False(d.TryParse("", out _));
    }

    [Fact]
    public void Jalali_roundtrip_over_many_days()
    {
        var d = new JalaliDateService();
        for (var day = new DateTime(2020, 1, 1); day < new DateTime(2030, 1, 1); day = day.AddDays(7))
        {
            var (y, m, dd) = d.ToJalali(day);
            Assert.True(d.TryFromJalali(y, m, dd, out var back));
            Assert.Equal(day.Date, back.Date);
        }
    }
}
