using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;

namespace HesabYar.Core.Services;

public enum ReportType
{
    PurchasesInRange = 1,
    SalesInRange = 2,
    DebtToWholesalers = 3,
    ReceivablesFromCustomers = 4,
    AccountStatement = 5,
    CustomerList = 6,
    LinkedPayments = 7,
    Profit = 8,
    /// <summary>One day of purchases or sales (Side + From = the day).</summary>
    Daily = 9
}

public sealed class ReportRequest
{
    public ReportType Type { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>Only for <see cref="ReportType.AccountStatement"/>.</summary>
    public string? PartyId { get; set; }
    public PartySide Side { get; set; } = PartySide.Purchase;
}

/// <summary>What tapping a row opens: a person's page or a document's details.</summary>
public sealed record ReportRef(bool IsParty, PartySide Side, DocKind Kind, string Id);

public sealed class ReportColumn
{
    public string Header { get; init; } = "";
    public bool IsNumeric { get; init; }
    public double Weight { get; init; } = 1;
}

public sealed class ReportRow
{
    /// <summary>Text shown in the UI and in the PDF (Persian digits).</summary>
    public string[] Cells { get; init; } = Array.Empty<string>();

    /// <summary>Raw values: long for amounts/counts (numeric Excel cells and sorting), DateTime for dates, string otherwise.</summary>
    public object?[] Values { get; init; } = Array.Empty<object?>();

    public ReportRef? Ref { get; init; }
}

public sealed class ReportTable
{
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public List<ReportColumn> Columns { get; } = new();
    public List<ReportRow> Rows { get; set; } = new();
    public List<(string Label, string Value)> Summary { get; } = new();

    public void SortBy(int column, bool ascending)
    {
        if (column < 0 || column >= Columns.Count) return;
        Rows = (ascending
            ? Rows.OrderBy(r => r.Values[column], ValueComparer.Instance)
            : Rows.OrderByDescending(r => r.Values[column], ValueComparer.Instance)).ToList();
    }

    private sealed class ValueComparer : IComparer<object?>
    {
        public static readonly ValueComparer Instance = new();
        public int Compare(object? a, object? b)
        {
            if (a is long la && b is long lb) return la.CompareTo(lb);
            if (a is DateTime da && b is DateTime db) return da.CompareTo(db);
            return string.Compare(a?.ToString(), b?.ToString(), StringComparison.CurrentCulture);
        }
    }
}

public sealed class ReportService
{
    private readonly Database _db;
    private readonly LedgerService _ledger;
    private readonly PartyService _parties;
    private readonly JalaliDateService _dates;

    public ReportService(Database db, LedgerService ledger, PartyService parties, JalaliDateService dates)
    {
        _db = db;
        _ledger = ledger;
        _parties = parties;
        _dates = dates;
    }

    public Task<ReportTable> BuildAsync(ReportRequest r) => r.Type switch
    {
        ReportType.PurchasesInRange => BuildInvoicesAsync(PartySide.Purchase, r),
        ReportType.SalesInRange => BuildInvoicesAsync(PartySide.Sales, r),
        ReportType.DebtToWholesalers => BuildOutstandingAsync(PartySide.Purchase),
        ReportType.ReceivablesFromCustomers => BuildOutstandingAsync(PartySide.Sales),
        ReportType.AccountStatement => BuildStatementAsync(r),
        ReportType.CustomerList => BuildCustomerListAsync(),
        ReportType.LinkedPayments => BuildLinkedPaymentsAsync(r),
        ReportType.Profit => BuildProfitAsync(r),
        ReportType.Daily => BuildDailyAsync(r),
        _ => throw new ArgumentOutOfRangeException(nameof(r))
    };

    private string Period(DateTime? from, DateTime? to)
    {
        if (!from.HasValue && !to.HasValue) return "کل دوره";
        var f = from.HasValue ? _dates.Format(from.Value) : "ابتدا";
        var t = to.HasValue ? _dates.Format(to.Value) : "انتها";
        return $"از {f} تا {t}";
    }

    private static string Fa(long n) => TextTools.FormatAmount(n);

    // ---- daily report: purchases or sales of one chosen day ----

    private async Task<ReportTable> BuildDailyAsync(ReportRequest r)
    {
        if (!r.From.HasValue) throw new UserException("تاریخ روز را وارد کنید.");
        var day = r.From.Value.Date;
        var t = await BuildInvoicesAsync(r.Side, new ReportRequest { Type = r.Type, Side = r.Side, From = day, To = day });
        t.Title = r.Side == PartySide.Purchase ? "گزارش روزانه خرید" : "گزارش روزانه فروش";
        t.Subtitle = "روز " + _dates.FormatLong(day) + " (" + _dates.Format(day) + ")";
        return t;
    }

    // ---- 1 & 2: purchases / sales within a period ----

    private async Task<ReportTable> BuildInvoicesAsync(PartySide side, ReportRequest r)
    {
        if (r.From.HasValue && r.To.HasValue && r.From.Value.Date > r.To.Value.Date)
            throw new UserException("تاریخ شروع نباید بعد از تاریخ پایان باشد.");

        var invKind = side.InvoiceKind();
        var payKind = side.PaymentKind();
        var parties = (await _db.Connection.QueryAsync<Party>("SELECT * FROM Parties")).ToDictionary(p => p.Id);

        var where = "IsDeleted = 0";
        var args = new List<object>();
        if (r.From.HasValue) { where += " AND Date >= ?"; args.Add(r.From.Value.Date); }
        if (r.To.HasValue) { where += " AND Date <= ?"; args.Add(r.To.Value.Date); }

        var invoices = await QueryDocsAsync(invKind, where, args.ToArray());
        var payments = await QueryDocsAsync(payKind, where, args.ToArray());

        var t = new ReportTable
        {
            Title = side == PartySide.Purchase ? "گزارش خرید در بازه زمانی" : "گزارش فروش در بازه زمانی",
            Subtitle = Period(r.From, r.To)
        };
        t.Columns.Add(new ReportColumn { Header = "تاریخ", Weight = 1.2 });
        t.Columns.Add(new ReportColumn { Header = side.PartyTitle(), Weight = 2 });
        t.Columns.Add(new ReportColumn { Header = $"مبلغ ({AppTerms.Currency})", IsNumeric = true, Weight = 1.5 });
        t.Columns.Add(new ReportColumn { Header = "توضیحات", Weight = 3 });

        t.Rows = invoices.OrderByDescending(d => d.Date).ThenByDescending(d => d.CreatedAt).Select(d => new ReportRow
        {
            Cells = new[]
            {
                _dates.Format(d.Date),
                parties.TryGetValue(d.PartyId, out var p) ? p.Name : "",
                Fa(d.Amount),
                d.Description ?? ""
            },
            Values = new object?[] { d.Date, parties.TryGetValue(d.PartyId, out var p2) ? p2.Name : "", d.Amount, d.Description ?? "" },
            Ref = new ReportRef(false, side, invKind, d.Id)
        }).ToList();

        var invTotal = invoices.Sum(d => d.Amount);
        var payTotal = payments.Sum(d => d.Amount);
        var balance = BalanceCalculator.Compute(side, invTotal, payTotal);
        t.Summary.Add(("تعداد فاکتورها", TextTools.FormatInt(invoices.Count)));
        t.Summary.Add(("مجموع فاکتورها", TextTools.FormatToman(invTotal)));
        t.Summary.Add((side == PartySide.Purchase ? "تعداد پرداخت‌ها" : "تعداد دریافت‌ها", TextTools.FormatInt(payments.Count)));
        t.Summary.Add((side == PartySide.Purchase ? "مجموع پرداخت‌ها" : "مجموع دریافت‌ها", TextTools.FormatToman(payTotal)));
        t.Summary.Add(("مانده در این بازه", $"{TextTools.FormatToman(balance.Amount)} ({balance.StatusText})"));
        return t;
    }

    private async Task<List<FinancialDocument>> QueryDocsAsync(DocKind kind, string where, object[] args)
    {
        var sql = $"SELECT * FROM {kind.TableName()} WHERE {where}";
        return kind switch
        {
            DocKind.PurchaseInvoice => (await _db.Connection.QueryAsync<PurchaseInvoice>(sql, args)).Cast<FinancialDocument>().ToList(),
            DocKind.SalesInvoice => (await _db.Connection.QueryAsync<SalesInvoice>(sql, args)).Cast<FinancialDocument>().ToList(),
            DocKind.Payment => (await _db.Connection.QueryAsync<Payment>(sql, args)).Cast<FinancialDocument>().ToList(),
            _ => (await _db.Connection.QueryAsync<Receipt>(sql, args)).Cast<FinancialDocument>().ToList()
        };
    }

    // ---- 3 & 4: outstanding balances ----

    private async Task<ReportTable> BuildOutstandingAsync(PartySide side)
    {
        var list = await _parties.GetListAsync(side, null, includeInactive: true);
        var wanted = side == PartySide.Purchase ? BalanceStatus.WeOwe : BalanceStatus.OwedToUs;
        var items = list.Where(i => i.Balance.Status == wanted).ToList();

        var t = new ReportTable
        {
            Title = side == PartySide.Purchase ? "گزارش بدهی به عمده‌فروشان" : "گزارش طلب از مشتریان",
            Subtitle = "وضعیت کل حساب‌ها تا امروز"
        };
        t.Columns.Add(new ReportColumn { Header = side.PartyTitle(), Weight = 2.5 });
        t.Columns.Add(new ReportColumn { Header = "جمع فاکتورها", IsNumeric = true, Weight = 1.6 });
        t.Columns.Add(new ReportColumn { Header = side == PartySide.Purchase ? "جمع پرداخت‌ها" : "جمع دریافت‌ها", IsNumeric = true, Weight = 1.6 });
        t.Columns.Add(new ReportColumn { Header = $"مانده ({AppTerms.Currency})", IsNumeric = true, Weight = 1.6 });

        t.Rows = items.OrderByDescending(i => i.Balance.Amount).Select(i => new ReportRow
        {
            Cells = new[] { i.Name, Fa(i.InvoiceTotal), Fa(i.PaymentTotal), Fa(i.Balance.Amount) },
            Values = new object?[] { i.Name, i.InvoiceTotal, i.PaymentTotal, i.Balance.Amount },
            Ref = new ReportRef(true, side, side.InvoiceKind(), i.Id)
        }).ToList();

        t.Summary.Add((side == PartySide.Purchase ? "تعداد عمده‌فروشان طلبکار" : "تعداد مشتریان بدهکار", TextTools.FormatInt(items.Count)));
        t.Summary.Add((side == PartySide.Purchase ? "مجموع بدهی ما" : "مجموع طلب ما", TextTools.FormatToman(items.Sum(i => i.Balance.Amount))));
        return t;
    }

    // ---- 8: profit = sales invoices - purchase invoices - expenses, per Jalali month ----

    private sealed class DateAmount
    {
        public DateTime Date { get; set; }
        public long Amount { get; set; }
    }

    private async Task<List<DateAmount>> LoadDatedAmountsAsync(string table, ReportRequest r)
    {
        var sql = $"SELECT Date AS Date, Amount AS Amount FROM {table} WHERE IsDeleted = 0";
        var args = new List<object>();
        if (r.From.HasValue) { sql += " AND Date >= ?"; args.Add(r.From.Value.Date); }
        if (r.To.HasValue) { sql += " AND Date <= ?"; args.Add(r.To.Value.Date); }
        return await _db.Connection.QueryAsync<DateAmount>(sql, args.ToArray());
    }

    private async Task<ReportTable> BuildProfitAsync(ReportRequest r)
    {
        if (r.From.HasValue && r.To.HasValue && r.From.Value.Date > r.To.Value.Date)
            throw new UserException("تاریخ شروع نباید بعد از تاریخ پایان باشد.");

        var sales = await LoadDatedAmountsAsync("SalesInvoices", r);
        var purchases = await LoadDatedAmountsAsync("PurchaseInvoices", r);
        var expenses = await LoadDatedAmountsAsync("Expenses", r);

        string Month(DateTime d) => _dates.ToJalaliAscii(d)[..7]; // "1405/03"
        Dictionary<string, long> Sum(List<DateAmount> l) =>
            l.GroupBy(x => Month(x.Date)).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        var s = Sum(sales);
        var p = Sum(purchases);
        var e = Sum(expenses);
        var months = s.Keys.Union(p.Keys).Union(e.Keys).OrderBy(k => k, StringComparer.Ordinal).ToList();

        long Get(Dictionary<string, long> d, string k) => d.TryGetValue(k, out var v) ? v : 0;

        var t = new ReportTable
        {
            Title = "گزارش سود",
            Subtitle = Period(r.From, r.To) + " • سود = فروش − خرید − هزینه‌ها"
        };
        t.Columns.Add(new ReportColumn { Header = "ماه", Weight = 1.2 });
        t.Columns.Add(new ReportColumn { Header = $"فروش ({AppTerms.Currency})", IsNumeric = true, Weight = 1.6 });
        t.Columns.Add(new ReportColumn { Header = $"خرید ({AppTerms.Currency})", IsNumeric = true, Weight = 1.6 });
        t.Columns.Add(new ReportColumn { Header = $"هزینه‌ها ({AppTerms.Currency})", IsNumeric = true, Weight = 1.6 });
        t.Columns.Add(new ReportColumn { Header = $"سود / زیان ({AppTerms.Currency})", IsNumeric = true, Weight = 1.8 });

        t.Rows = months.Select(m =>
        {
            long sv = Get(s, m), pv = Get(p, m), ev = Get(e, m), profit = sv - pv - ev;
            return new ReportRow
            {
                Cells = new[] { TextTools.ToPersianDigits(m), Fa(sv), Fa(pv), Fa(ev), Fa(profit) },
                Values = new object?[] { m, sv, pv, ev, profit }
            };
        }).ToList();

        long st = sales.Sum(x => x.Amount), pt = purchases.Sum(x => x.Amount), et = expenses.Sum(x => x.Amount);
        var total = st - pt - et;
        t.Summary.Add(("مجموع فروش", TextTools.FormatToman(st)));
        t.Summary.Add(("مجموع خرید", TextTools.FormatToman(pt)));
        t.Summary.Add(("مجموع هزینه‌ها", TextTools.FormatToman(et)));
        t.Summary.Add((total >= 0 ? "سود مجموعه" : "زیان مجموعه", TextTools.FormatToman(Math.Abs(total))));
        if (st > 0)
            t.Summary.Add(("درصد سود از فروش", TextTools.ToPersianDigits((total * 100.0 / st).ToString("0.#")) + "٪"));
        return t;
    }

    // ---- 7: customer payments made directly into a wholesaler's account ----

    private sealed class LinkedRow
    {
        public string ReceiptId { get; set; } = "";
        public DateTime Date { get; set; }
        public long Amount { get; set; }
        public string? Description { get; set; }
        public string CustomerName { get; set; } = "";
        public string WholesalerName { get; set; } = "";
    }

    private async Task<ReportTable> BuildLinkedPaymentsAsync(ReportRequest r)
    {
        if (r.From.HasValue && r.To.HasValue && r.From.Value.Date > r.To.Value.Date)
            throw new UserException("تاریخ شروع نباید بعد از تاریخ پایان باشد.");

        var sql = "SELECT r.Id AS ReceiptId, r.Date AS Date, r.Amount AS Amount, r.Description AS Description, " +
                  "c.Name AS CustomerName, w.Name AS WholesalerName " +
                  "FROM Receipts r JOIN Payments p ON p.LinkId = r.LinkId AND p.IsDeleted = 0 " +
                  "JOIN Parties c ON c.Id = r.PartyId JOIN Parties w ON w.Id = p.PartyId " +
                  "WHERE r.IsDeleted = 0 AND r.LinkId IS NOT NULL";
        var args = new List<object>();
        if (r.From.HasValue) { sql += " AND r.Date >= ?"; args.Add(r.From.Value.Date); }
        if (r.To.HasValue) { sql += " AND r.Date <= ?"; args.Add(r.To.Value.Date); }
        var rows = (await _db.Connection.QueryAsync<LinkedRow>(sql, args.ToArray()))
            .OrderByDescending(x => x.Date).ToList();

        var t = new ReportTable
        {
            Title = $"واریز {AppTerms.Customers} به حساب {AppTerms.Wholesalers}",
            Subtitle = Period(r.From, r.To)
        };
        t.Columns.Add(new ReportColumn { Header = "تاریخ", Weight = 1.2 });
        t.Columns.Add(new ReportColumn { Header = PartySide.Sales.PartyTitle(), Weight = 2 });
        t.Columns.Add(new ReportColumn { Header = PartySide.Purchase.PartyTitle(), Weight = 2 });
        t.Columns.Add(new ReportColumn { Header = $"مبلغ ({AppTerms.Currency})", IsNumeric = true, Weight = 1.5 });
        t.Columns.Add(new ReportColumn { Header = "توضیحات", Weight = 3 });
        t.Rows = rows.Select(x => new ReportRow
        {
            Cells = new[] { _dates.Format(x.Date), x.CustomerName, x.WholesalerName, Fa(x.Amount), x.Description ?? "" },
            Values = new object?[] { x.Date, x.CustomerName, x.WholesalerName, x.Amount, x.Description ?? "" },
            Ref = new ReportRef(false, PartySide.Sales, DocKind.Receipt, x.ReceiptId)
        }).ToList();

        t.Summary.Add(("تعداد واریزها", TextTools.FormatInt(rows.Count)));
        t.Summary.Add(("مجموع واریزها", TextTools.FormatToman(rows.Sum(x => x.Amount))));
        foreach (var g in rows.GroupBy(x => x.WholesalerName).OrderByDescending(g => g.Sum(x => x.Amount)))
            t.Summary.Add(($"جمع واریز به {g.Key}", TextTools.FormatToman(g.Sum(x => x.Amount))));
        return t;
    }

    // ---- 6: customers' contact list ----

    private async Task<ReportTable> BuildCustomerListAsync()
    {
        var parties = await _db.Connection.QueryAsync<Party>(
            "SELECT p.* FROM Parties p WHERE p.IsDeleted = 0 AND EXISTS (" +
            "SELECT 1 FROM PartyRoles r WHERE r.PartyId = p.Id AND r.Role = ? AND r.IsDeleted = 0 AND r.IsActive = 1)",
            (int)PartyRoleType.Customer);
        parties = parties.OrderBy(p => p.Name, StringComparer.CurrentCulture).ToList();

        var t = new ReportTable
        {
            Title = $"فهرست {AppTerms.Customers}",
            Subtitle = "نام، شماره تماس و آدرس"
        };
        t.Columns.Add(new ReportColumn { Header = "نام", Weight = 2 });
        t.Columns.Add(new ReportColumn { Header = "موبایل", Weight = 1.5 });
        t.Columns.Add(new ReportColumn { Header = "تلفن ثابت", Weight = 1.5 });
        t.Columns.Add(new ReportColumn { Header = "آدرس", Weight = 4 });

        t.Rows = parties.Select(p => new ReportRow
        {
            Cells = new[] { p.Name, TextTools.ToPersianDigits(p.Mobile), TextTools.ToPersianDigits(p.Phone), p.Address ?? "" },
            // phone numbers stay text so Excel keeps the leading zero
            Values = new object?[] { p.Name, TextTools.ToLatinDigits(p.Mobile), TextTools.ToLatinDigits(p.Phone), p.Address ?? "" },
            Ref = new ReportRef(true, PartySide.Sales, DocKind.SalesInvoice, p.Id)
        }).ToList();

        t.Summary.Add(("تعداد", TextTools.FormatInt(parties.Count)));
        return t;
    }

    // ---- 5: account statement of one person ----

    private async Task<ReportTable> BuildStatementAsync(ReportRequest r)
    {
        if (string.IsNullOrEmpty(r.PartyId)) throw new UserException("ابتدا یک شخص را انتخاب کنید.");
        if (r.From.HasValue && r.To.HasValue && r.From.Value.Date > r.To.Value.Date)
            throw new UserException("تاریخ شروع نباید بعد از تاریخ پایان باشد.");

        var side = r.Side;
        var party = await _parties.GetAsync(r.PartyId) ?? throw new UserException("شخص موردنظر پیدا نشد.");
        var invKind = side.InvoiceKind();
        var payKind = side.PaymentKind();

        var where = "IsDeleted = 0 AND PartyId = ?";
        var args = new List<object> { r.PartyId };
        if (r.From.HasValue) { where += " AND Date >= ?"; args.Add(r.From.Value.Date); }
        if (r.To.HasValue) { where += " AND Date <= ?"; args.Add(r.To.Value.Date); }

        var invoices = await QueryDocsAsync(invKind, where, args.ToArray());
        var payments = await QueryDocsAsync(payKind, where, args.ToArray());

        long opening = 0;
        if (r.From.HasValue)
        {
            var before = await _ledger.GetTotalsBeforeAsync(r.PartyId, side, r.From.Value);
            opening = before.InvoiceTotal - before.PaymentTotal;
        }

        var t = new ReportTable
        {
            Title = $"گردش حساب {party.Name}",
            Subtitle = $"{side.PartyTitle()} — {Period(r.From, r.To)}"
        };
        t.Columns.Add(new ReportColumn { Header = "تاریخ", Weight = 1.2 });
        t.Columns.Add(new ReportColumn { Header = "نوع", Weight = 1.2 });
        t.Columns.Add(new ReportColumn { Header = "توضیحات", Weight = 2.5 });
        t.Columns.Add(new ReportColumn { Header = "فاکتور", IsNumeric = true, Weight = 1.5 });
        t.Columns.Add(new ReportColumn { Header = side == PartySide.Purchase ? "پرداخت" : "دریافت", IsNumeric = true, Weight = 1.5 });
        t.Columns.Add(new ReportColumn { Header = "مانده", IsNumeric = true, Weight = 2 });

        // chronological with a running balance; documents on the same day: invoices first
        var entries = invoices.Select(d => (Doc: d, IsInvoice: true))
            .Concat(payments.Select(d => (Doc: d, IsInvoice: false)))
            .OrderBy(e => e.Doc.Date).ThenBy(e => e.IsInvoice ? 0 : 1).ThenBy(e => e.Doc.CreatedAt)
            .ToList();

        var rows = new List<ReportRow>();
        long running = opening;
        string BalText(long signed) { var b = new BalanceInfo(side, signed); return $"{Fa(b.Amount)} ({b.StatusText})"; }

        if (r.From.HasValue)
        {
            rows.Add(new ReportRow
            {
                Cells = new[] { _dates.Format(r.From.Value), "مانده اولیه", "", "", "", BalText(opening) },
                Values = new object?[] { r.From.Value.Date, "مانده اولیه", "", 0L, 0L, Math.Abs(opening) }
            });
        }
        foreach (var (doc, isInvoice) in entries)
        {
            running += isInvoice ? doc.Amount : -doc.Amount;
            var kind = isInvoice ? invKind : payKind;
            rows.Add(new ReportRow
            {
                Cells = new[]
                {
                    _dates.Format(doc.Date), kind.Title(), doc.Description ?? "",
                    isInvoice ? Fa(doc.Amount) : "", isInvoice ? "" : Fa(doc.Amount), BalText(running)
                },
                Values = new object?[] { doc.Date, kind.Title(), doc.Description ?? "", isInvoice ? doc.Amount : 0L, isInvoice ? 0L : doc.Amount, Math.Abs(running) },
                Ref = new ReportRef(false, side, kind, doc.Id)
            });
        }
        t.Rows = rows;

        var invTotal = invoices.Sum(d => d.Amount);
        var payTotal = payments.Sum(d => d.Amount);
        var final = new BalanceInfo(side, opening + invTotal - payTotal);
        t.Summary.Add(("تعداد فاکتورها", TextTools.FormatInt(invoices.Count)));
        t.Summary.Add(("مجموع فاکتورها", TextTools.FormatToman(invTotal)));
        t.Summary.Add((side == PartySide.Purchase ? "تعداد پرداخت‌ها" : "تعداد دریافت‌ها", TextTools.FormatInt(payments.Count)));
        t.Summary.Add((side == PartySide.Purchase ? "مجموع پرداخت‌ها" : "مجموع دریافت‌ها", TextTools.FormatToman(payTotal)));
        t.Summary.Add(("مانده پایانی", $"{TextTools.FormatToman(final.Amount)} ({final.StatusText})"));
        return t;
    }
}
