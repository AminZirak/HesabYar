using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;
using Xunit;

namespace HesabYar.Tests;

public class ExpenseTests
{
    private static ExpenseInput Input(string title = "اجاره", long amount = 1000, DateTime? date = null, string? notes = null) =>
        new() { Title = title, Amount = amount, Date = date ?? new DateTime(2026, 1, 10), Notes = notes };

    [Fact]
    public async Task Create_read_update_delete()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.Expenses.SaveAsync(Input(notes: "ماه اول"));
        var x = await e.Expenses.GetAsync(id);
        Assert.NotNull(x);
        Assert.Equal("اجاره", x!.Title);
        Assert.Equal(1, x.Revision);

        await e.Expenses.SaveAsync(new ExpenseInput { Id = id, Title = "اجاره مغازه", Amount = 2500, Date = new DateTime(2026, 2, 1) });
        x = await e.Expenses.GetAsync(id);
        Assert.Equal("اجاره مغازه", x!.Title);
        Assert.Equal(2500, x.Amount);
        Assert.Equal(2, x.Revision);
        Assert.Null(x.Notes);

        await e.Expenses.DeleteAsync(id);
        Assert.Null(await e.Expenses.GetAsync(id));
        Assert.Equal(0, await e.CountAsync("Expenses"));
        Assert.Equal(1, await e.CountAsync("Expenses", includeDeleted: true)); // soft delete
        Assert.Empty((await e.Expenses.ListAsync()).Items);
    }

    [Theory]
    [InlineData("", 100)]
    [InlineData("   ", 100)]
    [InlineData("x", 0)]
    [InlineData("x", -5)]
    public async Task Invalid_input_is_rejected(string title, long amount)
    {
        using var e = await TestEnv.CreateAsync();
        await Assert.ThrowsAsync<UserException>(() => e.Expenses.SaveAsync(Input(title, amount)));
        Assert.Equal(0, await e.CountAsync("Expenses"));
    }

    [Fact]
    public async Task Updating_a_deleted_expense_fails()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.Expenses.SaveAsync(Input());
        await e.Expenses.DeleteAsync(id);
        await Assert.ThrowsAsync<UserException>(() => e.Expenses.SaveAsync(Input().WithId(id)));
    }

    [Fact]
    public async Task List_filters_by_search_and_dates_and_totals()
    {
        using var e = await TestEnv.CreateAsync();
        await e.Expenses.SaveAsync(Input("اجاره", 100, new DateTime(2026, 1, 1)));
        await e.Expenses.SaveAsync(Input("سوخت", 200, new DateTime(2026, 2, 1), "بنزین"));
        await e.Expenses.SaveAsync(Input("حقوق", 400, new DateTime(2026, 3, 1)));

        var all = await e.Expenses.ListAsync();
        Assert.Equal(3, all.Items.Count);
        Assert.Equal(700, all.Total);
        Assert.Equal("حقوق", all.Items[0].Title); // newest first

        var range = await e.Expenses.ListAsync(new ExpenseQuery { From = new DateTime(2026, 1, 15), To = new DateTime(2026, 3, 1) });
        Assert.Equal(600, range.Total);

        var search = await e.Expenses.ListAsync(new ExpenseQuery { Search = "بنزین" });
        Assert.Single(search.Items);

        var oldest = await e.Expenses.ListAsync(new ExpenseQuery { NewestFirst = false });
        Assert.Equal("اجاره", oldest.Items[0].Title);
    }

    [Fact]
    public async Task Profit_is_sales_minus_purchases_minus_expenses()
    {
        using var e = await TestEnv.CreateAsync();
        var supplier = await e.AddParty("s", PartySide.Purchase);
        var customer = await e.AddParty("c", PartySide.Sales);
        await e.AddDoc(DocKind.SalesInvoice, customer, 1000);
        await e.AddDoc(DocKind.PurchaseInvoice, supplier, 300);
        await e.Expenses.SaveAsync(Input(amount: 150));
        await e.Expenses.SaveAsync(Input("دوم", 50));
        // payments/receipts must not change profit
        await e.AddDoc(DocKind.Receipt, customer, 999);
        await e.AddDoc(DocKind.Payment, supplier, 111);

        var o = await e.Ledger.GetOverviewAsync();
        Assert.Equal(1000, o.SalesTotal);
        Assert.Equal(300, o.PurchaseTotal);
        Assert.Equal(200, o.ExpenseTotal);
        Assert.Equal(2, o.ExpenseCount);
        Assert.Equal(500, o.Profit);

        var id = (await e.Expenses.ListAsync()).Items[0].Id;
        await e.Expenses.DeleteAsync(id);
        Assert.True((await e.Ledger.GetOverviewAsync()).ExpenseTotal < 200);
    }

    [Fact]
    public async Task Profit_can_be_negative()
    {
        using var e = await TestEnv.CreateAsync();
        await e.Expenses.SaveAsync(Input(amount: 70));
        Assert.Equal(-70, (await e.Ledger.GetOverviewAsync()).Profit);
    }

    [Fact]
    public async Task Expenses_survive_backup_restore_and_merge_once()
    {
        using var a = await TestEnv.CreateAsync();
        await a.Expenses.SaveAsync(Input("اجاره", 500));
        var zip = Path.Combine(a.Root, "b.zip");
        var manifest = await a.Backup.CreateAsync(zip);
        Assert.Equal(1, manifest.Counts["Expenses"]);

        using var b = await TestEnv.CreateAsync();
        var r1 = await b.Backup.MergeAsync(zip);
        Assert.Contains(r1.PerType, s => s.Label == "هزینه‌ها" && s.Added == 1);
        var r2 = await b.Backup.MergeAsync(zip);
        Assert.Contains(r2.PerType, s => s.Label == "هزینه‌ها" && s.Added == 0 && s.Duplicates == 1);
        Assert.Equal(1, await b.CountAsync("Expenses"));

        using var c = await TestEnv.CreateAsync();
        await c.Backup.RestoreAsync(zip);
        Assert.Equal(500, (await c.Expenses.ListAsync()).Total);
    }

    [Fact]
    public async Task Expense_edited_on_both_devices_becomes_a_conflict_that_can_be_resolved()
    {
        using var a = await TestEnv.CreateAsync();
        var id = await a.Expenses.SaveAsync(Input("اجاره", 500));
        var zip0 = Path.Combine(a.Root, "0.zip");
        await a.Backup.CreateAsync(zip0);

        using var b = await TestEnv.CreateAsync();
        await b.Backup.MergeAsync(zip0);

        await a.Expenses.SaveAsync(new ExpenseInput { Id = id, Title = "نسخه A", Amount = 600, Date = new DateTime(2026, 1, 10) });
        await b.Expenses.SaveAsync(new ExpenseInput { Id = id, Title = "نسخه B", Amount = 700, Date = new DateTime(2026, 1, 10) });
        var zipA = Path.Combine(a.Root, "a.zip");
        await a.Backup.CreateAsync(zipA);

        var r = await b.Backup.MergeAsync(zipA);
        Assert.Equal(1, r.Conflicts);
        var list = await b.Conflicts.ListAsync();
        Assert.Single(list);
        Assert.Equal("هزینه", list[0].TypeLabel);
        Assert.Contains("نسخه A", list[0].Incoming);
        Assert.Contains("نسخه B", list[0].Local);

        await b.Conflicts.ResolveAsync(list[0].Id, useIncoming: true);
        Assert.Equal("نسخه A", (await b.Expenses.GetAsync(id))!.Title);
    }

    [Fact]
    public async Task Database_is_at_the_current_schema_version()
    {
        using var e = await TestEnv.CreateAsync();
        Assert.Equal(3, HesabYar.Core.Data.Migrator.CurrentVersion);
        var v = await e.Db.Connection.ExecuteScalarAsync<int>("PRAGMA user_version");
        Assert.Equal(3, v);
    }
}

internal static class InputExtensions
{
    public static ExpenseInput WithId(this ExpenseInput i, string id)
    {
        i.Id = id;
        return i;
    }
}

public class CustomerReportAndSettingsTests
{
    [Fact]
    public async Task Customer_list_has_name_phone_address_of_customers_only()
    {
        using var e = await TestEnv.CreateAsync();
        await e.Parties.CreateAsync(new PartyInput { Name = "علی", Mobile = "09121234567", Phone = "02122334455", Address = "تهران" }, PartySide.Sales);
        await e.Parties.CreateAsync(new PartyInput { Name = "بهروز", Mobile = "0935" }, PartySide.Sales);
        await e.Parties.CreateAsync(new PartyInput { Name = "عمده‌فروش", Mobile = "0900" }, PartySide.Purchase);

        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.CustomerList });
        Assert.Equal(2, t.Rows.Count);
        Assert.Equal(new[] { "نام", "موبایل", "تلفن ثابت", "آدرس" }, t.Columns.Select(c => c.Header));
        var ali = t.Rows.Single(r => (string)r.Values[0]! == "علی");
        Assert.Equal("09121234567", ali.Values[1]);          // text, leading zero kept for Excel
        Assert.Equal("۰۹۱۲۱۲۳۴۵۶۷", ali.Cells[1]);
        Assert.Equal("تهران", ali.Values[3]);
        Assert.DoesNotContain(t.Rows, r => (string)r.Values[0]! == "عمده‌فروش");
    }

    [Fact]
    public async Task Customer_list_can_be_exported_to_excel()
    {
        using var e = await TestEnv.CreateAsync();
        await e.Parties.CreateAsync(new PartyInput { Name = "علی", Mobile = "0912" }, PartySide.Sales);
        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.CustomerList });
        var path = Path.Combine(e.Root, "c.xlsx");
        new ExportService().ExportExcel(t, path);
        Assert.True(new FileInfo(path).Length > 200);
    }

    [Fact]
    public async Task Defaults_when_nothing_is_saved()
    {
        using var e = await TestEnv.CreateAsync();
        await e.Settings.LoadAsync();
        Assert.Equal("حساب‌یار", e.Settings.AppName);
        Assert.Equal("تومان", AppTerms.Currency);
        Assert.Equal(200_000_000, AppTerms.HighDebtThreshold);
        Assert.EndsWith("تومان", TextTools.FormatToman(5));
    }

    [Fact]
    public async Task Saved_texts_apply_everywhere_and_blank_means_default()
    {
        using var e = await TestEnv.CreateAsync();
        await e.Settings.SaveAsync(new Dictionary<string, string>
        {
            [SettingsService.KAppName] = "  فروشگاه من ",
            [SettingsService.KCurrency] = "ریال",
            [SettingsService.KCustomer] = "خریدار",
            [SettingsService.KCustomers] = "خریداران",
            [SettingsService.KThreshold] = "۵۰٬۰۰۰٬۰۰۰",
            [SettingsService.KPurchase] = ""
        });
        Assert.Equal("فروشگاه من", e.Settings.AppName);
        Assert.EndsWith("ریال", TextTools.FormatToman(5));
        Assert.Equal("خریدار", PartySide.Sales.PartyTitle());
        Assert.Equal("خریداران", PartySide.Sales.PartyTitlePlural());
        Assert.Equal("خرید", PartySide.Purchase.SideTitle()); // blank = default
        Assert.Equal(50_000_000, AppTerms.HighDebtThreshold);

        // survives a reload from the database (a new service instance)
        AppTerms.Reset();
        var again = new SettingsService(e.Db);
        await again.LoadAsync();
        Assert.Equal("فروشگاه من", again.AppName);
        Assert.Equal("ریال", AppTerms.Currency);

        await again.ResetAsync();
        Assert.Equal("حساب‌یار", again.AppName);
        Assert.Equal("تومان", AppTerms.Currency);
        Assert.Equal(200_000_000, AppTerms.HighDebtThreshold);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    public async Task Invalid_threshold_is_rejected(string value)
    {
        using var e = await TestEnv.CreateAsync();
        await Assert.ThrowsAsync<UserException>(() =>
            e.Settings.SaveAsync(new Dictionary<string, string> { [SettingsService.KThreshold] = value }));
        Assert.Equal(200_000_000, AppTerms.HighDebtThreshold);
    }

    [Fact]
    public async Task Subtitle_has_no_length_limit()
    {
        using var e = await TestEnv.CreateAsync();
        var longText = new string('ا', 5000);
        await e.Settings.SaveAsync(new Dictionary<string, string> { [SettingsService.KSubtitle] = longText });
        Assert.Equal(longText, e.Settings.Get(SettingsService.KSubtitle));
    }

    [Fact]
    public async Task Too_long_text_is_rejected_and_unknown_keys_ignored()
    {
        using var e = await TestEnv.CreateAsync();
        await Assert.ThrowsAsync<UserException>(() =>
            e.Settings.SaveAsync(new Dictionary<string, string> { [SettingsService.KAppName] = new string('ا', 200) }));
        await e.Settings.SaveAsync(new Dictionary<string, string> { ["DeviceId"] = "hacked", ["Nope"] = "x" });
        Assert.NotEqual("hacked", await e.Db.GetDeviceIdAsync());
    }

    [Fact]
    public async Task Settings_travel_with_a_restored_backup_but_not_with_a_merge()
    {
        using var a = await TestEnv.CreateAsync();
        await a.Settings.SaveAsync(new Dictionary<string, string> { [SettingsService.KAppName] = "نام الف" });
        var zip = Path.Combine(a.Root, "s.zip");
        await a.Backup.CreateAsync(zip);

        using var b = await TestEnv.CreateAsync();
        await b.Settings.SaveAsync(new Dictionary<string, string> { [SettingsService.KAppName] = "نام ب" });
        await b.Backup.MergeAsync(zip);
        await b.Settings.LoadAsync();
        Assert.Equal("نام ب", b.Settings.AppName);

        await b.Backup.RestoreAsync(zip);
        await b.Settings.LoadAsync();
        Assert.Equal("نام الف", b.Settings.AppName);
    }
}
