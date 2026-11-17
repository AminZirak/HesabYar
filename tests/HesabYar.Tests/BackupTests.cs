using System.IO.Compression;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;
using Xunit;

namespace HesabYar.Tests;

public class BackupTests
{
    private static async Task<(TestEnv Env, string PartyId)> Seeded()
    {
        var e = await TestEnv.CreateAsync();
        var p = await e.AddParty("عمده‌فروش");
        await e.AddDoc(DocKind.PurchaseInvoice, p, 1_000_000, new DateTime(2026, 1, 1), "فاکتور", e.MakeImage("a.jpg", "AAA"));
        await e.AddDoc(DocKind.Payment, p, 400_000, new DateTime(2026, 1, 5), null, e.MakeImage("b.jpg", "BBB"));
        return (e, p);
    }

    [Fact]
    public async Task Backup_is_a_valid_zip_with_manifest_database_and_images()
    {
        var (e, _) = await Seeded();
        using var _e = e;
        var zip = Path.Combine(e.Root, "out.zip");
        var m = await e.Backup.CreateAsync(zip);

        Assert.Equal(2, m.Attachments.Count);
        Assert.Equal(1, m.Counts["PurchaseInvoices"]);
        using var z = ZipFile.OpenRead(zip);
        var names = z.Entries.Select(x => x.FullName).ToList();
        Assert.Contains("manifest.json", names);
        Assert.Contains("database.db", names);
        Assert.Equal(2, names.Count(n => n.StartsWith("attachments/")));
        Assert.False(File.Exists(zip + ".part"));
    }

    [Fact]
    public async Task Restore_replaces_data_and_images()
    {
        var (a, _) = await Seeded();
        using var _a = a;
        var zip = Path.Combine(a.Root, "out.zip");
        await a.Backup.CreateAsync(zip);

        using var b = await TestEnv.CreateAsync();
        var other = await b.AddParty("چیز دیگر");
        await b.AddDoc(DocKind.PurchaseInvoice, other, 5, null, null, b.MakeImage());

        await b.Backup.RestoreAsync(zip);

        var list = await b.Parties.GetListAsync(PartySide.Purchase);
        Assert.Single(list);
        Assert.Equal("عمده‌فروش", list[0].Name);
        Assert.Equal(600_000, list[0].Balance.Amount);
        Assert.Equal(2, b.AttachmentFileCount());
        var docs = await b.Docs.ListAsync(DocKind.PurchaseInvoice, list[0].Id);
        var full = await b.Docs.GetAsync(DocKind.PurchaseInvoice, docs[0].Id);
        Assert.True(full!.Attachments[0].Exists);
        Assert.Equal("AAA", File.ReadAllText(full.Attachments[0].FullPath));
        Assert.True(Directory.GetFiles(b.Paths.AutoBackupDirectory, "before-restore-*.zip").Length == 1);
    }

    [Fact]
    public async Task Corrupt_or_foreign_files_are_rejected_and_current_data_untouched()
    {
        var (e, p) = await Seeded();
        using var _e = e;

        var garbage = Path.Combine(e.Root, "garbage.zip");
        File.WriteAllText(garbage, "not a zip");
        await Assert.ThrowsAsync<UserException>(() => e.Backup.RestoreAsync(garbage));

        var foreign = Path.Combine(e.Root, "foreign.zip");
        using (var fs = File.Create(foreign))
        using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            z.CreateEntry("hello.txt");
        await Assert.ThrowsAsync<UserException>(() => e.Backup.RestoreAsync(foreign));

        // tamper with the database inside a real backup → hash mismatch
        var zip = Path.Combine(e.Root, "ok.zip");
        await e.Backup.CreateAsync(zip);
        var tampered = Path.Combine(e.Root, "tampered.zip");
        File.Copy(zip, tampered);
        using (var z = ZipFile.Open(tampered, ZipArchiveMode.Update))
        {
            z.GetEntry("database.db")!.Delete();
            var ne = z.CreateEntry("database.db");
            using var w = new StreamWriter(ne.Open());
            w.Write("tampered");
        }
        await Assert.ThrowsAsync<UserException>(() => e.Backup.RestoreAsync(tampered));

        // data is intact
        Assert.Equal(600_000, (await e.Ledger.GetPartyBalanceAsync(p, PartySide.Purchase)).Amount);
        Assert.Equal(2, e.AttachmentFileCount());
        Assert.Empty(Directory.GetDirectories(e.Paths.TempDirectory)); // no leftovers
    }

    [Fact]
    public async Task Missing_image_in_backup_is_detected()
    {
        var (e, _) = await Seeded();
        using var _e = e;
        var zip = Path.Combine(e.Root, "ok.zip");
        await e.Backup.CreateAsync(zip);
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Update))
            z.Entries.First(x => x.FullName.StartsWith("attachments/")).Delete();
        await Assert.ThrowsAsync<UserException>(() => e.Backup.ExtractAndValidateAsync(zip));
    }

    // ---------------- merge ----------------

    /// <summary>Two devices that start from the same backup, then diverge.</summary>
    private static async Task<(TestEnv A, TestEnv B, string PartyId, string InvoiceId)> TwoDevices()
    {
        var (a, p) = await Seeded();
        var inv = (await a.Docs.ListAsync(DocKind.PurchaseInvoice, p))[0].Id;
        var zip = Path.Combine(a.Root, "base.zip");
        await a.Backup.CreateAsync(zip);
        var b = await TestEnv.CreateAsync();
        await b.Backup.RestoreAsync(zip);
        return (a, b, p, inv);
    }

    [Fact]
    public async Task Merge_of_identical_data_adds_nothing()
    {
        var (a, b, _, _) = await TwoDevices();
        using var _a = a; using var _b = b;
        var zip = Path.Combine(a.Root, "a.zip");
        await a.Backup.CreateAsync(zip);

        var r = await b.Backup.MergeAsync(zip);
        Assert.Equal(0, r.Added);
        Assert.Equal(0, r.Conflicts);
        Assert.True(r.Duplicates > 0);
        Assert.Equal(1, await b.CountAsync("PurchaseInvoices"));
        Assert.Equal(2, await b.CountAsync("Attachments"));
    }

    [Fact]
    public async Task Merge_adds_new_records_once_even_if_run_twice_and_keeps_images()
    {
        var (a, b, p, _) = await TwoDevices();
        using var _a = a; using var _b = b;

        // each device records different things independently
        await a.AddDoc(DocKind.PurchaseInvoice, p, 111, new DateTime(2026, 2, 1), "از A", a.MakeImage("x.jpg", "XXX"));
        await b.AddDoc(DocKind.PurchaseInvoice, p, 222, new DateTime(2026, 2, 2), "از B");
        var newParty = await a.AddParty("فقط در A");
        await a.AddDoc(DocKind.PurchaseInvoice, newParty, 5);

        var zip = Path.Combine(a.Root, "a.zip");
        await a.Backup.CreateAsync(zip);

        var r1 = await b.Backup.MergeAsync(zip);
        Assert.Equal(0, r1.Conflicts);
        Assert.True(r1.Added >= 5); // party, role, 2 invoices, 1 attachment

        Assert.Equal(4, await b.CountAsync("PurchaseInvoices")); // 1 base + 1 A + 1 B + 1 newParty
        Assert.Equal(2, await b.CountAsync("Parties"));
        Assert.Equal(3, await b.CountAsync("Attachments"));
        Assert.Equal(3, b.AttachmentFileCount());
        var merged = (await b.Docs.ListAsync(DocKind.PurchaseInvoice, p)).First(d => d.Description == "از A");
        var full = await b.Docs.GetAsync(DocKind.PurchaseInvoice, merged.Id);
        Assert.Equal("XXX", File.ReadAllText(full!.Attachments[0].FullPath));

        // running the same merge again must not duplicate anything
        var r2 = await b.Backup.MergeAsync(zip);
        Assert.Equal(0, r2.Added);
        Assert.Equal(4, await b.CountAsync("PurchaseInvoices"));
        Assert.Equal(3, await b.CountAsync("Attachments"));

        // balances are right on the merged device: 1,000,000 + 111 + 222 - 400,000
        Assert.Equal(600_333, (await b.Ledger.GetPartyBalanceAsync(p, PartySide.Purchase)).Amount);
    }

    [Fact]
    public async Task Edit_on_one_device_only_is_taken_over()
    {
        var (a, b, p, inv) = await TwoDevices();
        using var _a = a; using var _b = b;
        await a.Docs.SaveAsync(new DocumentInput { Id = inv, Kind = DocKind.PurchaseInvoice, PartyId = p, Amount = 777, Date = new DateTime(2026, 1, 1) });
        var zip = Path.Combine(a.Root, "a.zip");
        await a.Backup.CreateAsync(zip);

        var r = await b.Backup.MergeAsync(zip);
        Assert.Equal(1, r.Updated);
        Assert.Equal(0, r.Conflicts);
        Assert.Equal(777, (await b.Docs.GetAsync(DocKind.PurchaseInvoice, inv))!.Amount);
    }

    [Fact]
    public async Task Edit_on_both_devices_becomes_a_conflict_and_nothing_is_overwritten()
    {
        var (a, b, p, inv) = await TwoDevices();
        using var _a = a; using var _b = b;
        await a.Docs.SaveAsync(new DocumentInput { Id = inv, Kind = DocKind.PurchaseInvoice, PartyId = p, Amount = 777, Date = new DateTime(2026, 1, 1) });
        await b.Docs.SaveAsync(new DocumentInput { Id = inv, Kind = DocKind.PurchaseInvoice, PartyId = p, Amount = 888, Date = new DateTime(2026, 1, 1) });
        var zip = Path.Combine(a.Root, "a.zip");
        await a.Backup.CreateAsync(zip);

        var r = await b.Backup.MergeAsync(zip);
        Assert.Equal(1, r.Conflicts);
        Assert.Equal(888, (await b.Docs.GetAsync(DocKind.PurchaseInvoice, inv))!.Amount); // local kept
        Assert.Equal(1, await b.Conflicts.CountAsync());
        var items = await b.Conflicts.ListAsync();
        Assert.Single(items);

        // merging again does not stack a second conflict for the same record
        await b.Backup.MergeAsync(zip);
        Assert.Equal(1, await b.Conflicts.CountAsync());

        // user picks the other device's version
        await b.Conflicts.ResolveAsync(items[0].Id, useIncoming: true);
        Assert.Equal(777, (await b.Docs.GetAsync(DocKind.PurchaseInvoice, inv))!.Amount);
        Assert.Equal(0, await b.Conflicts.CountAsync());
    }

    [Fact]
    public async Task Resolving_a_conflict_with_keep_local_changes_nothing()
    {
        var (a, b, p, inv) = await TwoDevices();
        using var _a = a; using var _b = b;
        await a.Docs.SaveAsync(new DocumentInput { Id = inv, Kind = DocKind.PurchaseInvoice, PartyId = p, Amount = 777, Date = new DateTime(2026, 1, 1) });
        await b.Docs.SaveAsync(new DocumentInput { Id = inv, Kind = DocKind.PurchaseInvoice, PartyId = p, Amount = 888, Date = new DateTime(2026, 1, 1) });
        var zip = Path.Combine(a.Root, "a.zip");
        await a.Backup.CreateAsync(zip);
        await b.Backup.MergeAsync(zip);
        var items = await b.Conflicts.ListAsync();
        await b.Conflicts.ResolveAsync(items[0].Id, useIncoming: false);
        Assert.Equal(888, (await b.Docs.GetAsync(DocKind.PurchaseInvoice, inv))!.Amount);
        Assert.Equal(0, await b.Conflicts.CountAsync());
    }

    [Fact]
    public async Task Deletion_on_one_device_is_not_resurrected_and_is_propagated_when_untouched()
    {
        var (a, b, p, inv) = await TwoDevices();
        using var _a = a; using var _b = b;
        await a.Docs.DeleteAsync(DocKind.PurchaseInvoice, inv); // A deletes (revision 2, IsDeleted)
        var zip = Path.Combine(a.Root, "a.zip");
        await a.Backup.CreateAsync(zip);

        var r = await b.Backup.MergeAsync(zip);
        Assert.Equal(0, r.Conflicts);
        Assert.Null(await b.Docs.GetAsync(DocKind.PurchaseInvoice, inv));
    }

    [Fact]
    public async Task Failed_merge_changes_nothing()
    {
        var (a, _) = await Seeded();
        using var _a = a;
        var garbage = Path.Combine(a.Root, "g.zip");
        File.WriteAllText(garbage, "nope");
        var before = await a.CountAsync("PurchaseInvoices");
        await Assert.ThrowsAsync<UserException>(() => a.Backup.MergeAsync(garbage));
        Assert.Equal(before, await a.CountAsync("PurchaseInvoices"));
    }
}
