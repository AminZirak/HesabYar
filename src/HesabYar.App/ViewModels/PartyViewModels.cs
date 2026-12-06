using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesabYar.App.Services;
using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;

namespace HesabYar.App.ViewModels;

public sealed class PartyRow
{
    public PartyRow(PartyListItem item, PartySide side)
    {
        Item = item;
        Id = item.Id;
        Name = item.Name;
        Mobile = string.IsNullOrWhiteSpace(item.Mobile) ? "" : TextTools.ToPersianDigits(item.Mobile);
        IsActive = item.IsActive;
        BalanceText = TextTools.FormatToman(item.Balance.Amount);
        StatusText = item.Balance.StatusText;
        StatusColor = Palette.Text(item.Balance.Status);
        StatusBack = Palette.Back(item.Balance.Status);

        // sales side: a customer who owes us more than the limit (default 200,000,000 Toman) gets a red row
        IsHighDebt = side == PartySide.Sales && item.Balance.Status == BalanceStatus.OwedToUs &&
                     item.Balance.Amount > AppTerms.HighDebtThreshold;
        RowBack = IsHighDebt ? Palette.DebtLight : Palette.RowNormal;
        RowStroke = IsHighDebt ? Palette.Debt : Palette.RowNormalStroke;
        if (IsHighDebt)
        {
            StatusColor = Palette.Debt;
            StatusBack = Colors.White;
        }
    }

    public bool IsHighDebt { get; }
    public double RowStrokeWidth => IsHighDebt ? 2 : 1;
    public Color RowBack { get; }
    public Color RowStroke { get; }

    public PartyListItem Item { get; }
    public string Id { get; }
    public string Name { get; }
    public string Mobile { get; }
    public bool IsActive { get; }
    public bool IsInactive => !IsActive;
    public string BalanceText { get; }
    public string StatusText { get; }
    public Color StatusColor { get; private set; }
    public Color StatusBack { get; private set; }
}

public sealed partial class PartyListViewModel : BaseViewModel, IQueryAttributable
{
    private readonly PartyService _parties;
    private readonly DocumentService _docs;
    private readonly BackupService _backup;

    public PartyListViewModel(Database db, PartyService parties, DocumentService docs, BackupService backup) : base(db)
    {
        _parties = parties;
        _docs = docs;
        _backup = backup;
    }

    public PartySide Side { get; private set; } = PartySide.Purchase;
    public ObservableCollection<PartyRow> Items { get; } = new();

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private bool _showInactive;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _addText = "افزودن";
    [ObservableProperty] private string _emptyText = "";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        Side = query.E("side", PartySide.Purchase);
        Title = Side.PartyTitlePlural();
        AddText = $"افزودن {Side.PartyTitle()} جدید";
        EmptyText = $"هنوز {Side.PartyTitle()}ی ثبت نشده است.";
        ReloadIfVisible();
    }

    partial void OnSearchTextChanged(string value) => ReloadIfVisible();
    partial void OnShowInactiveChanged(bool value) => ReloadIfVisible();

    protected override async Task LoadAsync()
    {
        var list = await _parties.GetListAsync(Side, SearchText, ShowInactive);
        Items.Clear();
        foreach (var i in list) Items.Add(new PartyRow(i, Side));
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private Task Add() => Nav.GoAsync(Nav.PartyEdit, ("side", Side));

    [RelayCommand]
    private Task Open(PartyRow? row) =>
        row == null ? Task.CompletedTask : Nav.GoAsync(Nav.PartyDetail, ("side", Side), ("partyId", row.Id));

    [RelayCommand]
    private async Task Menu(PartyRow? row)
    {
        if (row == null) return;
        var choice = await Dialogs.ActionSheetAsync(row.Name, "بستن", row.IsActive ? "حذف" : null,
            row.IsActive ? new[] { "ویرایش", "حذف کلی" } : new[] { "ویرایش", "فعال‌سازی مجدد", "حذف کلی" });
        switch (choice)
        {
            case "ویرایش":
                await Nav.GoAsync(Nav.PartyEdit, ("side", Side), ("partyId", row.Id));
                break;
            case "حذف":
                await DeleteAsync(row);
                break;
            case "حذف کلی":
                await RunAsync(async () =>
                {
                    if (await PartyPurgeFlow.RunAsync(_docs, _backup, row.Id)) await LoadAsync();
                });
                break;
            case "فعال‌سازی مجدد":
                await RunAsync(async () =>
                {
                    await _parties.ReactivateAsync(row.Id, Side);
                    Toast.Show("شخص دوباره فعال شد.");
                    await LoadAsync();
                });
                break;
        }
    }

    private async Task DeleteAsync(PartyRow row)
    {
        var hasRecords = row.Item.InvoiceTotal != 0 || row.Item.PaymentTotal != 0;
        var msg = hasRecords
            ? $"«{row.Name}» سابقه مالی دارد و حذف نمی‌شود؛ فقط غیرفعال می‌شود (سوابق او حفظ می‌شود و از فهرست پنهان می‌گردد). ادامه می‌دهید؟"
            : $"«{row.Name}» حذف شود؟";
        if (!await Dialogs.ConfirmAsync("هشدار حذف", msg, hasRecords ? "غیرفعال کن" : "حذف کن")) return;
        await RunAsync(async () =>
        {
            var result = await _parties.RemoveAsync(row.Id, Side);
            Toast.Show(result == RemoveResult.Deleted ? "حذف با موفقیت انجام شد." : "شخص غیرفعال شد.");
            await LoadAsync();
        });
    }
}

public sealed partial class PartyEditViewModel : BaseViewModel, IQueryAttributable
{
    private readonly PartyService _parties;
    private PartySide _side = PartySide.Purchase;
    private string? _partyId;
    private bool _loaded;

    public PartyEditViewModel(Database db, PartyService parties) : base(db)
    {
        _parties = parties;
    }

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _mobile = "";
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _address = "";
    [ObservableProperty] private string _nationalId = "";
    [ObservableProperty] private string _notes = "";
    [ObservableProperty] private string _errorText = "";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _side = query.E("side", PartySide.Purchase);
        var id = query.S("partyId");
        _partyId = string.IsNullOrEmpty(id) ? null : id;
        Title = _partyId == null ? $"{_side.PartyTitle()} جدید" : $"ویرایش {_side.PartyTitle()}";
        _loaded = false;
        ReloadIfVisible();
    }

    protected override async Task LoadAsync()
    {
        if (_loaded) return; // do not overwrite what the user is typing when the page re-appears
        _loaded = true;
        if (_partyId == null) return;
        var p = await _parties.GetAsync(_partyId);
        if (p == null) return;
        Name = p.Name;
        Mobile = TextTools.ToPersianDigits(p.Mobile);
        Phone = TextTools.ToPersianDigits(p.Phone);
        Address = p.Address ?? "";
        NationalId = TextTools.ToPersianDigits(p.NationalId);
        Notes = p.Notes ?? "";
    }

    [RelayCommand]
    private async Task Save()
    {
        var input = new PartyInput
        {
            Id = _partyId, Name = Name, Mobile = Mobile, Phone = Phone,
            Address = Address, NationalId = NationalId, Notes = Notes
        };
        var error = PartyValidator.Validate(input);
        ErrorText = error ?? "";
        if (error != null) return;

        await RunAsync(async () =>
        {
            if (_partyId == null)
            {
                var same = await _parties.FindSameNameWithoutRoleAsync(Name, _side);
                if (same != null)
                {
                    var other = _side == PartySide.Purchase ? "مشتری" : "عمده‌فروش";
                    var useExisting = await Dialogs.ConfirmAsync("شخص تکراری؟",
                        $"«{same.Name}» قبلاً به‌عنوان {other} ثبت شده است. به‌جای ایجاد شخص جدید، همان شخص به‌عنوان {_side.PartyTitle()} هم ثبت شود؟",
                        "بله، همان شخص", "نه، شخص جدید");
                    if (useExisting)
                    {
                        await _parties.AddRoleAsync(same.Id, _side);
                        Toast.Show("ثبت با موفقیت انجام شد.");
                        await Nav.BackAsync();
                        return;
                    }
                }
                await _parties.CreateAsync(input, _side);
                Toast.Show("ثبت با موفقیت انجام شد.");
            }
            else
            {
                await _parties.UpdateAsync(input);
                Toast.Show("ویرایش با موفقیت انجام شد.");
            }
            await Nav.BackAsync();
        });
    }

    [RelayCommand]
    private Task Cancel() => Nav.BackAsync();
}
