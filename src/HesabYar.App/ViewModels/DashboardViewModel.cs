using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesabYar.App.Services;
using HesabYar.Core.Data;
using HesabYar.Core.Models;
using HesabYar.Core.Services;

namespace HesabYar.App.ViewModels;

/// <summary>One half of the dashboard (purchases or sales).</summary>
public sealed partial class SideCardViewModel : ObservableObject
{
    public SideCardViewModel(PartySide side)
    {
        Side = side;
        _heading = side == PartySide.Purchase ? AppTerms.PurchaseName : AppTerms.SalesName;
        InvoicesLabel = side == PartySide.Purchase ? "جمع فاکتورهای خرید" : "جمع فاکتورهای فروش";
        PaymentsLabel = side == PartySide.Purchase ? "جمع پرداخت‌ها" : "جمع دریافت‌ها";
    }

    public PartySide Side { get; }
    [ObservableProperty] private string _heading;
    public string InvoicesLabel { get; }
    public string PaymentsLabel { get; }
    public string ChartTitle => Side == PartySide.Purchase ? $"وضعیت حساب {AppTerms.Wholesalers}" : $"وضعیت حساب {AppTerms.Customers}";

    [ObservableProperty] private string _invoiceTotalText = TextTools.FormatToman(0);
    [ObservableProperty] private string _paymentTotalText = TextTools.FormatToman(0);
    [ObservableProperty] private string _countsText = "";
    [ObservableProperty] private string _weOweText = TextTools.FormatToman(0);
    [ObservableProperty] private string _owedToUsText = TextTools.FormatToman(0);
    [ObservableProperty] private string _weOweCountText = "";
    [ObservableProperty] private string _owedCountText = "";
    [ObservableProperty] private double _weOweFraction;
    [ObservableProperty] private double _owedFraction;

    public void Apply(SideSummary s)
    {
        Heading = Side == PartySide.Purchase ? AppTerms.PurchaseName : AppTerms.SalesName;
        OnPropertyChanged(nameof(ChartTitle));
        InvoiceTotalText = TextTools.FormatToman(s.InvoiceTotal);
        PaymentTotalText = TextTools.FormatToman(s.PaymentTotal);
        CountsText = $"{TextTools.FormatInt(s.PartyCount)} {Side.PartyTitle()} • {TextTools.FormatInt(s.InvoiceCount)} فاکتور • " +
                     $"{TextTools.FormatInt(s.PaymentCount)} {(Side == PartySide.Purchase ? "پرداخت" : "دریافت")}";
        WeOweText = TextTools.FormatToman(s.WeOweTotal);
        OwedToUsText = TextTools.FormatToman(s.OwedToUsTotal);
        WeOweCountText = $"{TextTools.FormatInt(s.WeOweParties)} {Side.PartyTitle()}";
        OwedCountText = $"{TextTools.FormatInt(s.OwedToUsParties)} {Side.PartyTitle()}";
        var max = Math.Max(s.WeOweTotal, s.OwedToUsTotal);
        WeOweFraction = max == 0 ? 0 : (double)s.WeOweTotal / max;
        OwedFraction = max == 0 ? 0 : (double)s.OwedToUsTotal / max;
    }
}

public sealed partial class DashboardViewModel : BaseViewModel
{
    private readonly LedgerService _ledger;
    private readonly ConflictService _conflicts;
    private readonly SettingsService _settings;

    public DashboardViewModel(Database db, LedgerService ledger, ConflictService conflicts, SettingsService settings) : base(db)
    {
        _ledger = ledger;
        _conflicts = conflicts;
        _settings = settings;
        Title = SettingsService.Defaults[SettingsService.KAppName];
        ApplyTexts();
    }

    public SideCardViewModel Purchase { get; } = new(PartySide.Purchase);
    public SideCardViewModel Sales { get; } = new(PartySide.Sales);

    // editable texts (Settings page)
    [ObservableProperty] private string _appName = "";
    [ObservableProperty] private string _subtitle = "";
    [ObservableProperty] private string _purchaseButton = "";
    [ObservableProperty] private string _salesButton = "";
    [ObservableProperty] private string _expensesButton = "";
    [ObservableProperty] private string _reportsButton = "";
    [ObservableProperty] private string _backupButton = "";
    [ObservableProperty] private string _expensesBoxTitle = "";
    [ObservableProperty] private string _profitBoxTitle = "";

    // expenses box
    [ObservableProperty] private string _expenseTotalText = TextTools.FormatToman(0);
    [ObservableProperty] private string _expenseCountText = "";

    // profit box
    [ObservableProperty] private string _profitText = TextTools.FormatToman(0);
    [ObservableProperty] private string _profitKindText = "";
    [ObservableProperty] private Color _profitColor = Palette.Settled;
    [ObservableProperty] private Color _profitBack = Palette.SettledLight;
    [ObservableProperty] private string _profitSalesText = "";
    [ObservableProperty] private string _profitPurchaseText = "";
    [ObservableProperty] private string _profitExpenseText = "";

    [ObservableProperty] private int _conflictCount;
    [ObservableProperty] private bool _hasConflicts;
    [ObservableProperty] private string _conflictText = "";

    private string Get(string key) => _settings.Get(key);

    private void ApplyTexts()
    {
        AppName = Get(SettingsService.KAppName);
        Title = AppName;
        Subtitle = Get(SettingsService.KSubtitle);
        PurchaseButton = Get(SettingsService.KPurchase);
        SalesButton = Get(SettingsService.KSales);
        ExpensesButton = Get(SettingsService.KExpenses);
        ReportsButton = Get(SettingsService.KReports);
        BackupButton = Get(SettingsService.KBackup);
        ExpensesBoxTitle = Get(SettingsService.KBoxExpenses);
        ProfitBoxTitle = Get(SettingsService.KBoxProfit);
    }

    protected override async Task LoadAsync()
    {
        await _settings.LoadAsync(); // also picks up settings that came with a restored backup
        ApplyTexts();
#if WPF
        WindowTitle.Set(AppName);
#else
        if (Application.Current?.Windows.FirstOrDefault() is { } w) w.Title = AppName;
#endif

        var purchase = await _ledger.GetSideSummaryAsync(PartySide.Purchase);
        var sales = await _ledger.GetSideSummaryAsync(PartySide.Sales);
        Purchase.Apply(purchase);
        Sales.Apply(sales);
        Purchase.Heading = Get(SettingsService.KBoxPurchase);
        Sales.Heading = Get(SettingsService.KBoxSales);

        var o = await _ledger.GetOverviewAsync();
        ExpenseTotalText = TextTools.FormatToman(o.ExpenseTotal);
        ExpenseCountText = $"{TextTools.FormatInt(o.ExpenseCount)} مورد هزینه";

        ProfitText = TextTools.FormatToman(Math.Abs(o.Profit));
        ProfitKindText = o.Profit > 0 ? "سود" : o.Profit < 0 ? "زیان" : "سربه‌سر";
        ProfitColor = o.Profit > 0 ? Palette.Credit : o.Profit < 0 ? Palette.Debt : Palette.Settled;
        ProfitBack = o.Profit > 0 ? Palette.CreditLight : o.Profit < 0 ? Palette.DebtLight : Palette.SettledLight;
        ProfitSalesText = TextTools.FormatToman(o.SalesTotal);
        ProfitPurchaseText = TextTools.FormatToman(o.PurchaseTotal);
        ProfitExpenseText = TextTools.FormatToman(o.ExpenseTotal);

        ConflictCount = await _conflicts.CountAsync();
        HasConflicts = ConflictCount > 0;
        ConflictText = $"{TextTools.FormatInt(ConflictCount)} مورد تعارض پس از ادغام نیاز به بررسی دارد";
    }

    [RelayCommand] private Task OpenPurchase() => Nav.GoAsync(Nav.Parties, ("side", PartySide.Purchase));
    [RelayCommand] private Task OpenSales() => Nav.GoAsync(Nav.Parties, ("side", PartySide.Sales));
    [RelayCommand] private Task OpenExpenses() => Nav.GoAsync(Nav.Expenses);
    [RelayCommand] private Task OpenReports() => Nav.GoAsync(Nav.Reports);
    [RelayCommand] private Task OpenBackup() => Nav.GoAsync(Nav.Backup);
    [RelayCommand] private Task OpenConflicts() => Nav.GoAsync(Nav.Conflicts);
}
