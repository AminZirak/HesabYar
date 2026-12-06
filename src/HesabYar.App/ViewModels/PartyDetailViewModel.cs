using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesabYar.App.Services;
using HesabYar.Core.Data;
using HesabYar.Core.Models;
using HesabYar.Core.Services;

namespace HesabYar.App.ViewModels;

public sealed class DocRow
{
    public DocRow(DocumentItem d, JalaliDateService dates)
    {
        Item = d;
        Id = d.Id;
        Kind = d.Kind;
        DateText = dates.Format(d.Date);
        AmountText = TextTools.FormatToman(d.Amount);
        Description = d.Description ?? "";
        HasDescription = !string.IsNullOrWhiteSpace(d.Description);
        LinkText = d.IsLinked && d.CounterpartyName != null
            ? (d.IsMirror ? $"🔁 واریز از طرف {AppTerms.Customer} «{d.CounterpartyName}»" : $"🔁 واریز به حساب «{d.CounterpartyName}»")
            : "";
        HasLink = LinkText.Length > 0;
        AttachmentText = d.AttachmentCount > 0 ? $"📎 {TextTools.FormatInt(d.AttachmentCount)}" : "";
    }

    public DocumentItem Item { get; }
    public string Id { get; }
    public DocKind Kind { get; }
    public string DateText { get; }
    public string AmountText { get; }
    public string Description { get; }
    public bool HasDescription { get; }
    public string AttachmentText { get; }
    public string LinkText { get; }
    public bool HasLink { get; }
}

public sealed partial class PartyDetailViewModel : BaseViewModel, IQueryAttributable
{
    private readonly PartyService _parties;
    private readonly LedgerService _ledger;
    private readonly DocumentService _docs;
    private readonly JalaliDateService _dates;
    private readonly BackupService _backup;

    public PartyDetailViewModel(Database db, PartyService parties, LedgerService ledger, DocumentService docs, JalaliDateService dates, BackupService backup) : base(db)
    {
        _backup = backup;
        _parties = parties;
        _ledger = ledger;
        _docs = docs;
        _dates = dates;
    }

    public PartySide Side { get; private set; } = PartySide.Purchase;
    public string PartyId { get; private set; } = "";
    public ObservableCollection<DocRow> Items { get; } = new();

    // person info
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _infoText = "";
    [ObservableProperty] private bool _hasInfo;
    [ObservableProperty] private bool _isInactive;

    // totals
    [ObservableProperty] private string _invoicesLabel = "";
    [ObservableProperty] private string _paymentsLabel = "";
    [ObservableProperty] private string _invoicesTotalText = "";
    [ObservableProperty] private string _paymentsTotalText = "";
    [ObservableProperty] private string _balanceText = "";
    [ObservableProperty] private string _balanceSentence = "";
    [ObservableProperty] private Color _balanceColor = Palette.Settled;
    [ObservableProperty] private Color _balanceBack = Palette.SettledLight;

    // tabs / list
    [ObservableProperty] private bool _showInvoices = true;
    [ObservableProperty] private string _addText = "";
    [ObservableProperty] private string _emptyText = "";
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _listSummary = "";

    // filter / sort
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private bool _newestFirst = true;
    [ObservableProperty] private bool _filterVisible;
    [ObservableProperty] private string _sortText = "جدیدترین";

    public bool ShowPayments => !ShowInvoices;
    public string InvoiceTabText => Side.InvoiceKind().Title() + "‌ها";
    public string PaymentTabText => Side == PartySide.Purchase ? "پرداخت‌ها" : "دریافت‌ها";

    public DocKind CurrentKind => ShowInvoices ? Side.InvoiceKind() : Side.PaymentKind();

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        Side = query.E("side", PartySide.Purchase);
        PartyId = query.S("partyId");
        InvoicesLabel = Side == PartySide.Purchase ? "مجموع فاکتورهای خرید" : "مجموع فاکتورهای فروش";
        PaymentsLabel = Side == PartySide.Purchase ? "مجموع پرداخت‌ها" : "مجموع دریافت‌ها";
        OnPropertyChanged(nameof(InvoiceTabText));
        OnPropertyChanged(nameof(PaymentTabText));
        UpdateTexts();
        ReloadIfVisible();
    }

    partial void OnShowInvoicesChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowPayments));
        UpdateTexts();
        ReloadIfVisible();
    }

    partial void OnSearchTextChanged(string value) => ReloadIfVisible();
    partial void OnFromDateChanged(DateTime? value) => ReloadIfVisible();
    partial void OnToDateChanged(DateTime? value) => ReloadIfVisible();

    partial void OnNewestFirstChanged(bool value)
    {
        SortText = value ? "جدیدترین" : "قدیمی‌ترین";
        ReloadIfVisible();
    }

    private void UpdateTexts()
    {
        var kind = CurrentKind;
        AddText = $"ثبت {kind.Title()} جدید";
        EmptyText = $"هنوز {kind.Title()}ی ثبت نشده است.";
    }

    protected override async Task LoadAsync()
    {
        var party = await _parties.GetAsync(PartyId);
        if (party == null)
        {
            await Dialogs.AlertAsync("خطا", "این شخص پیدا نشد.");
            await Nav.BackAsync();
            return;
        }
        var role = await _parties.GetRoleAsync(PartyId, Side);
        IsInactive = role is { IsActive: false };
        Name = party.Name;
        Title = party.Name;

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(party.Mobile)) parts.Add("موبایل: " + TextTools.ToPersianDigits(party.Mobile));
        if (!string.IsNullOrWhiteSpace(party.Phone)) parts.Add("تلفن: " + TextTools.ToPersianDigits(party.Phone));
        if (!string.IsNullOrWhiteSpace(party.NationalId)) parts.Add("کد/شناسه ملی: " + TextTools.ToPersianDigits(party.NationalId));
        if (!string.IsNullOrWhiteSpace(party.Address)) parts.Add("آدرس: " + party.Address);
        if (!string.IsNullOrWhiteSpace(party.Notes)) parts.Add("توضیحات: " + party.Notes);
        InfoText = string.Join("\n", parts);
        HasInfo = parts.Count > 0;

        var totals = await _ledger.GetPartyTotalsAsync(PartyId, Side);
        var balance = BalanceCalculator.Compute(Side, totals.InvoiceTotal, totals.PaymentTotal);
        InvoicesTotalText = TextTools.FormatToman(totals.InvoiceTotal);
        PaymentsTotalText = TextTools.FormatToman(totals.PaymentTotal);
        BalanceText = TextTools.FormatToman(balance.Amount);
        BalanceSentence = balance.Sentence;
        BalanceColor = Palette.Text(balance.Status);
        BalanceBack = Palette.Back(balance.Status);

        var list = await _docs.ListAsync(CurrentKind, PartyId, new DocumentFilter
        {
            Search = SearchText, From = FromDate, To = ToDate, NewestFirst = NewestFirst
        });
        Items.Clear();
        foreach (var d in list) Items.Add(new DocRow(d, _dates));
        IsEmpty = Items.Count == 0;
        ListSummary = Items.Count == 0 ? "" :
            $"{TextTools.FormatInt(Items.Count)} مورد • جمع: {TextTools.FormatToman(list.Sum(d => d.Amount))}";
    }

    [RelayCommand] private void SelectInvoices() => ShowInvoices = true;
    [RelayCommand] private void SelectPayments() => ShowInvoices = false;
    [RelayCommand] private void ToggleFilter() => FilterVisible = !FilterVisible;
    [RelayCommand] private void ToggleSort() => NewestFirst = !NewestFirst;

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = "";
        FromDate = null;
        ToDate = null;
    }

    [RelayCommand]
    private Task AddDocument() => Nav.GoAsync(Nav.DocEdit, ("kind", CurrentKind), ("partyId", PartyId));

    [RelayCommand]
    private Task OpenDocument(DocRow? row) =>
        row == null ? Task.CompletedTask : Nav.GoAsync(Nav.DocDetail, ("kind", row.Kind), ("docId", row.Id));

    [RelayCommand]
    private Task EditParty() => Nav.GoAsync(Nav.PartyEdit, ("side", Side), ("partyId", PartyId));

    [RelayCommand]
    private Task OpenStatement() => Nav.GoAsync(Nav.Reports,
        ("reportType", ReportType.AccountStatement), ("side", Side), ("partyId", PartyId));

    [RelayCommand]
    private async Task DeleteParty()
    {
        var totals = await _ledger.GetPartyTotalsAsync(PartyId, Side);
        var hasRecords = totals.InvoiceCount + totals.PaymentCount > 0;
        var msg = hasRecords
            ? $"«{Name}» سابقه مالی دارد و حذف نمی‌شود؛ فقط غیرفعال می‌شود و سوابق او حفظ می‌ماند. ادامه می‌دهید؟"
            : $"«{Name}» حذف شود؟";
        if (!await Dialogs.ConfirmAsync("هشدار حذف", msg, hasRecords ? "غیرفعال کن" : "حذف کن")) return;
        await RunAsync(async () =>
        {
            var result = await _parties.RemoveAsync(PartyId, Side);
            Toast.Show(result == RemoveResult.Deleted ? "حذف با موفقیت انجام شد." : "شخص غیرفعال شد.");
            if (result == RemoveResult.Deleted) await Nav.BackAsync();
            else await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task PurgeParty()
    {
        await RunAsync(async () =>
        {
            if (await PartyPurgeFlow.RunAsync(_docs, _backup, PartyId)) await Nav.BackAsync();
        });
    }

    [RelayCommand]
    private async Task Reactivate()
    {
        await RunAsync(async () =>
        {
            await _parties.ReactivateAsync(PartyId, Side);
            Toast.Show("شخص دوباره فعال شد.");
            await LoadAsync();
        });
    }
}
