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
        Heading = side == PartySide.Purchase ? "خرید" : "فروش";
        InvoicesLabel = side == PartySide.Purchase ? "جمع فاکتورهای خرید" : "جمع فاکتورهای فروش";
        PaymentsLabel = side == PartySide.Purchase ? "جمع پرداخت‌ها" : "جمع دریافت‌ها";
        ChartTitle = side == PartySide.Purchase ? "وضعیت حساب عمده‌فروشان" : "وضعیت حساب مشتریان";
    }

    public PartySide Side { get; }
    public string Heading { get; }
    public string InvoicesLabel { get; }
    public string PaymentsLabel { get; }
    public string ChartTitle { get; }

    [ObservableProperty] private string _invoiceTotalText = "۰ تومان";
    [ObservableProperty] private string _paymentTotalText = "۰ تومان";
    [ObservableProperty] private string _countsText = "";
    [ObservableProperty] private string _weOweText = "۰ تومان";
    [ObservableProperty] private string _owedToUsText = "۰ تومان";
    [ObservableProperty] private string _weOweCountText = "";
    [ObservableProperty] private string _owedCountText = "";
    [ObservableProperty] private double _weOweFraction;
    [ObservableProperty] private double _owedFraction;

    public void Apply(SideSummary s)
    {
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

    public DashboardViewModel(Database db, LedgerService ledger, ConflictService conflicts) : base(db)
    {
        _ledger = ledger;
        _conflicts = conflicts;
        Title = "حساب‌یار";
    }

    public SideCardViewModel Purchase { get; } = new(PartySide.Purchase);
    public SideCardViewModel Sales { get; } = new(PartySide.Sales);

    [ObservableProperty] private int _conflictCount;
    [ObservableProperty] private bool _hasConflicts;
    [ObservableProperty] private string _conflictText = "";

    protected override async Task LoadAsync()
    {
        Purchase.Apply(await _ledger.GetSideSummaryAsync(PartySide.Purchase));
        Sales.Apply(await _ledger.GetSideSummaryAsync(PartySide.Sales));
        ConflictCount = await _conflicts.CountAsync();
        HasConflicts = ConflictCount > 0;
        ConflictText = $"{TextTools.FormatInt(ConflictCount)} مورد تعارض پس از ادغام نیاز به بررسی دارد";
    }

    [RelayCommand] private Task OpenPurchase() => Nav.GoAsync(Nav.Parties, ("side", PartySide.Purchase));
    [RelayCommand] private Task OpenSales() => Nav.GoAsync(Nav.Parties, ("side", PartySide.Sales));
    [RelayCommand] private Task OpenReports() => Nav.GoAsync(Nav.Reports);
    [RelayCommand] private Task OpenBackup() => Nav.GoAsync(Nav.Backup);
    [RelayCommand] private Task OpenConflicts() => Nav.GoAsync(Nav.Conflicts);
}
