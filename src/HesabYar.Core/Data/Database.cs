using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using SQLite;

namespace HesabYar.Core.Data;

/// <summary>Owns the single async SQLite connection and applies schema migrations.</summary>
public sealed class Database
{
    static Database()
    {
        SQLitePCL.Batteries_V2.Init();
    }

    private readonly IAppPaths _paths;
    private SQLiteAsyncConnection? _conn;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    public Database(IAppPaths paths)
    {
        _paths = paths;
    }

    public IAppPaths Paths => _paths;

    public SQLiteAsyncConnection Connection =>
        _conn ?? throw new InvalidOperationException("پایگاه داده باز نیست.");

    public static SQLiteAsyncConnection OpenAsyncConnection(string path) =>
        new(path, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create, storeDateTimeAsTicks: false);

    public static SQLiteConnection OpenSyncConnection(string path, bool readOnly) =>
        new(path, readOnly ? SQLiteOpenFlags.ReadOnly : SQLiteOpenFlags.ReadWrite, storeDateTimeAsTicks: false);

    /// <summary>Opens the database and applies migrations. Safe to call repeatedly and concurrently.</summary>
    public async Task InitializeAsync()
    {
        if (_conn != null) return;
        await _initLock.WaitAsync();
        try
        {
            if (_conn != null) return;
            _paths.EnsureDirectories();

            var conn = OpenAsyncConnection(_paths.DatabasePath);
            await conn.ExecuteAsync("PRAGMA foreign_keys = ON");
            await conn.RunInTransactionAsync(c => Migrator.Migrate(c));

            var deviceId = await conn.FindAsync<AppSetting>(SettingKeys.DeviceId);
            if (deviceId == null)
            {
                await conn.InsertAsync(new AppSetting { Key = SettingKeys.DeviceId, Value = Guid.NewGuid().ToString("D") });
            }
            _conn = conn;
        }
        finally
        {
            _initLock.Release();
        }
    }

    /// <summary>Closes the connection so the database file can be replaced (restore).</summary>
    public async Task CloseAsync()
    {
        if (_conn == null) return;
        var c = _conn;
        _conn = null;
        await c.CloseAsync();
    }

    public async Task<string> GetDeviceIdAsync()
    {
        var s = await Connection.FindAsync<AppSetting>(SettingKeys.DeviceId);
        return s?.Value ?? "";
    }
}

public static class SettingKeys
{
    public const string DeviceId = "DeviceId";
}

/// <summary>Versioned schema (PRAGMA user_version). Add a new "if (v &lt; N)" block to upgrade.</summary>
public static class Migrator
{
    public const int CurrentVersion = 3;

    public static void Migrate(SQLiteConnection c)
    {
        var v = c.ExecuteScalar<int>("PRAGMA user_version");
        if (v > CurrentVersion)
            throw new UserException("این پایگاه داده با نسخه جدیدتری از برنامه ساخته شده است. لطفاً برنامه را به‌روزرسانی کنید.");

        if (v < 1)
        {
            foreach (var sql in SchemaV1.Statements)
                c.Execute(sql);
            c.Execute("PRAGMA user_version = 1");
        }

        if (v < 2)
        {
            foreach (var sql in SchemaV2.Statements)
                c.Execute(sql);
            c.Execute("PRAGMA user_version = 2");
        }

        if (v < 3)
        {
            foreach (var sql in SchemaV3.Statements)
                c.Execute(sql);
            c.Execute("PRAGMA user_version = 3");
        }
    }

    public static int GetVersion(SQLiteConnection c) => c.ExecuteScalar<int>("PRAGMA user_version");
}

internal static class SchemaV3
{
    public static readonly string[] Statements =
    [
        "ALTER TABLE PurchaseInvoices ADD COLUMN LinkId TEXT",
        "ALTER TABLE SalesInvoices ADD COLUMN LinkId TEXT",
        "ALTER TABLE Payments ADD COLUMN LinkId TEXT",
        "ALTER TABLE Receipts ADD COLUMN LinkId TEXT",
        "CREATE INDEX IF NOT EXISTS IX_Payments_LinkId ON Payments(LinkId)",
        "CREATE INDEX IF NOT EXISTS IX_Receipts_LinkId ON Receipts(LinkId)"
    ];
}

internal static class SchemaV2
{
    public static readonly string[] Statements =
    [
        """
        CREATE TABLE IF NOT EXISTS Expenses (
            Id TEXT PRIMARY KEY NOT NULL,
            IsDeleted INTEGER NOT NULL DEFAULT 0,
            Revision INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL,
            UpdatedAt TEXT NOT NULL,
            Title TEXT NOT NULL CHECK (length(trim(Title)) > 0),
            Amount INTEGER NOT NULL CHECK (Amount > 0),
            Date TEXT NOT NULL,
            Notes TEXT
        )
        """,
        "CREATE INDEX IF NOT EXISTS IX_Expenses_Date ON Expenses(Date)"
    ];
}

internal static class SchemaV1
{
    private const string Common = """
        Id TEXT PRIMARY KEY NOT NULL,
        IsDeleted INTEGER NOT NULL DEFAULT 0,
        Revision INTEGER NOT NULL DEFAULT 1,
        CreatedAt TEXT NOT NULL,
        UpdatedAt TEXT NOT NULL
        """;

    private static string DocTable(string name, string idxPrefix) => $"""
        CREATE TABLE {name} (
            {Common},
            PartyId TEXT NOT NULL REFERENCES Parties(Id),
            Date TEXT NOT NULL,
            Amount INTEGER NOT NULL CHECK (Amount > 0),
            Description TEXT
        )
        """;

    public static readonly string[] Statements =
    [
        $"""
        CREATE TABLE Parties (
            {Common},
            Name TEXT NOT NULL CHECK (length(trim(Name)) > 0),
            Mobile TEXT,
            Phone TEXT,
            Address TEXT,
            NationalId TEXT,
            Notes TEXT
        )
        """,
        "CREATE INDEX IX_Parties_Name ON Parties(Name)",

        $"""
        CREATE TABLE PartyRoles (
            {Common},
            PartyId TEXT NOT NULL REFERENCES Parties(Id),
            Role INTEGER NOT NULL CHECK (Role IN (1, 2)),
            IsActive INTEGER NOT NULL DEFAULT 1
        )
        """,
        "CREATE UNIQUE INDEX UX_PartyRoles_PartyRole ON PartyRoles(PartyId, Role)",
        "CREATE INDEX IX_PartyRoles_Role ON PartyRoles(Role)",

        DocTable("PurchaseInvoices", "PI"),
        "CREATE INDEX IX_PurchaseInvoices_PartyDate ON PurchaseInvoices(PartyId, Date)",
        "CREATE INDEX IX_PurchaseInvoices_Date ON PurchaseInvoices(Date)",
        "CREATE INDEX IX_PurchaseInvoices_Amount ON PurchaseInvoices(Amount)",

        DocTable("SalesInvoices", "SI"),
        "CREATE INDEX IX_SalesInvoices_PartyDate ON SalesInvoices(PartyId, Date)",
        "CREATE INDEX IX_SalesInvoices_Date ON SalesInvoices(Date)",
        "CREATE INDEX IX_SalesInvoices_Amount ON SalesInvoices(Amount)",

        DocTable("Payments", "PY"),
        "CREATE INDEX IX_Payments_PartyDate ON Payments(PartyId, Date)",
        "CREATE INDEX IX_Payments_Date ON Payments(Date)",
        "CREATE INDEX IX_Payments_Amount ON Payments(Amount)",

        DocTable("Receipts", "RC"),
        "CREATE INDEX IX_Receipts_PartyDate ON Receipts(PartyId, Date)",
        "CREATE INDEX IX_Receipts_Date ON Receipts(Date)",
        "CREATE INDEX IX_Receipts_Amount ON Receipts(Amount)",

        $"""
        CREATE TABLE Attachments (
            {Common},
            PurchaseInvoiceId TEXT REFERENCES PurchaseInvoices(Id),
            SalesInvoiceId TEXT REFERENCES SalesInvoices(Id),
            PaymentId TEXT REFERENCES Payments(Id),
            ReceiptId TEXT REFERENCES Receipts(Id),
            FileName TEXT NOT NULL,
            OriginalName TEXT,
            SizeBytes INTEGER NOT NULL DEFAULT 0,
            CHECK ((PurchaseInvoiceId IS NOT NULL) + (SalesInvoiceId IS NOT NULL)
                 + (PaymentId IS NOT NULL) + (ReceiptId IS NOT NULL) = 1)
        )
        """,
        "CREATE INDEX IX_Attachments_PI ON Attachments(PurchaseInvoiceId)",
        "CREATE INDEX IX_Attachments_SI ON Attachments(SalesInvoiceId)",
        "CREATE INDEX IX_Attachments_PY ON Attachments(PaymentId)",
        "CREATE INDEX IX_Attachments_RC ON Attachments(ReceiptId)",

        """
        CREATE TABLE AppSettings (
            "Key" TEXT PRIMARY KEY NOT NULL,
            "Value" TEXT
        )
        """,

        """
        CREATE TABLE MergeConflicts (
            Id TEXT PRIMARY KEY NOT NULL,
            EntityType TEXT NOT NULL,
            RecordId TEXT NOT NULL,
            IncomingJson TEXT NOT NULL,
            DetectedAt TEXT NOT NULL,
            IsResolved INTEGER NOT NULL DEFAULT 0
        )
        """,
        "CREATE INDEX IX_MergeConflicts_Resolved ON MergeConflicts(IsResolved)"
    ];
}
