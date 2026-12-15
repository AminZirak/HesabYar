using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using SQLite;

namespace HesabYar.Core.Services;

public sealed class ManifestFile
{
    public string FileName { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
}

/// <summary>manifest.json inside every backup file; used to validate it before it is trusted.</summary>
public sealed class BackupManifest
{
    public const string FormatName = "HesabYarBackup";
    public const int CurrentFormatVersion = 1;

    public string Format { get; set; } = FormatName;
    public int FormatVersion { get; set; } = CurrentFormatVersion;
    public int SchemaVersion { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string DeviceId { get; set; } = "";
    public string DatabaseSha256 { get; set; } = "";
    public Dictionary<string, int> Counts { get; set; } = new();
    public List<ManifestFile> Attachments { get; set; } = new();
}

public sealed class MergeTypeStat
{
    public string Label { get; init; } = "";
    public int Added { get; set; }
    public int Duplicates { get; set; }
    public int Updated { get; set; }
    public int Conflicts { get; set; }
}

public sealed class MergeResult
{
    public List<MergeTypeStat> PerType { get; } = new();
    public int Added => PerType.Sum(s => s.Added);
    public int Duplicates => PerType.Sum(s => s.Duplicates);
    public int Updated => PerType.Sum(s => s.Updated);
    public int Conflicts => PerType.Sum(s => s.Conflicts);
}

public sealed class ExtractedBackup
{
    public string Directory { get; init; } = "";
    public string DbPath { get; init; } = "";
    public string AttachmentsDir { get; init; } = "";
    public BackupManifest Manifest { get; init; } = new();

    public void Cleanup()
    {
        try { if (System.IO.Directory.Exists(Directory)) System.IO.Directory.Delete(Directory, true); } catch { }
    }
}

public sealed class BackupService
{
    private const string ManifestName = "manifest.json";
    private const string DbEntryName = "database.db";
    private const string AttachmentPrefix = "attachments/";
    private const int KeepAutoBackups = 5;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly Database _db;
    private readonly IAppPaths _paths;

    public BackupService(Database db, IAppPaths paths)
    {
        _db = db;
        _paths = paths;
    }

    // ================= create =================

    /// <summary>Writes a complete backup (database + images + manifest) as a zip file.</summary>
    public async Task<BackupManifest> CreateAsync(string destinationPath)
    {
        _paths.EnsureDirectories();
        var work = Path.Combine(_paths.TempDirectory, "bk-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var part = destinationPath + ".part";
        try
        {
            var dbCopy = Path.Combine(work, DbEntryName);
            // VACUUM INTO writes a consistent snapshot of the live database
            await _db.Connection.ExecuteAsync($"VACUUM INTO '{dbCopy.Replace("'", "''")}'");

            var manifest = new BackupManifest
            {
                SchemaVersion = Migrator.CurrentVersion,
                CreatedAtUtc = DateTime.UtcNow,
                DeviceId = await _db.GetDeviceIdAsync(),
                DatabaseSha256 = await HashFileAsync(dbCopy)
            };

            var conn = _db.Connection;
            manifest.Counts["Parties"] = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Parties WHERE IsDeleted = 0");
            foreach (var kind in (DocKind[])Enum.GetValues(typeof(DocKind)))
                manifest.Counts[kind.TableName()] = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {kind.TableName()} WHERE IsDeleted = 0");

            manifest.Counts["Expenses"] = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Expenses WHERE IsDeleted = 0");

            var atts = await conn.QueryAsync<Attachment>("SELECT * FROM Attachments WHERE IsDeleted = 0");
            manifest.Counts["Attachments"] = atts.Count;
            var files = new List<(string Name, string Path)>();
            foreach (var a in atts)
            {
                var p = Path.Combine(_paths.AttachmentsDirectory, a.FileName);
                if (!File.Exists(p)) continue; // damaged/missing image: skip rather than fail the whole backup
                manifest.Attachments.Add(new ManifestFile { FileName = a.FileName, Sha256 = await HashFileAsync(p), Size = new FileInfo(p).Length });
                files.Add((a.FileName, p));
            }

            if (File.Exists(part)) File.Delete(part);
            using (var fs = new FileStream(part, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(dbCopy, DbEntryName, CompressionLevel.Optimal);
                foreach (var (name, path) in files)
                    zip.CreateEntryFromFile(path, AttachmentPrefix + name, CompressionLevel.NoCompression); // images are already compressed
                var me = zip.CreateEntry(ManifestName);
                using var w = new StreamWriter(me.Open());
                w.Write(JsonSerializer.Serialize(manifest, JsonOptions));
            }

            if (File.Exists(destinationPath)) File.Delete(destinationPath);
            File.Move(part, destinationPath);
            return manifest;
        }
        finally
        {
            try { Directory.Delete(work, true); } catch { }
            try { if (File.Exists(part)) File.Delete(part); } catch { }
        }
    }

    /// <summary>Safety copy kept in the auto-backup folder (the newest few are retained).</summary>
    public async Task<string> CreateAutoBackupAsync(string reason)
    {
        var path = Path.Combine(_paths.AutoBackupDirectory, $"{reason}-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        await CreateAsync(path);
        var old = new DirectoryInfo(_paths.AutoBackupDirectory).GetFiles("*.zip")
            .OrderByDescending(f => f.CreationTimeUtc).Skip(KeepAutoBackups).ToList();
        foreach (var f in old) { try { f.Delete(); } catch { } }
        return path;
    }

    // ================= validate =================

    /// <summary>Unpacks a backup into a temp folder and verifies format, hashes and database integrity.</summary>
    public async Task<ExtractedBackup> ExtractAndValidateAsync(string zipPath)
    {
        if (!File.Exists(zipPath)) throw new UserException("فایل پشتیبان قابل خواندن نیست.");
        _paths.EnsureDirectories();
        var dir = Path.Combine(_paths.TempDirectory, "ex-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            ZipArchive zip;
            try { zip = ZipFile.OpenRead(zipPath); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                throw new UserException("فایل انتخاب‌شده یک فایل پشتیبان معتبر نیست.", ex);
            }

            using (zip)
            {
                var attDir = Path.Combine(dir, "attachments");
                Directory.CreateDirectory(attDir);
                foreach (var entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue; // directory entry
                    var full = entry.FullName.Replace('\\', '/');
                    if (full == ManifestName) entry.ExtractToFile(Path.Combine(dir, ManifestName), true);
                    else if (full == DbEntryName) entry.ExtractToFile(Path.Combine(dir, DbEntryName), true);
                    else if (full.StartsWith(AttachmentPrefix, StringComparison.Ordinal) &&
                             full.IndexOf('/', AttachmentPrefix.Length) < 0 && !entry.Name.Contains(".."))
                        entry.ExtractToFile(Path.Combine(attDir, entry.Name), true);
                    // anything else is ignored (also prevents path traversal)
                }
            }

            var manifestPath = Path.Combine(dir, ManifestName);
            var dbPath = Path.Combine(dir, DbEntryName);
            if (!File.Exists(manifestPath) || !File.Exists(dbPath))
                throw new UserException("فایل انتخاب‌شده یک فایل پشتیبان این برنامه نیست.");

            BackupManifest manifest;
            try { manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath)) ?? throw new JsonException(); }
            catch (JsonException ex) { throw new UserException("اطلاعات توصیفی فایل پشتیبان خراب است.", ex); }

            if (manifest.Format != BackupManifest.FormatName)
                throw new UserException("فایل انتخاب‌شده یک فایل پشتیبان این برنامه نیست.");
            if (manifest.FormatVersion > BackupManifest.CurrentFormatVersion || manifest.SchemaVersion > Migrator.CurrentVersion)
                throw new UserException("این فایل پشتیبان با نسخه جدیدتری از برنامه ساخته شده است. ابتدا برنامه را به‌روزرسانی کنید.");

            if (!string.Equals(await HashFileAsync(dbPath), manifest.DatabaseSha256, StringComparison.OrdinalIgnoreCase))
                throw new UserException("فایل پشتیبان آسیب دیده است (پایگاه داده با امضای ثبت‌شده مطابقت ندارد).");

            foreach (var f in manifest.Attachments)
            {
                var p = Path.Combine(dir, "attachments", f.FileName);
                if (f.FileName.Contains("/") || f.FileName.Contains("\\") || !File.Exists(p))
                    throw new UserException("فایل پشتیبان ناقص است (تصویری از آن موجود نیست).");
                if (!string.Equals(await HashFileAsync(p), f.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new UserException("فایل پشتیبان آسیب دیده است (یکی از تصاویر خراب است).");
            }

            // bring an older schema up to date, then check integrity
            try
            {
                using var c = Database.OpenSyncConnection(dbPath, readOnly: false);
                if (Migrator.GetVersion(c) < Migrator.CurrentVersion) c.RunInTransaction(() => Migrator.Migrate(c));
                var check = c.ExecuteScalar<string>("PRAGMA integrity_check");
                if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase))
                    throw new UserException("پایگاه داده داخل فایل پشتیبان آسیب دیده است.");
            }
            catch (SQLiteException ex)
            {
                throw new UserException("پایگاه داده داخل فایل پشتیبان قابل خواندن نیست.", ex);
            }

            return new ExtractedBackup { Directory = dir, DbPath = dbPath, AttachmentsDir = Path.Combine(dir, "attachments"), Manifest = manifest };
        }
        catch
        {
            try { Directory.Delete(dir, true); } catch { }
            throw;
        }
    }

    // ================= restore =================

    /// <summary>
    /// Replaces ALL current data with the backup. A safety backup is made first; if anything fails
    /// after the swap begins, the previous database and images are put back.
    /// </summary>
    public async Task RestoreAsync(string zipPath)
    {
        var ex = await ExtractAndValidateAsync(zipPath);
        try
        {
            await CreateAutoBackupAsync("before-restore");

            var rollback = Path.Combine(_paths.TempDirectory, "rollback-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(rollback);
            var rbDb = Path.Combine(rollback, "db");
            var rbAtt = Path.Combine(rollback, "attachments");

            await _db.CloseAsync();
            try
            {
                if (File.Exists(_paths.DatabasePath)) File.Move(_paths.DatabasePath, rbDb);
                if (Directory.Exists(_paths.AttachmentsDirectory)) Directory.Move(_paths.AttachmentsDirectory, rbAtt);

                File.Move(ex.DbPath, _paths.DatabasePath);
                Directory.Move(ex.AttachmentsDir, _paths.AttachmentsDirectory);

                await _db.InitializeAsync();
                var ok = await _db.Connection.ExecuteScalarAsync<string>("PRAGMA integrity_check");
                if (!string.Equals(ok, "ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("integrity_check failed");
            }
            catch (Exception e)
            {
                // put everything back exactly as it was
                try { await _db.CloseAsync(); } catch { }
                try
                {
                    if (File.Exists(rbDb))
                    {
                        if (File.Exists(_paths.DatabasePath)) File.Delete(_paths.DatabasePath);
                        File.Move(rbDb, _paths.DatabasePath);
                    }
                    if (Directory.Exists(rbAtt))
                    {
                        if (Directory.Exists(_paths.AttachmentsDirectory)) Directory.Delete(_paths.AttachmentsDirectory, true);
                        Directory.Move(rbAtt, _paths.AttachmentsDirectory);
                    }
                }
                finally
                {
                    await _db.InitializeAsync();
                }
                throw new UserException("بازیابی انجام نشد؛ اطلاعات قبلی بدون تغییر باقی ماند.", e);
            }

            try { Directory.Delete(rollback, true); } catch { }
        }
        finally
        {
            ex.Cleanup();
        }
    }

    // ================= merge =================

    private static readonly HashSet<string> IgnoredCompareProps = new() { "Id", "CreatedAt", "UpdatedAt", "Revision" };

    private static readonly Dictionary<Type, PropertyInfo[]> CompareProps = new();

    private static PropertyInfo[] GetCompareProps(Type t)
    {
        lock (CompareProps)
        {
            if (!CompareProps.TryGetValue(t, out var props))
            {
                props = t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.CanRead && p.CanWrite && !IgnoredCompareProps.Contains(p.Name) &&
                                p.GetCustomAttribute<IgnoreAttribute>() == null)
                    .ToArray();
                CompareProps[t] = props;
            }
            return props;
        }
    }

    private static bool SameContent(BaseEntity a, BaseEntity b) =>
        GetCompareProps(a.GetType()).All(p => Equals(p.GetValue(a), p.GetValue(b)));

    /// <summary>
    /// Merges another device's backup into this database, in one transaction.
    /// New records are added; identical ones (same GUID) are skipped; a record that was never
    /// edited here is brought up to date; a record edited on both devices is kept as-is and
    /// recorded as a conflict for the user to decide. Nothing is deleted or overwritten silently.
    /// </summary>
    public async Task<MergeResult> MergeAsync(string zipPath)
    {
        var ex = await ExtractAndValidateAsync(zipPath);
        var copied = new List<string>();
        try
        {
            await CreateAutoBackupAsync("before-merge");
            var result = new MergeResult();

            await _db.Connection.RunInTransactionAsync(local =>
            {
                using var inc = Database.OpenSyncConnection(ex.DbPath, readOnly: true);
                MergeTable<Party>(local, inc, result, "اشخاص");
                MergeTable<PartyRole>(local, inc, result, "نقش‌ها (خرید/فروش)");
                MergeTable<PurchaseInvoice>(local, inc, result, "فاکتورهای خرید");
                MergeTable<SalesInvoice>(local, inc, result, "فاکتورهای فروش");
                MergeTable<Payment>(local, inc, result, "پرداخت‌ها");
                MergeTable<Receipt>(local, inc, result, "دریافت‌ها");
                MergeTable<Expense>(local, inc, result, "هزینه‌ها");
                MergeTable<Attachment>(local, inc, result, "تصاویر پیوست");

                // bring over image files that are not here yet
                foreach (var a in inc.Table<Attachment>().ToList().Where(a => !a.IsDeleted))
                {
                    var src = Path.Combine(ex.AttachmentsDir, a.FileName);
                    var dst = Path.Combine(_paths.AttachmentsDirectory, a.FileName);
                    if (File.Exists(src) && !File.Exists(dst))
                    {
                        File.Copy(src, dst);
                        copied.Add(dst);
                    }
                }
            });
            return result;
        }
        catch (Exception e)
        {
            foreach (var f in copied) { try { File.Delete(f); } catch { } }
            if (e is UserException) throw;
            throw new UserException("ادغام انجام نشد و هیچ تغییری در اطلاعات ثبت نشد.", e);
        }
        finally
        {
            ex.Cleanup();
        }
    }

    private static void MergeTable<T>(SQLiteConnection local, SQLiteConnection incoming, MergeResult result, string label)
        where T : BaseEntity, new()
    {
        var stat = new MergeTypeStat { Label = label };
        result.PerType.Add(stat);

        foreach (var inc in incoming.Table<T>().ToList())
        {
            var loc = local.Find<T>(inc.Id);
            if (loc == null)
            {
                if (inc is PartyRole role)
                {
                    // same person + same role under a different GUID: already registered, not a new record
                    var existing = local.Query<PartyRole>(
                        "SELECT * FROM PartyRoles WHERE PartyId = ? AND Role = ?", role.PartyId, (int)role.Role);
                    if (existing.Count > 0) { stat.Duplicates++; continue; }
                }
                local.Insert(inc);
                stat.Added++;
            }
            else if (SameContent(inc, loc))
            {
                stat.Duplicates++;
            }
            else if (loc.Revision == 1 && inc.Revision > 1)
            {
                // never edited on this device, edited on the other: safe to take the newer version
                local.Update(inc);
                stat.Updated++;
            }
            else if (inc.Revision == 1 && loc.Revision > 1)
            {
                // the other device has the old version; ours is newer
                stat.Duplicates++;
            }
            else
            {
                local.Execute("DELETE FROM MergeConflicts WHERE EntityType = ? AND RecordId = ? AND IsResolved = 0", typeof(T).Name, inc.Id);
                local.Insert(new MergeConflict
                {
                    EntityType = typeof(T).Name,
                    RecordId = inc.Id,
                    IncomingJson = JsonSerializer.Serialize(inc),
                    DetectedAt = DateTime.UtcNow
                });
                stat.Conflicts++;
            }
        }
    }

    private static async Task<string> HashFileAsync(string path)
    {
        // portable (works on .NET Framework too); uppercase hex
        return await Task.Run(() =>
        {
            using var fs = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        });
    }
}
