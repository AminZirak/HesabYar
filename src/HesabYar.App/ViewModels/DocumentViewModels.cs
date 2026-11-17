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

    private DocKind _kind = DocKind.PurchaseInvoice;
    private string _partyId = "";
    private string? _docId;
    private bool _loaded;
    private readonly List<string> _removedIds = new();

    public DocumentEditViewModel(Database db, DocumentService docs, PartyService parties, JalaliDateService dates, FileService files) : base(db)
    {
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

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _kind = query.E("kind", DocKind.PurchaseInvoice);
        _partyId = query.S("partyId");
        var id = query.S("docId");
        _docId = string.IsNullOrEmpty(id) ? null : id;
        Title = _docId == null ? $"ثبت {_kind.Title()} جدید" : $"ویرایش {_kind.Title()}";
        CanTakePhoto = _files.CanTakePhoto;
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

        await RunAsync(async () =>
        {
            await _docs.SaveAsync(new DocumentInput
            {
                Id = _docId, Kind = _kind, PartyId = _partyId, Date = Date.Value, Amount = amount,
                Description = Description,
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
    private Task Edit() => Nav.GoAsync(Nav.DocEdit, ("kind", _kind), ("docId", _docId));

    [RelayCommand]
    private Task OpenImage(ThumbItem? item) =>
        item is { Exists: true } ? Nav.GoAsync(Nav.Image, ("path", item.DisplayPath)) : Task.CompletedTask;

    [RelayCommand]
    private async Task Delete()
    {
        var msg = $"{_kind.Title()} به مبلغ {AmountText} حذف شود؟" +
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
