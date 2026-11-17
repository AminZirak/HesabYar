using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;
using Xunit;

namespace HesabYar.Tests;

public class DocumentTests
{
    [Theory]
    [InlineData(DocKind.PurchaseInvoice, PartySide.Purchase)]
    [InlineData(DocKind.Payment, PartySide.Purchase)]
    [InlineData(DocKind.SalesInvoice, PartySide.Sales)]
    [InlineData(DocKind.Receipt, PartySide.Sales)]
    public async Task Create_read_edit_delete_each_kind(DocKind kind, PartySide side)
    {
        using var e = await TestEnv.CreateAsync();
        var party = await e.AddParty("طرف حساب", side);
        var id = await e.AddDoc(kind, party, 123_000, new DateTime(2026, 3, 1), "توضیح");

        var d = await e.Docs.GetAsync(kind, id);
        Assert.NotNull(d);
        Assert.Equal(123_000, d!.Amount);
        Assert.Equal("توضیح", d.Description);
        Assert.Equal("طرف حساب", d.PartyName);
        Assert.Equal(new DateTime(2026, 3, 1), d.Date);

        await e.Docs.SaveAsync(new DocumentInput { Id = id, Kind = kind, PartyId = party, Amount = 99, Date = new DateTime(2026, 4, 1) });
        d = await e.Docs.GetAsync(kind, id);
        Assert.Equal(99, d!.Amount);
        Assert.Null(d.Description);
        Assert.True(d.UpdatedAt >= d.CreatedAt);

        await e.Docs.DeleteAsync(kind, id);
        Assert.Null(await e.Docs.GetAsync(kind, id));
        Assert.Empty(await e.Docs.ListAsync(kind, party));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Non_positive_amount_is_rejected(long amount)
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        await Assert.ThrowsAsync<UserException>(() => e.AddDoc(DocKind.PurchaseInvoice, p, amount));
        Assert.Equal(0, await e.CountAsync("PurchaseInvoices"));
    }

    [Fact]
    public async Task Invalid_date_party_or_side_is_rejected()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x", PartySide.Purchase);
        await Assert.ThrowsAsync<UserException>(() => e.AddDoc(DocKind.PurchaseInvoice, p, 10, new DateTime(1800, 1, 1)));
        await Assert.ThrowsAsync<UserException>(() => e.AddDoc(DocKind.PurchaseInvoice, "", 10));
        await Assert.ThrowsAsync<UserException>(() => e.AddDoc(DocKind.PurchaseInvoice, Guid.NewGuid().ToString(), 10));
        // a wholesaler is not a customer: sales documents need the customer role
        await Assert.ThrowsAsync<UserException>(() => e.AddDoc(DocKind.SalesInvoice, p, 10));
    }

    [Fact]
    public async Task Filter_by_range_search_and_sort()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        await e.AddDoc(DocKind.PurchaseInvoice, p, 1_000, new DateTime(2026, 1, 10), "اول");
        await e.AddDoc(DocKind.PurchaseInvoice, p, 2_500_000, new DateTime(2026, 2, 10), "دوم");
        await e.AddDoc(DocKind.PurchaseInvoice, p, 3_000, new DateTime(2026, 3, 10), "سوم");

        var newest = await e.Docs.ListAsync(DocKind.PurchaseInvoice, p);
        Assert.Equal(new[] { 3_000L, 2_500_000L, 1_000L }, newest.Select(d => d.Amount));
        var oldest = await e.Docs.ListAsync(DocKind.PurchaseInvoice, p, new DocumentFilter { NewestFirst = false });
        Assert.Equal(new[] { 1_000L, 2_500_000L, 3_000L }, oldest.Select(d => d.Amount));

        var range = await e.Docs.ListAsync(DocKind.PurchaseInvoice, p,
            new DocumentFilter { From = new DateTime(2026, 2, 10), To = new DateTime(2026, 3, 10) });
        Assert.Equal(2, range.Count);

        // by amount, typed with Persian digits and separators
        var byAmount = await e.Docs.ListAsync(DocKind.PurchaseInvoice, p, new DocumentFilter { Search = "۲٬۵۰۰" });
        Assert.Single(byAmount);
        // by Jalali date text
        var jalali = e.Dates.ToJalaliAscii(new DateTime(2026, 1, 10));
        var byDate = await e.Docs.ListAsync(DocKind.PurchaseInvoice, p, new DocumentFilter { Search = TextTools.ToPersianDigits(jalali) });
        Assert.Single(byDate);
        // by description
        Assert.Single(await e.Docs.ListAsync(DocKind.PurchaseInvoice, p, new DocumentFilter { Search = "سوم" }));
    }

    [Fact]
    public async Task Attachments_are_copied_listed_added_and_removed()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        var id = await e.AddDoc(DocKind.PurchaseInvoice, p, 100, null, null, e.MakeImage("1.jpg"), e.MakeImage("2.png"));

        var d = await e.Docs.GetAsync(DocKind.PurchaseInvoice, id);
        Assert.Equal(2, d!.Attachments.Count);
        Assert.All(d.Attachments, a => Assert.True(a.Exists));
        Assert.Equal(2, e.AttachmentFileCount());
        Assert.Equal(2, (await e.Docs.ListAsync(DocKind.PurchaseInvoice, p))[0].AttachmentCount);

        // edit: remove one, add one
        var removeId = d.Attachments[0].Id;
        var removedPath = d.Attachments[0].FullPath;
        await e.Docs.SaveAsync(new DocumentInput
        {
            Id = id, Kind = DocKind.PurchaseInvoice, PartyId = p, Amount = 100, Date = new DateTime(2026, 1, 1),
            RemovedAttachmentIds = { removeId },
            NewFiles = { new NewAttachment { SourcePath = e.MakeImage("3.jpg") } }
        });
        d = await e.Docs.GetAsync(DocKind.PurchaseInvoice, id);
        Assert.Equal(2, d!.Attachments.Count);
        Assert.DoesNotContain(d.Attachments, a => a.Id == removeId);
        Assert.False(File.Exists(removedPath));
        Assert.Equal(2, e.AttachmentFileCount());
    }

    [Fact]
    public async Task Deleting_a_document_removes_its_image_files()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        var id = await e.AddDoc(DocKind.PurchaseInvoice, p, 100, null, null, e.MakeImage());
        Assert.Equal(1, e.AttachmentFileCount());
        await e.Docs.DeleteAsync(DocKind.PurchaseInvoice, id);
        Assert.Equal(0, e.AttachmentFileCount());
        Assert.Equal(0, await e.CountAsync("Attachments"));
    }

    [Fact]
    public async Task Bad_attachment_rejects_whole_save_and_leaves_no_trace()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        var good = e.MakeImage("ok.jpg");
        var notImage = Path.Combine(e.Root, "doc.exe");
        File.WriteAllText(notImage, "x");

        await Assert.ThrowsAsync<UserException>(() => e.AddDoc(DocKind.PurchaseInvoice, p, 100, null, null, good, notImage));
        Assert.Equal(0, await e.CountAsync("PurchaseInvoices"));
        Assert.Equal(0, e.AttachmentFileCount());

        await Assert.ThrowsAsync<UserException>(() =>
            e.AddDoc(DocKind.PurchaseInvoice, p, 100, null, null, Path.Combine(e.Root, "missing.jpg")));
        Assert.Equal(0, e.AttachmentFileCount());
    }

    [Fact]
    public async Task Payments_are_independent_of_invoices()
    {
        using var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("x");
        await e.AddDoc(DocKind.Payment, p, 700); // payment before any invoice
        var bal = await e.Ledger.GetPartyBalanceAsync(p, PartySide.Purchase);
        Assert.Equal(-700, bal.Signed);
        Assert.Equal(BalanceStatus.OwedToUs, bal.Status);
    }
}
