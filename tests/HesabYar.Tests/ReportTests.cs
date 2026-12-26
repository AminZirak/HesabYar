using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;
using Xunit;

namespace HesabYar.Tests;

public class ReportTests
{
    [Fact]
    public async Task Purchases_in_range_counts_and_totals()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        await e.AddDoc(DocKind.PurchaseInvoice, p, 100, new DateTime(2026, 1, 1));
        await e.AddDoc(DocKind.PurchaseInvoice, p, 200, new DateTime(2026, 2, 1));
        await e.AddDoc(DocKind.PurchaseInvoice, p, 400, new DateTime(2026, 3, 1));
        await e.AddDoc(DocKind.Payment, p, 50, new DateTime(2026, 2, 5));

        var t = await e.Reports.BuildAsync(new ReportRequest
        {
            Type = ReportType.PurchasesInRange, From = new DateTime(2026, 1, 15), To = new DateTime(2026, 3, 1)
        });
        Assert.Equal(2, t.Rows.Count);
        Assert.Contains(t.Summary, s => s.Label == "تعداد فاکتورها" && s.Value == "۲");
        Assert.Contains(t.Summary, s => s.Label == "مجموع فاکتورها" && s.Value == TextTools.FormatToman(600));
    }

    [Fact]
    public async Task Reversed_range_is_rejected()
    {
        using var e = await TestEnv.CreateAsync();
        await Assert.ThrowsAsync<UserException>(() => e.Reports.BuildAsync(new ReportRequest
        {
            Type = ReportType.SalesInRange, From = new DateTime(2026, 5, 1), To = new DateTime(2026, 1, 1)
        }));
    }

    [Fact]
    public async Task Debt_and_receivable_reports_list_only_the_right_people()
    {
        using var e = await TestEnv.CreateAsync();
        var w1 = await e.AddParty("بدهکار ما", PartySide.Purchase);   // we owe
        var w2 = await e.AddParty("تسویه", PartySide.Purchase);
        var c1 = await e.AddParty("مشتری بدهکار", PartySide.Sales);   // owes us
        var c2 = await e.AddParty("مشتری طلبکار", PartySide.Sales);   // we owe
        await e.AddDoc(DocKind.PurchaseInvoice, w1, 1000);
        await e.AddDoc(DocKind.PurchaseInvoice, w2, 10); await e.AddDoc(DocKind.Payment, w2, 10);
        await e.AddDoc(DocKind.SalesInvoice, c1, 700);
        await e.AddDoc(DocKind.Receipt, c2, 50);

        var debt = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.DebtToWholesalers });
        Assert.Single(debt.Rows);
        Assert.Equal("بدهکار ما", debt.Rows[0].Cells[0]);

        var recv = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.ReceivablesFromCustomers });
        Assert.Single(recv.Rows);
        Assert.Equal("مشتری بدهکار", recv.Rows[0].Cells[0]);
    }

    [Fact]
    public async Task Statement_has_opening_balance_and_running_balance()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        await e.AddDoc(DocKind.PurchaseInvoice, p, 1000, new DateTime(2026, 1, 1));
        await e.AddDoc(DocKind.Payment, p, 300, new DateTime(2026, 1, 2));
        await e.AddDoc(DocKind.PurchaseInvoice, p, 500, new DateTime(2026, 2, 1));
        await e.AddDoc(DocKind.Payment, p, 200, new DateTime(2026, 2, 2));

        var t = await e.Reports.BuildAsync(new ReportRequest
        {
            Type = ReportType.AccountStatement, PartyId = p, Side = PartySide.Purchase, From = new DateTime(2026, 2, 1)
        });
        Assert.Equal(3, t.Rows.Count); // opening + 2 documents
        Assert.Equal(700L, t.Rows[0].Values[5]);   // opening balance
        Assert.Equal(1200L, t.Rows[1].Values[5]);  // after invoice
        Assert.Equal(1000L, t.Rows[2].Values[5]);  // after payment
        Assert.Contains(t.Summary, s => s.Label == "مانده پایانی" && s.Value.StartsWith(TextTools.FormatToman(1000)));
    }

    [Fact]
    public async Task Sorting_works_on_numeric_columns()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        await e.AddDoc(DocKind.PurchaseInvoice, p, 9, new DateTime(2026, 1, 1));
        await e.AddDoc(DocKind.PurchaseInvoice, p, 100, new DateTime(2026, 1, 2));
        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.PurchasesInRange });
        t.SortBy(2, ascending: true);
        Assert.Equal(new object?[] { 9L, 100L }, t.Rows.Select(r => r.Values[2]).ToArray());
    }

    [Fact]
    public async Task Excel_export_is_a_valid_zip_with_expected_parts()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x & <y>");
        await e.AddDoc(DocKind.PurchaseInvoice, p, 1234);
        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.PurchasesInRange });
        var path = Path.Combine(e.Root, "r.xlsx");
        new ExportService().ExportExcel(t, path);

        using var z = System.IO.Compression.ZipFile.OpenRead(path);
        var names = z.Entries.Select(x => x.FullName).ToHashSet();
        Assert.Contains("[Content_Types].xml", names);
        Assert.Contains("xl/worksheets/sheet1.xml", names);
        using var rd = new StreamReader(z.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var xml = rd.ReadToEnd();
        System.Xml.Linq.XDocument.Parse(xml); // well-formed (special characters escaped)
        Assert.Contains("<v>1234</v>", xml);
    }
}

public class ProfitReportTests
{
    [Fact]
    public async Task Profit_report_groups_by_jalali_month_and_totals_match_the_dashboard()
    {
        using var e = await TestEnv.CreateAsync();
        var c = await e.AddParty("c", PartySide.Sales);
        var w = await e.AddParty("w", PartySide.Purchase);
        var d1 = new DateTime(2026, 4, 10);   // Farvardin/Ordibehesht 1405
        var d2 = new DateTime(2026, 6, 10);
        await e.AddDoc(DocKind.SalesInvoice, c, 1000, d1);
        await e.AddDoc(DocKind.SalesInvoice, c, 500, d2);
        await e.AddDoc(DocKind.PurchaseInvoice, w, 400, d1);
        await e.AddDoc(DocKind.Receipt, c, 9999, d1); // must not count
        await e.Expenses.SaveAsync(new ExpenseInput { Title = "x", Amount = 100, Date = d2 });

        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.Profit });
        Assert.Equal(2, t.Rows.Count);
        Assert.Equal(600L, t.Rows[0].Values[4]);   // 1000 - 400
        Assert.Equal(400L, t.Rows[1].Values[4]);   // 500 - 100
        var o = await e.Ledger.GetOverviewAsync();
        Assert.Contains(t.Summary, s => s.Label == "سود مجموعه" && s.Value == TextTools.FormatToman(o.Profit));
        Assert.Equal(1000L, o.Profit);

        var ranged = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.Profit, From = new DateTime(2026, 6, 1) });
        Assert.Single(ranged.Rows);
        Assert.Contains(ranged.Summary, s => s.Label == "سود مجموعه" && s.Value == TextTools.FormatToman(400));
    }

    [Fact]
    public async Task Loss_is_labelled_and_empty_period_is_fine()
    {
        using var e = await TestEnv.CreateAsync();
        var empty = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.Profit });
        Assert.Empty(empty.Rows);
        await e.Expenses.SaveAsync(new ExpenseInput { Title = "x", Amount = 70, Date = new DateTime(2026, 4, 1) });
        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.Profit });
        Assert.Contains(t.Summary, s => s.Label == "زیان مجموعه");
    }
}

public class DailyReportTests
{
    [Fact]
    public async Task Daily_sales_shows_only_the_chosen_day()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x", PartySide.Sales);
        await e.AddDoc(DocKind.SalesInvoice, p, 100, new DateTime(2026, 5, 1));
        await e.AddDoc(DocKind.SalesInvoice, p, 200, new DateTime(2026, 5, 2));
        await e.AddDoc(DocKind.SalesInvoice, p, 400, new DateTime(2026, 5, 2));
        await e.AddDoc(DocKind.SalesInvoice, p, 800, new DateTime(2026, 5, 3));

        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.Daily, Side = PartySide.Sales, From = new DateTime(2026, 5, 2, 15, 30, 0) });
        Assert.Equal(2, t.Rows.Count);
        Assert.Contains("فروش", t.Title);
        Assert.Contains("روزانه", t.Title);
        Assert.Contains(t.Summary, s => s.Value == TextTools.FormatToman(600));
    }

    [Fact]
    public async Task Daily_purchase_ignores_sales_and_empty_day_is_empty()
    {
        using var e = await TestEnv.CreateAsync();
        var w = await e.AddParty("w", PartySide.Purchase);
        var c = await e.AddParty("c", PartySide.Sales);
        await e.AddDoc(DocKind.PurchaseInvoice, w, 100, new DateTime(2026, 5, 2));
        await e.AddDoc(DocKind.SalesInvoice, c, 999, new DateTime(2026, 5, 2));

        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.Daily, Side = PartySide.Purchase, From = new DateTime(2026, 5, 2) });
        Assert.Single(t.Rows);
        Assert.Contains("خرید", t.Title);

        var empty = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.Daily, Side = PartySide.Purchase, From = new DateTime(2026, 5, 9) });
        Assert.Empty(empty.Rows);
    }

    [Fact]
    public async Task Daily_without_a_day_is_rejected()
    {
        using var e = await TestEnv.CreateAsync();
        await Assert.ThrowsAsync<UserException>(() => e.Reports.BuildAsync(new ReportRequest { Type = ReportType.Daily, Side = PartySide.Sales }));
    }
}
