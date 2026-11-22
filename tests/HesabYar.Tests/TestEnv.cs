using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;

namespace HesabYar.Tests;

/// <summary>A fresh, isolated "device": its own temp folder, database and services.</summary>
public sealed class TestEnv : IDisposable
{
    public string Root { get; }
    public AppPaths Paths { get; }
    public Database Db { get; }
    public JalaliDateService Dates { get; } = new();
    public LedgerService Ledger { get; }
    public PartyService Parties { get; }
    public DocumentService Docs { get; }
    public ReportService Reports { get; }
    public BackupService Backup { get; }
    public ConflictService Conflicts { get; }
    public ExpenseService Expenses { get; }
    public SettingsService Settings { get; }

    private TestEnv()
    {
        Root = Path.Combine(Path.GetTempPath(), "hesabyar-test-" + Guid.NewGuid().ToString("N"));
        Paths = new AppPaths(Root);
        Db = new Database(Paths);
        Ledger = new LedgerService(Db);
        Parties = new PartyService(Db, Ledger);
        Docs = new DocumentService(Db, Dates);
        Reports = new ReportService(Db, Ledger, Parties, Dates);
        Backup = new BackupService(Db, Paths);
        Conflicts = new ConflictService(Db, Dates);
        Expenses = new ExpenseService(Db, Dates);
        Settings = new SettingsService(Db);
        AppTerms.Reset();
    }

    public static async Task<TestEnv> CreateAsync()
    {
        var e = new TestEnv();
        await e.Db.InitializeAsync();
        return e;
    }

    public Task<string> AddParty(string name, PartySide side = PartySide.Purchase) =>
        Parties.CreateAsync(new PartyInput { Name = name }, side);

    public Task<string> AddDoc(DocKind kind, string partyId, long amount, DateTime? date = null,
        string? description = null, params string[] files) =>
        Docs.SaveAsync(new DocumentInput
        {
            Kind = kind, PartyId = partyId, Amount = amount,
            Date = date ?? new DateTime(2026, 1, 1), Description = description,
            NewFiles = files.Select(f => new NewAttachment { SourcePath = f }).ToList()
        });

    /// <summary>Creates a small fake .jpg file (content is irrelevant for the app).</summary>
    public string MakeImage(string name = "a.jpg", string content = "img")
    {
        var dir = Path.Combine(Root, "src-images");
        Directory.CreateDirectory(dir);
        var p = Path.Combine(dir, Guid.NewGuid().ToString("N") + "-" + name);
        File.WriteAllText(p, content);
        return p;
    }

    public int AttachmentFileCount() => Directory.GetFiles(Paths.AttachmentsDirectory).Length;

    public async Task<int> CountAsync(string table, bool includeDeleted = false) =>
        await Db.Connection.ExecuteScalarAsync<int>(
            $"SELECT COUNT(*) FROM {table}" + (includeDeleted ? "" : " WHERE IsDeleted = 0"));

    public void Dispose()
    {
        try { Db.CloseAsync().GetAwaiter().GetResult(); } catch { }
        try { Directory.Delete(Root, true); } catch { }
    }
}
