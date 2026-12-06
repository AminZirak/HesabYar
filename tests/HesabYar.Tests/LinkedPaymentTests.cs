using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;
using Xunit;

namespace HesabYar.Tests;

public class LinkedPaymentTests
{
    private static async Task<(TestEnv E, string Customer, string Wholesaler, string Wholesaler2)> SetupAsync()
    {
        var e = await TestEnv.CreateAsync();
        var c = await e.AddParty("مشتری الف", PartySide.Sales);
        var w = await e.AddParty("عمده‌فروش یک", PartySide.Purchase);
        var w2 = await e.AddParty("عمده‌فروش دو", PartySide.Purchase);
        await e.AddDoc(DocKind.SalesInvoice, c, 1000);
        await e.AddDoc(DocKind.PurchaseInvoice, w, 800);
        return (e, c, w, w2);
    }

    private static Task<string> SaveReceipt(TestEnv e, string customer, long amount, string? wholesaler,
        string? id = null, DateTime? date = null, string? desc = null, params string[] files) =>
        e.Docs.SaveAsync(new DocumentInput
        {
            Id = id, Kind = DocKind.Receipt, PartyId = customer, Amount = amount,
            Date = date ?? new DateTime(2026, 3, 1), Description = desc, LinkedPartyId = wholesaler,
            NewFiles = files.Select(f => new NewAttachment { SourcePath = f }).ToList()
        });

    [Fact]
    public async Task One_save_updates_both_accounts()
    {
        var (e, c, w, _) = await SetupAsync();
        using var _ = e;
        await SaveReceipt(e, c, 300, w);

        Assert.Equal(1, await e.CountAsync("Receipts"));
        Assert.Equal(1, await e.CountAsync("Payments"));
        var cust = await e.Ledger.GetPartyBalanceAsync(c, PartySide.Sales);
        var whole = await e.Ledger.GetPartyBalanceAsync(w, PartySide.Purchase);
        Assert.Equal(700, cust.Amount);   // customer still owes 700
        Assert.Equal(BalanceStatus.OwedToUs, cust.Status);
        Assert.Equal(500, whole.Amount);  // we still owe the wholesaler 500
        Assert.Equal(BalanceStatus.WeOwe, whole.Status);
    }

    [Fact]
    public async Task Unlinked_receipt_does_not_touch_wholesalers()
    {
        var (e, c, _, _) = await SetupAsync();
        using var _ = e;
        await SaveReceipt(e, c, 300, null);
        Assert.Equal(0, await e.CountAsync("Payments"));
    }

    [Fact]
    public async Task Both_documents_know_each_other_and_mirror_has_auto_text()
    {
        var (e, c, w, _) = await SetupAsync();
        using var _ = e;
        var rid = await SaveReceipt(e, c, 300, w, desc: "کارت‌به‌کارت");
        var r = (await e.Docs.GetAsync(DocKind.Receipt, rid))!;
        Assert.True(r.IsLinked);
        Assert.False(r.IsMirror);
        Assert.Equal(w, r.CounterpartyId);
        Assert.Equal("عمده‌فروش یک", r.CounterpartyName);

        var pay = (await e.Docs.ListAsync(DocKind.Payment, w)).Single();
        Assert.True(pay.IsMirror);
        Assert.Equal(c, pay.CounterpartyId);
        Assert.Equal(rid, pay.PartnerDocId);
        Assert.Contains("مشتری الف", pay.Description);
        Assert.Contains("کارت‌به‌کارت", pay.Description);
        var rl = (await e.Docs.ListAsync(DocKind.Receipt, c)).Single();
        Assert.Equal("عمده‌فروش یک", rl.CounterpartyName);
    }

    [Fact]
    public async Task Editing_the_receipt_updates_the_mirror()
    {
        var (e, c, w, w2) = await SetupAsync();
        using var _ = e;
        var rid = await SaveReceipt(e, c, 300, w);
        await SaveReceipt(e, c, 450, w2, id: rid, date: new DateTime(2026, 4, 1));

        Assert.Equal(1, await e.CountAsync("Payments"));
        Assert.Empty(await e.Docs.ListAsync(DocKind.Payment, w));
        var p = (await e.Docs.ListAsync(DocKind.Payment, w2)).Single();
        Assert.Equal(450, p.Amount);
        Assert.Equal(new DateTime(2026, 4, 1), p.Date);
        Assert.Equal(4, p.Date.Month);
        Assert.Equal(BalanceStatus.WeOwe, (await e.Ledger.GetPartyBalanceAsync(w, PartySide.Purchase)).Status);
        Assert.Equal(800, (await e.Ledger.GetPartyBalanceAsync(w, PartySide.Purchase)).Amount);
    }

    [Fact]
    public async Task Unticking_the_link_removes_the_mirror_and_ticking_later_adds_it()
    {
        var (e, c, w, _) = await SetupAsync();
        using var _ = e;
        var rid = await SaveReceipt(e, c, 300, w);
        await SaveReceipt(e, c, 300, null, id: rid);
        Assert.Equal(0, await e.CountAsync("Payments"));
        Assert.False((await e.Docs.GetAsync(DocKind.Receipt, rid))!.IsLinked);
        Assert.Equal(1, await e.CountAsync("Receipts"));

        await SaveReceipt(e, c, 300, w, id: rid);
        Assert.Equal(1, await e.CountAsync("Payments"));
        Assert.True((await e.Docs.GetAsync(DocKind.Receipt, rid))!.IsLinked);
    }

    [Fact]
    public async Task Mirror_payment_cannot_be_edited_directly()
    {
        var (e, c, w, _) = await SetupAsync();
        using var _ = e;
        await SaveReceipt(e, c, 300, w);
        var pay = (await e.Docs.ListAsync(DocKind.Payment, w)).Single();
        await Assert.ThrowsAsync<UserException>(() => e.Docs.SaveAsync(new DocumentInput
        {
            Id = pay.Id, Kind = DocKind.Payment, PartyId = w, Amount = 1, Date = new DateTime(2026, 3, 1)
        }));
        Assert.Equal(300, (await e.Docs.GetAsync(DocKind.Payment, pay.Id))!.Amount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deleting_either_side_deletes_both(bool deleteReceipt)
    {
        var (e, c, w, _) = await SetupAsync();
        using var _ = e;
        var rid = await SaveReceipt(e, c, 300, w);
        var pid = (await e.Docs.ListAsync(DocKind.Payment, w)).Single().Id;
        if (deleteReceipt) await e.Docs.DeleteAsync(DocKind.Receipt, rid);
        else await e.Docs.DeleteAsync(DocKind.Payment, pid);
        Assert.Equal(0, await e.CountAsync("Receipts"));
        Assert.Equal(0, await e.CountAsync("Payments"));
        Assert.Equal(1000, (await e.Ledger.GetPartyBalanceAsync(c, PartySide.Sales)).Amount);
        Assert.Equal(800, (await e.Ledger.GetPartyBalanceAsync(w, PartySide.Purchase)).Amount);
    }

    [Fact]
    public async Task Receipt_image_is_stored_once_and_shown_on_both_and_removed_with_the_pair()
    {
        var (e, c, w, _) = await SetupAsync();
        using var _ = e;
        var rid = await SaveReceipt(e, c, 300, w, files: e.MakeImage());
        Assert.Equal(1, e.AttachmentFileCount());
        Assert.Equal(1, await e.CountAsync("Attachments"));

        var pay = (await e.Docs.ListAsync(DocKind.Payment, w)).Single();
        Assert.Equal(1, pay.AttachmentCount);
        var detail = (await e.Docs.GetAsync(DocKind.Payment, pay.Id))!;
        Assert.Single(detail.Attachments);
        Assert.True(detail.Attachments[0].Exists);

        await e.Docs.DeleteAsync(DocKind.Payment, pay.Id);
        Assert.Equal(0, e.AttachmentFileCount());
        Assert.Equal(0, await e.CountAsync("Attachments"));
        Assert.Null(await e.Docs.GetAsync(DocKind.Receipt, rid));
    }

    [Fact]
    public async Task Invalid_wholesalers_are_rejected_and_nothing_is_saved()
    {
        var (e, c, w, _) = await SetupAsync();
        using var _ = e;
        var other = await e.AddParty("فقط مشتری", PartySide.Sales);
        await Assert.ThrowsAsync<UserException>(() => SaveReceipt(e, c, 100, other));   // not a wholesaler
        await Assert.ThrowsAsync<UserException>(() => SaveReceipt(e, c, 100, "nope"));  // unknown
        Assert.Equal(0, await e.CountAsync("Receipts"));
        Assert.Equal(0, await e.CountAsync("Payments"));
    }

    [Fact]
    public async Task Linked_payments_report_lists_pairs_with_per_wholesaler_totals()
    {
        var (e, c, w, w2) = await SetupAsync();
        using var _ = e;
        await SaveReceipt(e, c, 300, w, date: new DateTime(2026, 3, 1));
        await SaveReceipt(e, c, 200, w, date: new DateTime(2026, 3, 5));
        await SaveReceipt(e, c, 50, w2, date: new DateTime(2026, 5, 1));
        await SaveReceipt(e, c, 999, null);

        var t = await e.Reports.BuildAsync(new ReportRequest { Type = ReportType.LinkedPayments });
        Assert.Equal(3, t.Rows.Count);
        Assert.Contains(t.Summary, s => s.Label == "مجموع واریزها" && s.Value == TextTools.FormatToman(550));
        Assert.Contains(t.Summary, s => s.Label == "جمع واریز به عمده‌فروش یک" && s.Value == TextTools.FormatToman(500));

        var ranged = await e.Reports.BuildAsync(new ReportRequest
        {
            Type = ReportType.LinkedPayments, From = new DateTime(2026, 4, 1), To = new DateTime(2026, 12, 1)
        });
        Assert.Single(ranged.Rows);
    }

    [Fact]
    public async Task Linked_pair_survives_backup_merge_and_restore()
    {
        var (a, c, w, _) = await SetupAsync();
        using var _ = a;
        await SaveReceipt(a, c, 300, w);
        var zip = Path.Combine(a.Root, "l.zip");
        await a.Backup.CreateAsync(zip);

        using var b = await TestEnv.CreateAsync();
        await b.Backup.MergeAsync(zip);
        Assert.Equal(1, await b.CountAsync("Receipts"));
        Assert.Equal(1, await b.CountAsync("Payments"));
        var pay = (await b.Docs.ListAsync(DocKind.Payment, w)).Single();
        Assert.True(pay.IsMirror);                      // link is intact after the merge

        using var d = await TestEnv.CreateAsync();
        await d.Backup.RestoreAsync(zip);
        Assert.True((await d.Docs.ListAsync(DocKind.Payment, w)).Single().IsMirror);
    }
}

public class PurgePartyTests
{
    [Fact]
    public async Task Purge_removes_person_everywhere_including_pictures()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("هر دو نقش", PartySide.Purchase);
        await e.Parties.AddRoleAsync(p, PartySide.Sales);
        var other = await e.AddParty("دیگری", PartySide.Purchase);
        await e.AddDoc(DocKind.PurchaseInvoice, p, 100);
        await e.AddDoc(DocKind.SalesInvoice, p, 200);
        await e.AddDoc(DocKind.Payment, p, 10);
        await e.Docs.SaveAsync(new DocumentInput
        {
            Kind = DocKind.Receipt, PartyId = p, Amount = 20, Date = new DateTime(2026, 3, 1),
            NewFiles = new() { new NewAttachment { SourcePath = e.MakeImage() } }
        });
        await e.AddDoc(DocKind.PurchaseInvoice, other, 999);

        var pre = await e.Docs.GetPurgePreviewAsync(p);
        Assert.Equal(2, pre.InvoiceCount);
        Assert.Equal(2, pre.PaymentCount);
        Assert.Equal(1, pre.AttachmentCount);
        Assert.Equal(0, pre.LinkedOtherCount);

        await e.Docs.PurgePartyAsync(p);
        Assert.Equal(0, e.AttachmentFileCount());
        Assert.Equal(1, await e.CountAsync("PurchaseInvoices"));   // only the other person's
        Assert.Equal(0, await e.CountAsync("SalesInvoices"));
        Assert.Equal(0, await e.CountAsync("Payments"));
        Assert.Equal(0, await e.CountAsync("Receipts"));
        Assert.Equal(1, await e.CountAsync("Parties"));
        Assert.Empty((await e.Parties.GetListAsync(PartySide.Purchase, null, true)).Where(x => x.Id == p));
        Assert.Empty(await e.Parties.GetListAsync(PartySide.Sales, null, true));
        await Assert.ThrowsAsync<UserException>(() => e.Docs.PurgePartyAsync(p));
    }

    [Fact]
    public async Task Purging_a_customer_also_removes_the_mirror_payment_in_the_wholesaler_account()
    {
        using var e = await TestEnv.CreateAsync();
        var c = await e.AddParty("مشتری", PartySide.Sales);
        var w = await e.AddParty("عمده‌فروش", PartySide.Purchase);
        await e.AddDoc(DocKind.PurchaseInvoice, w, 800);
        await e.Docs.SaveAsync(new DocumentInput
        {
            Kind = DocKind.Receipt, PartyId = c, Amount = 300, Date = new DateTime(2026, 3, 1), LinkedPartyId = w
        });
        Assert.Equal(500, (await e.Ledger.GetPartyBalanceAsync(w, PartySide.Purchase)).Amount);

        var pre = await e.Docs.GetPurgePreviewAsync(c);
        Assert.Equal(1, pre.LinkedOtherCount);
        Assert.Contains("عمده‌فروش", pre.LinkedOtherNames);

        await e.Docs.PurgePartyAsync(c);
        Assert.Equal(0, await e.CountAsync("Payments"));
        Assert.Equal(800, (await e.Ledger.GetPartyBalanceAsync(w, PartySide.Purchase)).Amount);
        Assert.Equal(1, await e.CountAsync("Parties"));
    }
}
