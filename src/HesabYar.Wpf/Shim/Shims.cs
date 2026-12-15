using System.Windows;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using Microsoft.Win32;

// These types mirror the small UI helpers of the MAUI app (same names, same namespace), so the shared
// view models compile unchanged. Here they are implemented with WPF.
namespace HesabYar.App.Services;

/// <summary>Stand-in for MAUI's Color: just a hex string that the XAML converter turns into a brush.</summary>
public readonly struct Color
{
    public Color(string hex) { Hex = hex; }
    public string Hex { get; }
    public static Color FromArgb(string hex) => new(hex);
}

public static class Colors
{
    public static readonly Color White = new("#FFFFFF");
}

/// <summary>Stand-in for MAUI's ImageSource: just a file path that the XAML converter loads.</summary>
public sealed class ImageSource
{
    public string Path { get; }
    private ImageSource(string path) { Path = path; }
    public static ImageSource FromFile(string path) => new(path);
}

/// <summary>Stand-in for MAUI's Keyboard (only used to tell numeric settings apart).</summary>
public sealed class Keyboard
{
    public static Keyboard Numeric { get; } = new();
    public static Keyboard Default { get; } = new();
}

/// <summary>Same contract as MAUI's IQueryAttributable: receives the navigation arguments.</summary>
public interface IQueryAttributable
{
    void ApplyQueryAttributes(IDictionary<string, object> query);
}

public static class Palette
{
    public static readonly Color Debt = Color.FromArgb("#C62828");
    public static readonly Color DebtLight = Color.FromArgb("#FDECEA");
    public static readonly Color Credit = Color.FromArgb("#2E7D32");
    public static readonly Color CreditLight = Color.FromArgb("#E8F5E9");
    public static readonly Color RowNormal = Colors.White;
    public static readonly Color RowNormalStroke = Color.FromArgb("#E1E6EB");
    public static readonly Color Settled = Color.FromArgb("#6B7785");
    public static readonly Color SettledLight = Color.FromArgb("#EEF1F4");

    public static Color Text(BalanceStatus s) => s switch
    {
        BalanceStatus.WeOwe => Debt,
        BalanceStatus.OwedToUs => Credit,
        _ => Settled
    };

    public static Color Back(BalanceStatus s) => s switch
    {
        BalanceStatus.WeOwe => DebtLight,
        BalanceStatus.OwedToUs => CreditLight,
        _ => SettledLight
    };
}

public static class WindowTitle
{
    public static void Set(string title)
    {
        var w = Application.Current?.MainWindow;
        if (w != null) w.Title = string.IsNullOrWhiteSpace(title) ? "حساب‌یار" : title;
    }
}

/// <summary>Small non-blocking message ("saved", "deleted"...) shown at the bottom of the main window.</summary>
public static class Toast
{
    public static event Action<string, bool>? Requested;

    public static void Show(string message, bool isError = false)
    {
        var d = Application.Current?.Dispatcher;
        if (d == null) return;
        d.BeginInvoke(new Action(() => Requested?.Invoke(message, isError)));
    }
}

public static class Dialogs
{
    public static Task<bool> ConfirmAsync(string title, string message, string accept = "بله", string cancel = "انصراف")
    {
        var danger = title.Contains("حذف") || title.Contains("هشدار") || title.Contains("غیرفعال");
        var result = Wpf.DialogWindow.Show(title, message,
            new[] { new Wpf.DialogButton(accept, danger ? Wpf.DialogKind.Danger : Wpf.DialogKind.Primary), new Wpf.DialogButton(cancel, Wpf.DialogKind.Secondary) },
            vertical: false);
        return Task.FromResult(result == accept);
    }

    public static Task AlertAsync(string title, string message)
    {
        Wpf.DialogWindow.Show(title, message, new[] { new Wpf.DialogButton("باشه", Wpf.DialogKind.Primary) }, vertical: false);
        return Task.CompletedTask;
    }

    public static Task ErrorAsync(Exception ex)
    {
        string msg;
        if (ex is UserException) msg = ex.Message;
        else if (IsNativeLibraryProblem(ex))
            msg = "ساخت فایل PDF روی این سیستم ممکن نیست (کتابخانه لازم در این نسخه ویندوز اجرا نمی‌شود).\n" +
                  "لطفاً از «خروجی Excel» استفاده کنید؛ فایل Excel را می‌توانید در Excel یا نرم‌افزارهای دیگر چاپ یا به PDF تبدیل کنید.";
        else msg = "خطای غیرمنتظره: " + ex.Message;
        return AlertAsync("خطا", msg);
    }

    private static bool IsNativeLibraryProblem(Exception? ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is DllNotFoundException || e is BadImageFormatException || e is TypeInitializationException || e is EntryPointNotFoundException)
                return true;
        return false;
    }

    /// <summary>Shows a list of choices; returns the chosen text or null when closed.</summary>
    public static Task<string?> ActionSheetAsync(string title, string cancel, string? destruction, params string[] buttons)
    {
        var list = new List<Wpf.DialogButton>();
        foreach (var b in buttons) list.Add(new Wpf.DialogButton(b, Wpf.DialogKind.Secondary));
        if (destruction != null) list.Add(new Wpf.DialogButton(destruction, Wpf.DialogKind.Danger));
        list.Add(new Wpf.DialogButton(cancel, Wpf.DialogKind.Plain));
        var r = Wpf.DialogWindow.Show(title, "", list.ToArray(), vertical: true);
        return Task.FromResult(r == cancel ? null : r);
    }
}

public static class Nav
{
    public const string Parties = "parties";
    public const string PartyEdit = "partyEdit";
    public const string PartyDetail = "partyDetail";
    public const string DocEdit = "docEdit";
    public const string DocDetail = "docDetail";
    public const string Image = "image";
    public const string Reports = "reports";
    public const string Backup = "backup";
    public const string Conflicts = "conflicts";
    public const string Expenses = "expenses";
    public const string ExpenseEdit = "expenseEdit";
    public const string Settings = "settings";

    public static Task GoAsync(string route, params (string Key, object Value)[] args)
    {
        var dict = new Dictionary<string, object>();
        foreach (var a in args) dict[a.Key] = a.Value;
        Wpf.Navigator.Instance.Push(route, dict);
        return Task.CompletedTask;
    }

    public static Task BackAsync()
    {
        Wpf.Navigator.Instance.Pop();
        return Task.CompletedTask;
    }

    public static Task HomeAsync()
    {
        Wpf.Navigator.Instance.PopToRoot();
        return Task.CompletedTask;
    }

    public static string S(this IDictionary<string, object> q, string key) =>
        q.TryGetValue(key, out var v) ? v?.ToString() ?? "" : "";

    public static T E<T>(this IDictionary<string, object> q, string key, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(q.S(key), out var e) ? e : fallback;
}

/// <summary>File pickers and save dialogs (standard Windows dialogs).</summary>
public sealed class FileService
{
    public bool CanTakePhoto => false;

    public Task<List<Core.Services.NewAttachment>> PickImagesAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "انتخاب تصویر",
            Multiselect = true,
            Filter = "تصاویر|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp|همه فایل‌ها|*.*"
        };
        var list = new List<Core.Services.NewAttachment>();
        if (dlg.ShowDialog() == true)
            foreach (var f in dlg.FileNames) list.Add(CopyToCache(f));
        return Task.FromResult(list);
    }

    public Task<Core.Services.NewAttachment?> TakePhotoAsync() => Task.FromResult<Core.Services.NewAttachment?>(null);

    public Task<string?> PickBackupFileAsync()
    {
        var dlg = new OpenFileDialog { Title = "انتخاب فایل پشتیبان", Filter = "فایل پشتیبان (*.zip)|*.zip|همه فایل‌ها|*.*" };
        if (dlg.ShowDialog() != true) return Task.FromResult<string?>(null);
        return Task.FromResult<string?>(CopyToCache(dlg.FileName).SourcePath);
    }

    private static Core.Services.NewAttachment CopyToCache(string source)
    {
        var dir = System.IO.Path.Combine(TempRoot, "picked");
        Directory.CreateDirectory(dir);
        var dest = System.IO.Path.Combine(dir, Guid.NewGuid().ToString("N") + System.IO.Path.GetExtension(source));
        File.Copy(source, dest, true);
        return new Core.Services.NewAttachment { SourcePath = dest, OriginalName = System.IO.Path.GetFileName(source) };
    }

    public static void TryDelete(string? path)
    {
        try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
    }

    public Task<bool> SaveFileAsync(string sourcePath, string suggestedName, string mimeType)
    {
        var ext = System.IO.Path.GetExtension(suggestedName).TrimStart('.');
        var label = ext switch { "xlsx" => "فایل Excel", "pdf" => "فایل PDF", "zip" => "فایل پشتیبان", _ => "فایل" };
        var dlg = new SaveFileDialog
        {
            Title = "ذخیره فایل",
            FileName = suggestedName,
            DefaultExt = "." + ext,
            AddExtension = true,
            OverwritePrompt = true,
            Filter = $"{label} (*.{ext})|*.{ext}|همه فایل‌ها|*.*"
        };
        if (dlg.ShowDialog() != true) return Task.FromResult(false);
        File.Copy(sourcePath, dlg.FileName, true);
        return Task.FromResult(true);
    }

    private static string TempRoot => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "HesabYar");

    public static string NewTempPath(string fileName)
    {
        var dir = System.IO.Path.Combine(TempRoot, "out");
        Directory.CreateDirectory(dir);
        return System.IO.Path.Combine(dir, fileName);
    }
}

/// <summary>Registers the bundled Vazirmatn font files with the PDF engine (it cannot see WPF resources).</summary>
public static class PdfFonts
{
    private static bool _done;

    public static Task EnsureRegisteredAsync()
    {
        if (_done) return Task.CompletedTask;
        _done = true;
        foreach (var file in new[] { "Vazirmatn-Regular.ttf", "Vazirmatn-Bold.ttf" })
        {
            try
            {
                var info = Application.GetResourceStream(new Uri("pack://application:,,,/Fonts/" + file));
                if (info == null) continue;
                using var copy = new MemoryStream();
                info.Stream.CopyTo(copy);
                copy.Position = 0;
                QuestPDF.Drawing.FontManager.RegisterFontWithCustomName("Vazirmatn", copy);
            }
            catch
            {
                // font missing or PDF engine unavailable: the export itself reports the real problem
            }
        }
        return Task.CompletedTask;
    }
}
