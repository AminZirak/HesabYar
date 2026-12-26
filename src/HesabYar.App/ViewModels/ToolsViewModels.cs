using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HesabYar.App.Services;
using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;

namespace HesabYar.App.ViewModels;

// =====================================================================
//  Reports
// =====================================================================

/// <summary>One selectable report "tile" on the reports page.</summary>
public sealed partial class ReportTypeOption : ObservableObject
{
    public ReportTypeOption(ReportType type, string icon, string title, string description)
    {
        Type = type;
        Icon = icon;
        Title = title;
        Description = description;
    }

    public ReportType Type { get; }
    public string Icon { get; }
    public string Title { get; }
    public string Description { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TileBack), nameof(TileStroke), nameof(TileStrokeWidth), nameof(TitleColor), nameof(CheckMark))]
    private bool _isSelected;

    public Color TileBack => IsSelected ? Color.FromArgb("#E3EDF7") : Colors.White;
    public Color TileStroke => IsSelected ? Color.FromArgb("#1F4E79") : Color.FromArgb("#DCE3EA");
    public double TileStrokeWidth => IsSelected ? 2 : 1;
    public Color TitleColor => IsSelected ? Color.FromArgb("#1F4E79") : Color.FromArgb("#1B2733");
    public string CheckMark => IsSelected ? "✓" : "";
}

public sealed record PartyOption(string Id, string Name);

public sealed record ReportLine(string Header, string Value, bool IsFirst);

public sealed class ReportRowVm
{
    public ReportRowVm(ReportTable table, ReportRow row)
    {
        Ref = row.Ref;
        Lines = new List<ReportLine>();
        for (var i = 0; i < table.Columns.Count && i < row.Cells.Length; i++)
        {
            if (string.IsNullOrEmpty(row.Cells[i]) && i > 0) continue; // hide empty cells
            Lines.Add(new ReportLine(table.Columns[i].Header, row.Cells[i], i == 0));
        }
    }

    public ReportRef? Ref { get; }
    public List<ReportLine> Lines { get; }
}

public sealed class SummaryLine
{
    public SummaryLine(string label, string value) { Label = label; Value = value; }
    public string Label { get; }
    public string Value { get; }
}

public sealed partial class ReportsViewModel : BaseViewModel, IQueryAttributable
{
    private readonly ReportService _reports;
    private readonly ExportService _export;
    private readonly PartyService _parties;
    private readonly FileService _files;
    private readonly JalaliDateService _dates;
    private PartySide? _dailySide;

    private ReportTable? _table;
    private bool _applying;
    private string? _pendingPartyId;
    private bool _autoGenerate;

    public ReportsViewModel(Database db, ReportService reports, ExportService export, PartyService parties, FileService files, JalaliDateService dates) : base(db)
    {
        _dates = dates;
        _reports = reports;
        _export = export;
        _parties = parties;
        _files = files;
        Title = "گزارش‌ها";
        TypeOptions = new List<ReportTypeOption>
        {
            new(ReportType.PurchasesInRange, "🛒", "گزارش خرید", "فاکتورهای خرید در یک بازه زمانی"),
            new(ReportType.SalesInRange, "🏷", "گزارش فروش", "فاکتورهای فروش در یک بازه زمانی"),
            new(ReportType.Profit, "💰", "گزارش سود", "فروش منهای خرید و هزینه‌ها؛ به تفکیک ماه شمسی"),
            new(ReportType.Daily, "📅", "گزارش روزانه", "گزارش خرید یا فروش یک روز مشخص؛ بدون نیاز به وارد کردن بازه"),
            new(ReportType.DebtToWholesalers, "📤", "بدهی به عمده‌فروشان", "هر عمده‌فروش چقدر از ما طلب دارد"),
            new(ReportType.ReceivablesFromCustomers, "📥", "طلب از مشتریان", "هر مشتری چقدر به ما بدهکار است"),
            new(ReportType.AccountStatement, "📒", "گردش حساب یک شخص", "فاکتورها و پرداخت‌های یک عمده‌فروش یا مشتری"),
            new(ReportType.LinkedPayments, "🔁", "واریز مشتریان به حساب عمده‌فروشان", "پرداخت‌هایی که مشتری مستقیم به عمده‌فروش واریز کرده؛ به تفکیک عمده‌فروش"),
            new(ReportType.CustomerList, "👥", "فهرست مشتریان", "نام، موبایل، تلفن و آدرس مشتریان (مناسب برای Excel)")
        };
        SideOptions = new List<string> { "عمده‌فروشان (خرید)", "مشتریان (فروش)" };
    }

    public List<ReportTypeOption> TypeOptions { get; }
    public List<string> SideOptions { get; }
    public ObservableCollection<PartyOption> PartyOptions { get; } = new();
    public ObservableCollection<ReportRowVm> Rows { get; } = new();
    public ObservableCollection<SummaryLine> Summary { get; } = new();
    public ObservableCollection<string> SortColumns { get; } = new();

    [ObservableProperty] private int _typeIndex;
    [ObservableProperty] private string _selectedTypeTitle = "";

    [RelayCommand]
    private void SelectType(ReportTypeOption? option)
    {
        if (option == null) return;
        var i = TypeOptions.IndexOf(option);
        if (i >= 0) TypeIndex = i;
    }
    [ObservableProperty] private int _sideIndex;
    [ObservableProperty] private PartyOption? _selectedParty;
    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;

    [ObservableProperty] private bool _usesDates = true;

    // ---- daily report: pick a day, then tap "sales" or "purchase" ----
    [ObservableProperty] private bool _isDaily;
    [ObservableProperty] private bool _showGenerate = true;
    [ObservableProperty] private DateTime? _dayDate;
    [ObservableProperty] private bool _dailyIsSales;
    [ObservableProperty] private bool _dailyIsPurchase;

    partial void OnDayDateChanged(DateTime? value)
    {
        // the day changed after a report was made: make it again for the same side
        if (_applying || !IsDaily || _dailySide == null || value == null) return;
        _ = RunAsync(GenerateCoreAsync);
    }

    [RelayCommand]
    private Task DailySales() => RunDailyAsync(PartySide.Sales);

    [RelayCommand]
    private Task DailyPurchase() => RunDailyAsync(PartySide.Purchase);

    private Task RunDailyAsync(PartySide side)
    {
        _dailySide = side;
        DailyIsSales = side == PartySide.Sales;
        DailyIsPurchase = side == PartySide.Purchase;
        return RunAsync(GenerateCoreAsync);
    }
    [ObservableProperty] private bool _isStatement;

    [ObservableProperty] private bool _hasResult;
    [ObservableProperty] private bool _noRows;
    [ObservableProperty] private string _resultTitle = "";
    [ObservableProperty] private string _resultSubtitle = "";

    [ObservableProperty] private int _sortIndex = -1;
    [ObservableProperty] private bool _sortAscending;
    [ObservableProperty] private string _sortDirectionText = "نزولی";

    public PartySide CurrentSide => SideIndex == 0 ? PartySide.Purchase : PartySide.Sales;
    private ReportType CurrentType => TypeOptions[Math.Max(0, TypeIndex)].Type;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.ContainsKey("reportType")) return;
        var type = query.E("reportType", ReportType.AccountStatement);
        var side = query.E("side", PartySide.Purchase);
        _pendingPartyId = query.S("partyId");
        _autoGenerate = true;
        _applying = true;
        TypeIndex = TypeOptions.FindIndex(t => t.Type == type);
        SideIndex = side == PartySide.Purchase ? 0 : 1;
        _applying = false;
        UpdateModeFlags();
        ReloadIfVisible();
    }

    partial void OnTypeIndexChanged(int value)
    {
        if (_applying) return;
        UpdateModeFlags();
        ClearResult();
        if (IsStatement) _ = RefreshAsync();
    }

    partial void OnSideIndexChanged(int value)
    {
        if (_applying) return;
        ClearResult();
        _ = RefreshAsync();
    }

    partial void OnSortIndexChanged(int value) => ApplySort();
    partial void OnSortAscendingChanged(bool value)
    {
        SortDirectionText = value ? "صعودی" : "نزولی";
        ApplySort();
    }

    private void UpdateModeFlags()
    {
        var type = CurrentType;
        foreach (var o in TypeOptions) o.IsSelected = o.Type == type;
        SelectedTypeTitle = TypeOptions[Math.Max(0, TypeIndex)].Title;
        IsStatement = type == ReportType.AccountStatement;
        IsDaily = type == ReportType.Daily;
        ShowGenerate = !IsDaily;
        if (IsDaily && DayDate == null)
        {
            var was = _applying;
            _applying = true;
            DayDate = _dates.Today;
            _applying = was;
        }
        if (!IsDaily) { _dailySide = null; DailyIsSales = DailyIsPurchase = false; }
        UsesDates = type is ReportType.PurchasesInRange or ReportType.SalesInRange or ReportType.AccountStatement or ReportType.LinkedPayments or ReportType.Profit;
    }

    private void ClearResult()
    {
        _table = null;
        HasResult = false;
        Rows.Clear();
        Summary.Clear();
        SortColumns.Clear();
    }

    protected override async Task LoadAsync()
    {
        UpdateModeFlags();
        if (IsStatement)
        {
            var list = await _parties.GetListAsync(CurrentSide, null, includeInactive: true);
            var keep = _pendingPartyId ?? SelectedParty?.Id;
            PartyOptions.Clear();
            foreach (var p in list.OrderBy(p => p.Name, StringComparer.CurrentCulture))
                PartyOptions.Add(new PartyOption(p.Id, p.Name));
            SelectedParty = PartyOptions.FirstOrDefault(p => p.Id == keep);
            _pendingPartyId = null;
        }

        if (_autoGenerate)
        {
            _autoGenerate = false;
            await GenerateCoreAsync();
        }
    }

    [RelayCommand]
    private Task Generate() => RunAsync(GenerateCoreAsync);

    private async Task GenerateCoreAsync()
    {
        var type = CurrentType;
        if (type == ReportType.Daily)
        {
            if (_dailySide == null) return;
            if (DayDate == null) throw new UserException("تاریخ روز را وارد کنید.");
            _table = await _reports.BuildAsync(new ReportRequest { Type = ReportType.Daily, Side = _dailySide.Value, From = DayDate });
            ShowTable();
            return;
        }
        var req = new ReportRequest
        {
            Type = type,
            From = UsesDates ? FromDate : null,
            To = UsesDates ? ToDate : null,
            Side = type switch
            {
                ReportType.PurchasesInRange or ReportType.DebtToWholesalers => PartySide.Purchase,
                ReportType.SalesInRange or ReportType.ReceivablesFromCustomers => PartySide.Sales,
                _ => CurrentSide
            },
            PartyId = IsStatement ? SelectedParty?.Id : null
        };
        _table = await _reports.BuildAsync(req);
        ShowTable();
    }

    private void ShowTable()
    {
        if (_table == null) return;
        _applying = true;
        try
        {
            ResultTitle = _table.Title;
            ResultSubtitle = _table.Subtitle;
            Summary.Clear();
            foreach (var (l, v) in _table.Summary) Summary.Add(new SummaryLine(l, v));
            SortColumns.Clear();
            foreach (var c in _table.Columns) SortColumns.Add(c.Header);
            SortIndex = -1;
            RebuildRows();
            HasResult = true;
        }
        finally { _applying = false; }
    }

    private void RebuildRows()
    {
        Rows.Clear();
        if (_table == null) return;
        foreach (var r in _table.Rows) Rows.Add(new ReportRowVm(_table, r));
        NoRows = Rows.Count == 0;
    }

    private void ApplySort()
    {
        if (_applying || _table == null || SortIndex < 0) return;
        _table.SortBy(SortIndex, SortAscending);
        RebuildRows();
    }

    [RelayCommand]
    private Task OpenRow(ReportRowVm? row)
    {
        var r = row?.Ref;
        if (r == null) return Task.CompletedTask;
        return r.IsParty
            ? Nav.GoAsync(Nav.PartyDetail, ("side", r.Side), ("partyId", r.Id))
            : Nav.GoAsync(Nav.DocDetail, ("kind", r.Kind), ("docId", r.Id));
    }

    [RelayCommand]
    private Task ExportExcel() => ExportAsync(
        "xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        (t, p) => _export.ExportExcel(t, p));

    [RelayCommand]
    private Task ExportPdf() => ExportAsync("pdf", "application/pdf", (t, p) => _export.ExportPdf(t, p));

    private Task ExportAsync(string ext, string mime, Action<ReportTable, string> write) => RunAsync(async () =>
    {
        if (_table == null)
        {
            await Dialogs.AlertAsync("گزارش", "ابتدا گزارش را بسازید.");
            return;
        }
        var name = $"hesabyar-report-{DateTime.Now:yyyyMMdd-HHmmss}.{ext}";
        var temp = FileService.NewTempPath(name);
        var table = _table;
        if (ext == "pdf") await PdfFonts.EnsureRegisteredAsync();
        await Task.Run(() => write(table, temp));
        try
        {
            if (await _files.SaveFileAsync(temp, name, mime))
                Toast.Show("فایل با موفقیت ذخیره شد.");
        }
        finally { FileService.TryDelete(temp); }
    });
}

// =====================================================================
//  Backup / restore / merge
// =====================================================================

public sealed partial class BackupViewModel : BaseViewModel
{
    private readonly BackupService _backup;
    private readonly ConflictService _conflicts;
    private readonly FileService _files;
    private readonly JalaliDateService _dates;

    public BackupViewModel(Database db, BackupService backup, ConflictService conflicts, FileService files, JalaliDateService dates) : base(db)
    {
        _backup = backup;
        _conflicts = conflicts;
        _files = files;
        _dates = dates;
        Title = "پشتیبان‌گیری و ادغام";
    }

    [ObservableProperty] private int _conflictCount;
    [ObservableProperty] private bool _hasConflicts;
    [ObservableProperty] private string _conflictText = "";

    protected override async Task LoadAsync()
    {
        ConflictCount = await _conflicts.CountAsync();
        HasConflicts = ConflictCount > 0;
        ConflictText = $"{TextTools.FormatInt(ConflictCount)} مورد تعارض منتظر بررسی شماست";
    }

    private static string CountsText(BackupManifest m)
    {
        string C(string key) => TextTools.FormatInt(m.Counts.TryGetValue(key, out var n) ? n : 0);
        return $"اشخاص: {C("Parties")}\n" +
               $"فاکتورهای خرید: {C("PurchaseInvoices")}\n" +
               $"پرداخت‌ها: {C("Payments")}\n" +
               $"فاکتورهای فروش: {C("SalesInvoices")}\n" +
               $"دریافت‌ها: {C("Receipts")}\n" +
               $"تصاویر: {TextTools.FormatInt(m.Attachments.Count)}";
    }

    [RelayCommand]
    private Task CreateBackup() => RunAsync(async () =>
    {
        var name = $"hesabyar-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
        var temp = FileService.NewTempPath(name);
        try
        {
            var manifest = await _backup.CreateAsync(temp);
            if (await _files.SaveFileAsync(temp, name, "application/zip"))
            {
                await Dialogs.AlertAsync("پشتیبان‌گیری انجام شد",
                    "فایل پشتیبان کامل (اطلاعات و تصاویر) ذخیره شد.\nآن را می‌توانید با فلش، کابل یا هر روش دیگر به دستگاه دیگر منتقل کنید.\n\n" +
                    CountsText(manifest));
            }
        }
        finally { FileService.TryDelete(temp); }
    });

    [RelayCommand]
    private Task Restore() => RunAsync(async () =>
    {
        var path = await _files.PickBackupFileAsync();
        if (path == null) return;
        try
        {
            ExtractedBackup preview = await _backup.ExtractAndValidateAsync(path);
            string info;
            try
            {
                info = $"تاریخ تهیه پشتیبان: {_dates.FormatTimestamp(preview.Manifest.CreatedAtUtc)}\n\n{CountsText(preview.Manifest)}";
            }
            finally { preview.Cleanup(); }

            var ok = await Dialogs.ConfirmAsync("هشدار بازیابی",
                "با بازیابی، «تمام اطلاعات فعلی» برنامه پاک و با اطلاعات این فایل جایگزین می‌شود.\n" +
                "پیش از جایگزینی، یک نسخه ایمنی از اطلاعات فعلی گرفته می‌شود.\n\n" + info +
                "\n\nادامه می‌دهید؟", "جایگزین کن");
            if (!ok) return;

            await _backup.RestoreAsync(path);
            Toast.Show("بازیابی با موفقیت انجام شد.");
            await Nav.HomeAsync();
        }
        finally { FileService.TryDelete(path); }
    });

    [RelayCommand]
    private Task Merge() => RunAsync(async () =>
    {
        var path = await _files.PickBackupFileAsync();
        if (path == null) return;
        try
        {
            var ok = await Dialogs.ConfirmAsync("ادغام اطلاعات",
                "اطلاعات این فایل پشتیبان با اطلاعات فعلی ادغام می‌شود.\n" +
                "هیچ اطلاعات فعلی پاک نمی‌شود، موارد جدید اضافه می‌شوند و موارد تکراری دوباره ثبت نمی‌شوند. " +
                "اگر موردی در هر دو دستگاه جداگانه ویرایش شده باشد، به‌عنوان «تعارض» برای انتخاب شما نگه داشته می‌شود.",
                "ادغام کن");
            if (!ok) return;

            var result = await _backup.MergeAsync(path);
            var lines = result.PerType
                .Where(s => s.Added + s.Duplicates + s.Updated + s.Conflicts > 0)
                .Select(s => $"{s.Label}: {TextTools.FormatInt(s.Added)} جدید، {TextTools.FormatInt(s.Duplicates)} تکراری، " +
                             $"{TextTools.FormatInt(s.Updated)} به‌روزشده، {TextTools.FormatInt(s.Conflicts)} تعارض");
            var summary = $"اضافه‌شده: {TextTools.FormatInt(result.Added)}\n" +
                          $"تکراری (نادیده گرفته شد): {TextTools.FormatInt(result.Duplicates)}\n" +
                          $"به‌روزشده: {TextTools.FormatInt(result.Updated)}\n" +
                          $"تعارض: {TextTools.FormatInt(result.Conflicts)}\n\n" +
                          string.Join("\n", lines);

            await LoadAsync();
            if (result.Conflicts > 0)
            {
                if (await Dialogs.ConfirmAsync("نتیجه ادغام", summary + "\n\nهمین حالا تعارض‌ها را بررسی می‌کنید؟", "بررسی تعارض‌ها", "بعداً"))
                    await Nav.GoAsync(Nav.Conflicts);
            }
            else
            {
                await Dialogs.AlertAsync("نتیجه ادغام", summary);
            }
        }
        finally { FileService.TryDelete(path); }
    });

    [RelayCommand]
    private Task OpenConflicts() => Nav.GoAsync(Nav.Conflicts);
}

// =====================================================================
//  Conflicts
// =====================================================================

public sealed class ConflictRow
{
    public ConflictRow(ConflictItem item)
    {
        Id = item.Id;
        TypeLabel = item.TypeLabel;
        Local = item.Local;
        Incoming = item.Incoming;
    }

    public string Id { get; }
    public string TypeLabel { get; }
    public string Local { get; }
    public string Incoming { get; }
}

public sealed partial class ConflictsViewModel : BaseViewModel
{
    private readonly ConflictService _conflicts;

    public ConflictsViewModel(Database db, ConflictService conflicts) : base(db)
    {
        _conflicts = conflicts;
        Title = "تعارض‌های ادغام";
    }

    public ObservableCollection<ConflictRow> Items { get; } = new();

    [ObservableProperty] private bool _isEmpty;

    protected override async Task LoadAsync()
    {
        var list = await _conflicts.ListAsync();
        Items.Clear();
        foreach (var c in list) Items.Add(new ConflictRow(c));
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private Task KeepLocal(ConflictRow? row) => Resolve(row, useIncoming: false, "نسخه فعلی نگه داشته شد.");

    [RelayCommand]
    private Task UseIncoming(ConflictRow? row) => Resolve(row, useIncoming: true, "نسخه دستگاه دیگر جایگزین شد.");

    private Task Resolve(ConflictRow? row, bool useIncoming, string message) => RunAsync(async () =>
    {
        if (row == null) return;
        await _conflicts.ResolveAsync(row.Id, useIncoming);
        Toast.Show(message);
        await LoadAsync();
    });
}
