using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesabYar.App.Services;
using HesabYar.Core.Data;
using HesabYar.Core.Models;
using HesabYar.Core.Services;

namespace HesabYar.App.ViewModels;

public sealed class ExpenseRow
{
    public ExpenseRow(Expense e, JalaliDateService dates)
    {
        Id = e.Id;
        Title = e.Title;
        DateText = dates.Format(e.Date);
        AmountText = TextTools.FormatToman(e.Amount);
        Notes = e.Notes ?? "";
        HasNotes = !string.IsNullOrWhiteSpace(e.Notes);
    }

    public string Id { get; }
    public string Title { get; }
    public string DateText { get; }
    public string AmountText { get; }
    public string Notes { get; }
    public bool HasNotes { get; }
}

public sealed partial class ExpenseListViewModel : BaseViewModel
{
    private readonly ExpenseService _expenses;
    private readonly JalaliDateService _dates;

    public ExpenseListViewModel(Database db, ExpenseService expenses, JalaliDateService dates) : base(db)
    {
        _expenses = expenses;
        _dates = dates;
        Title = AppTerms.ExpensesName;
    }

    public ObservableCollection<ExpenseRow> Items { get; } = new();

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private bool _newestFirst = true;
    [ObservableProperty] private string _sortText = "جدیدترین ابتدا";
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private string _countText = "";
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _emptyText = "";

    partial void OnSearchTextChanged(string value) => ReloadIfVisible();
    partial void OnFromDateChanged(DateTime? value) => ReloadIfVisible();
    partial void OnToDateChanged(DateTime? value) => ReloadIfVisible();
    partial void OnNewestFirstChanged(bool value)
    {
        SortText = value ? "جدیدترین ابتدا" : "قدیمی‌ترین ابتدا";
        ReloadIfVisible();
    }

    protected override async Task LoadAsync()
    {
        Title = AppTerms.ExpensesName;
        if (FromDate.HasValue && ToDate.HasValue && FromDate.Value.Date > ToDate.Value.Date)
        {
            Items.Clear();
            IsEmpty = true;
            EmptyText = "تاریخ شروع نباید بعد از تاریخ پایان باشد.";
            TotalText = TextTools.FormatToman(0);
            CountText = TextTools.FormatInt(0);
            return;
        }

        var result = await _expenses.ListAsync(new ExpenseQuery
        {
            Search = SearchText, From = FromDate, To = ToDate, NewestFirst = NewestFirst
        });
        Items.Clear();
        foreach (var e in result.Items) Items.Add(new ExpenseRow(e, _dates));
        TotalText = TextTools.FormatToman(result.Total);
        CountText = TextTools.FormatInt(result.Items.Count);
        IsEmpty = Items.Count == 0;
        var filtered = !string.IsNullOrWhiteSpace(SearchText) || FromDate.HasValue || ToDate.HasValue;
        EmptyText = filtered ? "موردی با این فیلتر پیدا نشد." : "هنوز هزینه‌ای ثبت نشده است.";
    }

    [RelayCommand]
    private Task Add() => Nav.GoAsync(Nav.ExpenseEdit);

    [RelayCommand]
    private Task Open(ExpenseRow? row) =>
        row == null ? Task.CompletedTask : Nav.GoAsync(Nav.ExpenseEdit, ("expenseId", row.Id));

    [RelayCommand]
    private void ToggleSort() => NewestFirst = !NewestFirst;

    [RelayCommand]
    private void ClearFilter()
    {
        SearchText = "";
        FromDate = null;
        ToDate = null;
    }

    [RelayCommand]
    private async Task Menu(ExpenseRow? row)
    {
        if (row == null) return;
        var choice = await Dialogs.ActionSheetAsync(row.Title, "بستن", "حذف", new[] { "ویرایش" });
        if (choice == "ویرایش") await Nav.GoAsync(Nav.ExpenseEdit, ("expenseId", row.Id));
        else if (choice == "حذف") await DeleteAsync(row);
    }

    private async Task DeleteAsync(ExpenseRow row)
    {
        if (!await Dialogs.ConfirmAsync("هشدار حذف", $"هزینه «{row.Title}» به مبلغ {row.AmountText} حذف شود؟", "حذف کن")) return;
        await RunAsync(async () =>
        {
            await _expenses.DeleteAsync(row.Id);
            Toast.Show("حذف با موفقیت انجام شد.");
            await LoadAsync();
        });
    }
}

public sealed partial class ExpenseEditViewModel : BaseViewModel, IQueryAttributable
{
    private readonly ExpenseService _expenses;
    private readonly JalaliDateService _dates;
    private string? _id;
    private bool _loaded;

    public ExpenseEditViewModel(Database db, ExpenseService expenses, JalaliDateService dates) : base(db)
    {
        _expenses = expenses;
        _dates = dates;
    }

    [ObservableProperty] private string _subject = "";
    [ObservableProperty] private string _amountText = "";
    [ObservableProperty] private string _amountHint = "";
    [ObservableProperty] private DateTime? _date;
    [ObservableProperty] private string _notes = "";
    [ObservableProperty] private string _errorText = "";
    [ObservableProperty] private bool _canDelete;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        var id = query.S("expenseId");
        _id = string.IsNullOrEmpty(id) ? null : id;
        Title = _id == null ? "ثبت هزینه جدید" : "ویرایش هزینه";
        CanDelete = _id != null;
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
        ErrorText = "";
        if (_id == null)
        {
            Subject = "";
            AmountText = "";
            Notes = "";
            Date = _dates.Today;
            return;
        }
        var e = await _expenses.GetAsync(_id);
        if (e == null)
        {
            await Dialogs.AlertAsync("خطا", "هزینه پیدا نشد.");
            await Nav.BackAsync();
            return;
        }
        Subject = e.Title;
        AmountText = TextTools.ToPersianDigits(e.Amount.ToString());
        Date = e.Date;
        Notes = e.Notes ?? "";
    }

    [RelayCommand]
    private async Task Save()
    {
        ErrorText = "";
        if (!TextTools.TryParseAmount(AmountText, out var amount) || amount <= 0)
        {
            ErrorText = "مبلغ باید یک عدد معتبر و بیشتر از صفر باشد.";
            return;
        }
        if (Date == null) { ErrorText = "تاریخ معتبر نیست."; return; }
        var err = ExpenseService.Validate(Subject, amount, Date.Value, _dates, Notes);
        if (err != null) { ErrorText = err; return; }

        await RunAsync(async () =>
        {
            await _expenses.SaveAsync(new ExpenseInput
            {
                Id = _id, Title = Subject, Amount = amount, Date = Date.Value, Notes = Notes
            });
            Toast.Show(_id == null ? "ثبت با موفقیت انجام شد." : "ویرایش با موفقیت انجام شد.");
            await Nav.BackAsync();
        });
    }

    [RelayCommand]
    private async Task Delete()
    {
        if (_id == null) return;
        if (!await Dialogs.ConfirmAsync("هشدار حذف", $"هزینه «{Subject}» حذف شود؟", "حذف کن")) return;
        await RunAsync(async () =>
        {
            await _expenses.DeleteAsync(_id);
            Toast.Show("حذف با موفقیت انجام شد.");
            await Nav.BackAsync();
        });
    }

    [RelayCommand]
    private Task Cancel() => Nav.BackAsync();
}
