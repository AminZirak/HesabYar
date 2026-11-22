using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesabYar.App.Services;
using HesabYar.Core.Data;
using HesabYar.Core.Services;

namespace HesabYar.App.ViewModels;

/// <summary>One editable setting (a text or the high-debt limit) shown as a labelled input.</summary>
public sealed partial class SettingItem : ObservableObject
{
    public SettingItem(string key, string group, string label, string hint, bool numeric, bool showGroup)
    {
        Key = key;
        Group = group;
        Label = label;
        Hint = hint;
        IsNumeric = numeric;
        ShowGroup = showGroup;
    }

    public string Key { get; }
    public string Group { get; }
    public string Label { get; }
    public string Hint { get; }
    public bool IsNumeric { get; }
    public bool ShowGroup { get; }
    public bool HasHint => !string.IsNullOrEmpty(Hint);
    public Keyboard Keyboard => IsNumeric ? Keyboard.Numeric : Keyboard.Default;
    public int MaxLength => IsNumeric ? 20 : Key == SettingsService.KSubtitle ? int.MaxValue : SettingsService.MaxTextLength;

    [ObservableProperty] private string _value = "";
}

public sealed partial class SettingsViewModel : BaseViewModel
{
    private readonly SettingsService _settings;

    private static readonly (string Key, string Group, string Label, string Hint, bool Numeric)[] Fields =
    {
        (SettingsService.KAppName, "صفحه اصلی", "نام برنامه (بالای صفحه و عنوان پنجره)", "", false),
        (SettingsService.KSubtitle, "صفحه اصلی", "متن زیر نام برنامه", "", false),
        (SettingsService.KPurchase, "صفحه اصلی", "دکمه بخش خرید", "", false),
        (SettingsService.KSales, "صفحه اصلی", "دکمه بخش فروش", "", false),
        (SettingsService.KExpenses, "صفحه اصلی", "دکمه بخش هزینه‌ها (و عنوان صفحه هزینه‌ها)", "", false),
        (SettingsService.KReports, "صفحه اصلی", "دکمه گزارش‌ها", "", false),
        (SettingsService.KBackup, "صفحه اصلی", "دکمه پشتیبان‌گیری", "", false),

        (SettingsService.KBoxPurchase, "عنوان باکس‌های صفحه اصلی", "باکس خرید", "", false),
        (SettingsService.KBoxSales, "عنوان باکس‌های صفحه اصلی", "باکس فروش", "", false),
        (SettingsService.KBoxExpenses, "عنوان باکس‌های صفحه اصلی", "باکس هزینه‌ها", "", false),
        (SettingsService.KBoxProfit, "عنوان باکس‌های صفحه اصلی", "باکس سود", "", false),

        (SettingsService.KWholesaler, "واژه‌ها", "عمده‌فروش (مفرد)", "", false),
        (SettingsService.KWholesalers, "واژه‌ها", "عمده‌فروشان (جمع)", "", false),
        (SettingsService.KCustomer, "واژه‌ها", "مشتری (مفرد)", "", false),
        (SettingsService.KCustomers, "واژه‌ها", "مشتریان (جمع)", "", false),
        (SettingsService.KCurrency, "واژه‌ها", "واحد پول", "مثلاً تومان", false),

        (SettingsService.KThreshold, "هشدار بدهی مشتری", "حد بدهی مشتری برای قرمز شدن ردیف", "ردیف مشتری که بیش از این مبلغ به مجموعه بدهکار باشد قرمز می‌شود. ۰ = همه بدهکاران", true),
    };

    public SettingsViewModel(Database db, SettingsService settings) : base(db)
    {
        _settings = settings;
        Title = "تنظیمات";
    }

    public ObservableCollection<SettingItem> Items { get; } = new();

    protected override async Task LoadAsync()
    {
        await _settings.LoadAsync();
        Items.Clear();
        string? lastGroup = null;
        foreach (var f in Fields)
        {
            var value = _settings.Get(f.Key);
            if (f.Numeric) value = TextTools.ToPersianDigits(value);
            Items.Add(new SettingItem(f.Key, f.Group, f.Label, f.Hint, f.Numeric, f.Group != lastGroup) { Value = value });
            lastGroup = f.Group;
        }
    }

    [RelayCommand]
    private Task Save() => RunAsync(async () =>
    {
        await _settings.SaveAsync(Items.ToDictionary(i => i.Key, i => i.Value));
        Toast.Show("تنظیمات ذخیره شد.");
        await LoadAsync();
    });

    [RelayCommand]
    private Task Reset() => RunAsync(async () =>
    {
        if (!await Dialogs.ConfirmAsync("بازگشت به پیش‌فرض", "همه متن‌ها و حد بدهی به مقدار اولیه برنامه برمی‌گردد. ادامه می‌دهید؟", "برگردان")) return;
        await _settings.ResetAsync();
        Toast.Show("مقادیر پیش‌فرض برگردانده شد.");
        await LoadAsync();
    });
}
