using HesabYar.Core.Data;
using HesabYar.Core.Models;

namespace HesabYar.Core.Services;

/// <summary>
/// The user-editable words of the app, available everywhere without injection.
/// <see cref="SettingsService"/> fills these from the database at start-up and after every save.
/// </summary>
public static class AppTerms
{
    public static string Currency { get; set; } = SettingsService.Defaults[SettingsService.KCurrency];
    public static string Wholesaler { get; set; } = SettingsService.Defaults[SettingsService.KWholesaler];
    public static string Wholesalers { get; set; } = SettingsService.Defaults[SettingsService.KWholesalers];
    public static string Customer { get; set; } = SettingsService.Defaults[SettingsService.KCustomer];
    public static string Customers { get; set; } = SettingsService.Defaults[SettingsService.KCustomers];
    public static string PurchaseName { get; set; } = SettingsService.Defaults[SettingsService.KPurchase];
    public static string ExpensesName { get; set; } = SettingsService.Defaults[SettingsService.KExpenses];
    public static string SalesName { get; set; } = SettingsService.Defaults[SettingsService.KSales];
    public static long HighDebtThreshold { get; set; } = 200_000_000;

    public static void Reset() => SettingsService.Apply(SettingsService.Defaults);
}

/// <summary>Reads and writes the editable texts and options in the AppSettings table (so they travel with backups).</summary>
public sealed class SettingsService
{
    public const string KAppName = "Text.AppName";
    public const string KSubtitle = "Text.Subtitle";
    public const string KPurchase = "Text.Purchase";
    public const string KSales = "Text.Sales";
    public const string KExpenses = "Text.Expenses";
    public const string KReports = "Text.Reports";
    public const string KBackup = "Text.Backup";
    public const string KBoxPurchase = "Text.BoxPurchase";
    public const string KBoxSales = "Text.BoxSales";
    public const string KBoxExpenses = "Text.BoxExpenses";
    public const string KBoxProfit = "Text.BoxProfit";
    public const string KWholesaler = "Text.Wholesaler";
    public const string KWholesalers = "Text.Wholesalers";
    public const string KCustomer = "Text.Customer";
    public const string KCustomers = "Text.Customers";
    public const string KCurrency = "Text.Currency";
    public const string KThreshold = "Option.HighDebtThreshold";

    public static readonly IReadOnlyDictionary<string, string> Defaults = new Dictionary<string, string>
    {
        [KAppName] = "حساب‌یار",
        [KSubtitle] = "حسابداری ساده و آفلاین",
        [KPurchase] = "خرید",
        [KSales] = "فروش",
        [KExpenses] = "هزینه‌ها",
        [KReports] = "گزارش‌ها",
        [KBackup] = "پشتیبان‌گیری",
        [KBoxPurchase] = "خرید",
        [KBoxSales] = "فروش",
        [KBoxExpenses] = "هزینه‌ها",
        [KBoxProfit] = "سود مجموعه",
        [KWholesaler] = "عمده‌فروش",
        [KWholesalers] = "عمده‌فروشان",
        [KCustomer] = "مشتری",
        [KCustomers] = "مشتریان",
        [KCurrency] = "تومان",
        [KThreshold] = "200000000",
    };

    public const int MaxTextLength = 60;
    public const long MaxThreshold = 999_999_999_999_999;

    /// <summary>Raised after a save/reset so open pages can refresh their titles.</summary>
    public static event Action? Changed;

    private readonly Database _db;
    private Dictionary<string, string> _values = new(Defaults);

    public SettingsService(Database db)
    {
        _db = db;
    }

    public string Get(string key) => _values.TryGetValue(key, out var v) ? v : Defaults[key];

    public string AppName => Get(KAppName);

    public async Task LoadAsync()
    {
        var rows = await _db.Connection.QueryAsync<AppSetting>("SELECT * FROM AppSettings");
        var dict = new Dictionary<string, string>(Defaults);
        foreach (var r in rows)
            if (Defaults.ContainsKey(r.Key) && !string.IsNullOrWhiteSpace(r.Value))
                dict[r.Key] = r.Value!;
        _values = dict;
        Apply(dict);
    }

    internal static void Apply(IReadOnlyDictionary<string, string> v)
    {
        string T(string k) => v.TryGetValue(k, out var s) && !string.IsNullOrWhiteSpace(s) ? s : Defaults[k];
        AppTerms.Currency = T(KCurrency);
        AppTerms.Wholesaler = T(KWholesaler);
        AppTerms.Wholesalers = T(KWholesalers);
        AppTerms.Customer = T(KCustomer);
        AppTerms.Customers = T(KCustomers);
        AppTerms.PurchaseName = T(KPurchase);
        AppTerms.SalesName = T(KSales);
        AppTerms.ExpensesName = T(KExpenses);
        AppTerms.HighDebtThreshold = long.TryParse(T(KThreshold), out var th) && th >= 0 ? th : 200_000_000;
    }

    /// <summary>Validates and stores the given values (keys not in the editable set are ignored). Blank text = default.</summary>
    public async Task SaveAsync(IReadOnlyDictionary<string, string> values)
    {
        var clean = new Dictionary<string, string>();
        foreach (var pair in values)
        {
            var key = pair.Key;
            var raw = pair.Value;
            if (!Defaults.ContainsKey(key)) continue;
            var text = (raw ?? "").Trim();
            if (key == KThreshold)
            {
                var latin = TextTools.ToLatinDigits(text).Replace(",", "").Replace("٬", "").Replace(" ", "");
                if (latin.Length == 0) { clean[key] = Defaults[key]; continue; }
                if (!long.TryParse(latin, out var n) || n < 0 || n > MaxThreshold)
                    throw new Infrastructure.UserException("حد بدهی باید یک عدد معتبر (صفر یا بیشتر) باشد.");
                clean[key] = n.ToString();
                continue;
            }
            if (key != KSubtitle && text.Length > MaxTextLength) // the subtitle has no length limit
                throw new Infrastructure.UserException($"هر متن حداکثر {MaxTextLength} حرف می‌تواند باشد.");
            clean[key] = text.Length == 0 ? Defaults[key] : text;
        }

        await _db.Connection.RunInTransactionAsync(c =>
        {
            foreach (var pair in clean)
                c.InsertOrReplace(new AppSetting { Key = pair.Key, Value = pair.Value });
        });
        await LoadAsync();
        Changed?.Invoke();
    }

    public async Task ResetAsync()
    {
        await _db.Connection.ExecuteAsync("DELETE FROM AppSettings WHERE \"Key\" LIKE 'Text.%' OR \"Key\" LIKE 'Option.%'");
        await LoadAsync();
        Changed?.Invoke();
    }
}
