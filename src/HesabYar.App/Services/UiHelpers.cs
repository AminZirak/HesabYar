using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;

namespace HesabYar.App.Services;

/// <summary>Colours used for the financial status of an account.</summary>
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

/// <summary>Small non-blocking message ("saved", "deleted"...) shown by every page's ToastView.</summary>
public static class Toast
{
    public static event Action<string, bool>? Requested;

    public static void Show(string message, bool isError = false) =>
        MainThread.BeginInvokeOnMainThread(() => Requested?.Invoke(message, isError));
}

public static class Dialogs
{
    private static Page? CurrentPage => Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;

    public static async Task<bool> ConfirmAsync(string title, string message, string accept = "بله", string cancel = "انصراف")
    {
        var page = CurrentPage;
        if (page == null) return false;
        return await page.DisplayAlert(title, message, accept, cancel);
    }

    public static async Task AlertAsync(string title, string message)
    {
        var page = CurrentPage;
        if (page == null) return;
        await page.DisplayAlert(title, message, "باشه");
    }

    public static Task ErrorAsync(Exception ex)
    {
        var msg = ex is UserException ? ex.Message : "خطای غیرمنتظره: " + ex.Message;
        return AlertAsync("خطا", msg);
    }

    public static async Task<string?> ActionSheetAsync(string title, string cancel, string? destruction, params string[] buttons)
    {
        var page = CurrentPage;
        if (page == null) return null;
        return await page.DisplayActionSheet(title, cancel, destruction, buttons);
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
        foreach (var (k, v) in args) dict[k] = v;
        return Shell.Current.GoToAsync(route, dict);
    }

    public static Task BackAsync() => Shell.Current.GoToAsync("..");

    public static Task HomeAsync() => Shell.Current.GoToAsync("//dashboard");

    public static string S(this IDictionary<string, object> q, string key) =>
        q.TryGetValue(key, out var v) ? v?.ToString() ?? "" : "";

    public static T E<T>(this IDictionary<string, object> q, string key, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(q.S(key), out var e) ? e : fallback;
}
