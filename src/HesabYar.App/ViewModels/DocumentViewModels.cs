using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesabYar.App.Services;
using HesabYar.Core.Data;
using HesabYar.Core.Models;
using HesabYar.Core.Services;

namespace HesabYar.App.ViewModels;

public sealed class ThumbItem
{
    public string? AttachmentId { get; init; }      // null = not saved yet
    public string? SourcePath { get; init; }        // set for newly picked files
    public string DisplayPath { get; init; } = "";
    public bool Exists { get; init; } = true;
    public bool IsMissing => !Exists;
    public ImageSource? Source => Exists ? ImageSource.FromFile(DisplayPath) : null;
}

public sealed partial class DocumentEditViewModel : BaseViewModel, IQueryAttributable
{
    private readonly DocumentService _docs;
    private readonly PartyService _parties;
    private readonly JalaliDateService _dates;
    private readonly FileService _files;
    private readonly LedgerService _ledger;

    private DocKind _kind = DocKind.PurchaseInvoice;
    private string _partyId = "";
    private string? _docId;
    private bool _loaded;
    private readonly List<string> _removedIds = new();

    public DocumentEditViewModel(Database db, DocumentService docs, PartyService parties, JalaliDateService dates, FileService files, LedgerService ledger) : base(db)
    {
        _ledger = ledger;
        _docs = docs;
        _parties = parties;
        _dates = dates;
        _files = files;
    }

    public ObservableCollection<ThumbItem> Images { get; } = new();

    [ObservableProperty] private string _partyName = "";
    [ObservableProperty] private string _amountText = "";
    [ObservableProperty] private string _amountHint = "";
    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _errorText = "";
    [ObservableProperty] private bool _canTakePhoto;

    // ---- receipt paid into a wholesaler's account (creates the mirror payment automatically) ----
    [ObservableProperty] private bool _canLink;
    [ObservableProperty] private bool _isLinked;
    [ObservableProperty] private string _wholesalerSearch = "";
    [ObservableProperty] private PartyOption? _selectedWholesaler;
    [ObservableProperty] private bool _showWholesalerList;
    [ObservableProperty] private bool _hasSelectedWholesaler;
    [ObservableProperty] private string _wholesalerEmptyText = "";
    [ObservableProperty] private string _linkCaption = "";
    [ObservableProperty] private bool _showLinkAmount;
    [ObservableProperty] private string _linkAmountText = "";
    public ObservableCollection<PartyOption> Wholesalers { get; } = new();
    private long _existingMirrorAmount;
    private string? _existingMirrorPartyId;

    partial void OnIsLinkedChanged(bool value)
    {
        if (value)
        {
            ShowWholesalerList = SelectedWholesaler == null;
            _ = LoadWholesalersAsync();
        }
        else
        {
            ShowWholesalerList = false;
        }
    }

    partial void OnWholesalerSearchChanged(string value) => _ = LoadWholesalersAsync();

    partial void OnSelectedWholesalerChanged(PartyOption? value)
    {
        HasSelectedWholesaler = value != null;
        ShowWholesalerList = IsLinked && value == null;
    }

    private async Task LoadWholesalersAsync()
    {
        try
        {
            var list = await _parties.GetListAsync(PartySide.Purchase, WholesalerSearch, includeInactive: false);
            Wholesalers.Clear();
            foreach (var p in list.OrderBy(p => p.Name, StringComparer.CurrentCulture))
                Wholesalers.Add(new PartyOption(p.Id, p.Name));
            WholesalerEmptyText = Wholesalers.Count == 0
                ? (string.IsNullOrWhiteSpace(WholesalerSearch)
                    ? $"هنوز {AppTerms.Wholesaler}ی ثبت نشده است."
                    : $"{AppTerms.Wholesaler}ی با این نام پیدا نشد.")
                : "";
        }
        catch
        {
            // the list is a convenience; saving validates again
        }
    }

    [RelayCommand]
    private void PickWholesaler(PartyOption? option)
    {
        if (option == null) return;
        SelectedWholesaler = option;
        WholesalerSearch = "";
    }

    [RelayCommand]
    private void ChangeWholesaler()
    {
        SelectedWholesaler = null;
        ShowWholesalerList = true;
        _ = LoadWholesalersAsync();
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _kind = query.E("kind", DocKind.PurchaseInvoice);
        _partyId = query.S("partyId");
        var id = query.S("docId");
        _docId = string.IsNullOrEmpty(id) ? null : id;
        Title = _docId == null ? $"ثبت {_kind.Title()} جدید" : $"ویرایش {_kind.Title()}";
        CanTakePhoto = _files.CanTakePhoto;
        // receipts: any time; sales invoices: only when a new invoice is created
        CanLink = _kind == DocKind.Receipt || (_kind == DocKind.SalesInvoice && _docId == null);
        ShowLinkAmount = _kind == DocKind.SalesInvoice;
        LinkAmountText = "";
        LinkCaption = _kind == DocKind.SalesInvoice
            ? $"{AppTerms.Customer} پول این فاکتور را به حساب {AppTerms.Wholesaler} واریز کرد (دریافتی و پرداخت خودکار ثبت می‌شود)"
            : $"پول به حساب {AppTerms.Wholesaler} واریز شد (به‌طور خودکار در حساب او هم ثبت می‌شود)";
        IsLinked = false;
        SelectedWholesaler = null;
        WholesalerSearch = "";
        _existingMirrorAmount = 0;
        _existingMirrorPartyId = null;
        _loaded = false;
        ReloadIfVisible();
    }

    partial void OnAmountTextChanged(string value)
    {
        AmountHint = TextTools.TryParseAmount(value, out var a) && a > 0 ? TextTools.FormatToman(a) : "";
    }

    protected override async Task LoadAsync()
    {
        if (_loaded) return;
        _loaded = true;
        _removedIds.Clear();
        Images.Clear();

        if (_docId == null)
        {
            Date = _dates.Today;
            AmountText = "";
            Description = "";
            var p = await _parties.GetAsync(_partyId);
            PartyName = p?.Name ?? "";
            return;
        }

        var d = await _docs.GetAsync(_kind, _docId);
        if (d == null)
        {
            await Dialogs.AlertAsync("خطا", "سند پیدا نشد.");
            await Nav.BackAsync();
            return;
        }
        _partyId = d.PartyId;
        PartyName = d.PartyName;
        Date = d.Date;
        AmountText = TextTools.ToPersianDigits(d.Amount.ToString());
        Description = d.Description ?? "";
        foreach (var a in d.Attachments)
            Images.Add(new ThumbItem { AttachmentId = a.Id, DisplayPath = a.FullPath, Exists = a.Exists });
        if (_kind == DocKind.Receipt && d.IsLinked && d.CounterpartyId != null)
        {
            _existingMirrorAmount = d.PartnerAmount;
            _existingMirrorPartyId = d.CounterpartyId;
            SelectedWholesaler = new PartyOption(d.CounterpartyId, d.CounterpartyName ?? "");
            IsLinked = true;
        }
    }

    [RelayCommand]
    private async Task AddImages()
    {
        await RunAsync(async () =>
        {
            var picked = await _files.PickImagesAsync();
            foreach (var p in picked)
                Images.Add(new ThumbItem { SourcePath = p.SourcePath, DisplayPath = p.SourcePath });
            _pickedNames.AddRange(picked);
        });
    }

    private readonly List<NewAttachment> _pickedNames = new();

    [RelayCommand]
    private async Task TakePhoto()
    {
        await RunAsync(async () =>
        {
            var p = await _files.TakePhotoAsync();
            if (p == null) return;
            Images.Add(new ThumbItem { SourcePath = p.SourcePath, DisplayPath = p.SourcePath });
            _pickedNames.Add(p);
        });
    }

    [RelayCommand]
    private void RemoveImage(ThumbItem? item)
    {
        if (item == null) return;
        Images.Remove(item);
        if (item.AttachmentId != null) _removedIds.Add(item.AttachmentId);
        else _pickedNames.RemoveAll(n => n.SourcePath == item.SourcePath);
    }

    [RelayCommand]
    private Task OpenImage(ThumbItem? item) =>
        item is { Exists: true } ? Nav.GoAsync(Nav.Image, ("path", item.DisplayPath)) : Task.CompletedTask;

    [RelayCommand]
    private async Task Save()
    {
        ErrorText = "";
        if (!TextTools.TryParseAmount(AmountText, out var amount) || amount <= 0)
        {
            ErrorText = "مبلغ باید یک عدد معتبر و بیشتر از صفر باشد.";
            return;
        }
        if (Date == null)
        {
            ErrorText = "تاریخ معتبر نیست.";
            return;
        }
        var err = DocumentService.ValidateAmountAndDate(amount, Date.Value, _dates);
        if (err != null) { ErrorText = err; return; }

        string? linkedId = null;
        long? linkedAmount = null;
        if (CanLink && IsLinked)
        {
            if (SelectedWholesaler == null)
            {
                ErrorText = $"{AppTerms.Wholesaler} را از لیست انتخاب کنید یا تیک واریز را بردارید.";
                return;
            }
            linkedId = SelectedWholesaler.Id;
            var payAmount = amount;
            if (_kind == DocKind.SalesInvoice && !string.IsNullOrWhiteSpace(LinkAmountText))
            {
                if (!TextTools.TryParseAmount(LinkAmountText, out payAmount) || payAmount <= 0)
                {
                    ErrorText = "مبلغ واریز باید یک عدد معتبر و بیشتر از صفر باشد.";
                    return;
                }
                if (payAmount > amount)
                {
                    ErrorText = "مبلغ واریز نمی‌تواند از مبلغ فاکتور بیشتر باشد.";
                    return;
                }
                linkedAmount = payAmount;
            }

            // warn (never block) when the amount is more than we currently owe that wholesaler
            var bal = await _ledger.GetPartyBalanceAsync(linkedId, PartySide.Purchase);
            var owe = bal.Status == BalanceStatus.WeOwe ? bal.Amount : 0;
            if (_existingMirrorPartyId == linkedId) owe += _existingMirrorAmount; // this receipt's own earlier payment
            if (payAmount > owe)
            {
                var msg = $"بدهی فعلی شما به «{SelectedWholesaler.Name}» {TextTools.FormatToman(owe)} است و مبلغ واریز " +
                          $"{TextTools.FormatToman(payAmount)} است.\nبا ثبت، حساب او به نفع شما بستانکار می‌شود. ادامه می‌دهید؟";
                if (!await Dialogs.ConfirmAsync("مبلغ بیشتر از بدهی", msg, "ادامه و ثبت")) return;
            }
        }

        await RunAsync(async () =>
        {
            await _docs.SaveAsync(new DocumentInput
            {
                Id = _docId, Kind = _kind, PartyId = _partyId, Date = Date.Value, Amount = amount,
                Description = Description, LinkedPartyId = linkedId, LinkedAmount = linkedAmount,
                NewFiles = Images.Where(i => i.SourcePath != null)
                    .Select(i => _pickedNames.First(n => n.SourcePath == i.SourcePath)).ToList(),
                RemovedAttachmentIds = _removedIds.ToList()
            });
            foreach (var n in _pickedNames) FileService.TryDelete(n.SourcePath);
            Toast.Show(_docId == null ? "ثبت با موفقیت انجام شد." : "ویرایش با موفقیت انجام شد.");
            await Nav.BackAsync();
        });
    }

    [RelayCommand]
    private Task Cancel() => Nav.BackAsync();
}

public sealed partial class DocumentDetailViewModel : BaseViewModel, IQueryAttributable
{
    private readonly DocumentService _docs;
    private readonly JalaliDateService _dates;
    private DocKind _kind;
    private string _docId = "";

    public DocumentDetailViewModel(Database db, DocumentService docs, JalaliDateService dates) : base(db)
    {
        _docs = docs;
        _dates = dates;
    }

    public ObservableCollection<ThumbItem> Images { get; } = new();

    [ObservableProperty] private string _partyName = "";
    [ObservableProperty] private string _kindTitle = "";
    [ObservableProperty] private string _dateText = "";
    [ObservableProperty] private string _amountText = "";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private bool _hasDescription;
    [ObservableProperty] private bool _hasImages;
    [ObservableProperty] private string _createdText = "";
    [ObservableProperty] private string _linkText = "";
    [ObservableProperty] private bool _hasLink;
    private bool _isMirror;
    private string? _partnerDocId;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _kind = query.E("kind", DocKind.PurchaseInvoice);
        _docId = query.S("docId");
        KindTitle = _kind.Title();
        Title = $"جزئیات {_kind.Title()}";
        ReloadIfVisible();
    }

    protected override async Task LoadAsync()
    {
        var d = await _docs.GetAsync(_kind, _docId);
        if (d == null)
        {
            await Nav.BackAsync();
            return;
        }
        PartyName = d.PartyName;
        _isMirror = d.IsMirror;
        _partnerDocId = d.PartnerDocId;
        HasLink = d.IsLinked && d.CounterpartyName != null;
        LinkText = !HasLink ? "" : d.IsMirror
            ? $"🔁 این پرداخت از واریز {AppTerms.Customer} «{d.CounterpartyName}» به حساب شما ثبت شده است (تصویر رسید همان دریافتی نمایش داده می‌شود)."
            : $"🔁 این مبلغ به حساب «{d.CounterpartyName}» واریز شده و در حساب او هم به‌عنوان پرداخت ثبت است.";
        DateText = _dates.FormatLong(d.Date);
        AmountText = TextTools.FormatToman(d.Amount);
        Description = d.Description ?? "";
        HasDescription = !string.IsNullOrWhiteSpace(d.Description);
        CreatedText = $"ثبت: {_dates.FormatTimestamp(d.CreatedAt)}" +
                      (d.UpdatedAt - d.CreatedAt > TimeSpan.FromSeconds(1) ? $" • آخرین ویرایش: {_dates.FormatTimestamp(d.UpdatedAt)}" : "");
        Images.Clear();
        foreach (var a in d.Attachments)
            Images.Add(new ThumbItem { AttachmentId = a.Id, DisplayPath = a.FullPath, Exists = a.Exists });
        HasImages = Images.Count > 0;
    }

    [RelayCommand]
    private async Task Edit()
    {
        if (_isMirror && _partnerDocId != null)
        {
            // the receipt in the customer's account is the master record
            Toast.Show("ویرایش از طریق دریافتی مشتری انجام می‌شود.");
            await Nav.GoAsync(Nav.DocEdit, ("kind", DocKind.Receipt), ("docId", _partnerDocId));
            return;
        }
        await Nav.GoAsync(Nav.DocEdit, ("kind", _kind), ("docId", _docId));
    }

    [RelayCommand]
    private Task OpenImage(ThumbItem? item) =>
        item is { Exists: true } ? Nav.GoAsync(Nav.Image, ("path", item.DisplayPath)) : Task.CompletedTask;

    [RelayCommand]
    private async Task Delete()
    {
        var msg = $"{_kind.Title()} به مبلغ {AmountText} حذف شود؟" +
                  (HasLink ? "\nسند مرتبط در حساب طرف مقابل هم حذف می‌شود." : "") +
                  (HasImages ? "\nتصاویر پیوست‌شده‌ی آن نیز حذف می‌شوند." : "");
        if (!await Dialogs.ConfirmAsync("هشدار حذف", msg, "حذف کن")) return;
        await RunAsync(async () =>
        {
            await _docs.DeleteAsync(_kind, _docId);
            Toast.Show("حذف با موفقیت انجام شد.");
            await Nav.BackAsync();
        });
    }
}

public sealed partial class ImageViewerViewModel : BaseViewModel, IQueryAttributable
{
    public ImageViewerViewModel(Database db) : base(db) { Title = "تصویر"; }

    [ObservableProperty] private ImageSource? _source;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        var path = query.S("path");
        Source = File.Exists(path) ? ImageSource.FromFile(path) : null;
    }

    protected override Task LoadAsync() => Task.CompletedTask;
}
