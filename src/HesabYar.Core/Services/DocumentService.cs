using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using SQLite;

namespace HesabYar.Core.Services;

public sealed class NewAttachment
{
    public string SourcePath { get; set; } = "";
    public string? OriginalName { get; set; }
}

public sealed class DocumentInput
{
    public string? Id { get; set; }
    public DocKind Kind { get; set; }
    public string PartyId { get; set; } = "";
    public DateTime Date { get; set; }
    public long Amount { get; set; }
    public string? Description { get; set; }
    public List<NewAttachment> NewFiles { get; set; } = new();
    public List<string> RemovedAttachmentIds { get; set; } = new();
}

public sealed class AttachmentItem
{
    public string Id { get; init; } = "";
    public string FileName { get; init; } = "";
    public string FullPath { get; init; } = "";
    public string? OriginalName { get; init; }
    public bool Exists { get; init; }
}

public sealed class DocumentItem
{
    public string Id { get; init; } = "";
    public DocKind Kind { get; init; }
    public string PartyId { get; init; } = "";
    public string PartyName { get; init; } = "";
    public DateTime Date { get; init; }
    public long Amount { get; init; }
    public string? Description { get; init; }
    public int AttachmentCount { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
    public List<AttachmentItem> Attachments { get; init; } = new();
}

public sealed class DocumentFilter
{
    public string? Search { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public bool NewestFirst { get; set; } = true;
}

public sealed class DocumentService
{
    public static readonly string[] AllowedImageExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif" };
    private const long MaxAmount = 999_999_999_999_999;

    private readonly Database _db;
    private readonly JalaliDateService _dates;

    public DocumentService(Database db, JalaliDateService dates)
    {
        _db = db;
        _dates = dates;
    }

    private IAppPaths Paths => _db.Paths;

    // ---------- queries ----------

    private sealed class CountRow
    {
        public string OwnerKey { get; set; } = "";
        public int Cnt { get; set; }
    }

    private static async Task<List<FinancialDocument>> QueryDocsAsync(SQLiteAsyncConnection db, DocKind kind, string where, object[] args)
    {
        var sql = $"SELECT * FROM {kind.TableName()} WHERE IsDeleted = 0 AND {where}";
        return kind switch
        {
            DocKind.PurchaseInvoice => (await db.QueryAsync<PurchaseInvoice>(sql, args)).Cast<FinancialDocument>().ToList(),
            DocKind.SalesInvoice => (await db.QueryAsync<SalesInvoice>(sql, args)).Cast<FinancialDocument>().ToList(),
            DocKind.Payment => (await db.QueryAsync<Payment>(sql, args)).Cast<FinancialDocument>().ToList(),
            DocKind.Receipt => (await db.QueryAsync<Receipt>(sql, args)).Cast<FinancialDocument>().ToList(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    private async Task<Dictionary<string, int>> AttachmentCountsAsync(DocKind kind)
    {
        var col = kind.AttachmentColumn();
        var rows = await _db.Connection.QueryAsync<CountRow>(
            $"SELECT {col} AS OwnerKey, COUNT(*) AS Cnt FROM Attachments WHERE IsDeleted = 0 AND {col} IS NOT NULL GROUP BY {col}");
        return rows.ToDictionary(r => r.OwnerKey, r => r.Cnt);
    }

    /// <summary>Documents of one kind for one person, filtered and sorted.</summary>
    public async Task<List<DocumentItem>> ListAsync(DocKind kind, string partyId, DocumentFilter? filter = null)
    {
        filter ??= new DocumentFilter();
        var where = "PartyId = ?";
        var args = new List<object> { partyId };
        if (filter.From.HasValue) { where += " AND Date >= ?"; args.Add(filter.From.Value.Date); }
        if (filter.To.HasValue) { where += " AND Date <= ?"; args.Add(filter.To.Value.Date); }

        var docs = await QueryDocsAsync(_db.Connection, kind, where, args.ToArray());
        var counts = await AttachmentCountsAsync(kind);
        var party = await _db.Connection.FindAsync<Party>(partyId);

        var q = TextTools.NormalizeForSearch(filter.Search);
        // The search box accepts digits of an amount (with or without separators) or part of a Jalali date.
        var qDigits = TextTools.DigitsOnly(q);
        IEnumerable<FinancialDocument> seq = docs;
        if (q.Length > 0)
        {
            seq = docs.Where(d =>
                (qDigits.Length > 0 && d.Amount.ToString().Contains(qDigits)) ||
                _dates.ToJalaliAscii(d.Date).Contains(q) ||
                (q.Length > 0 && TextTools.NormalizeForSearch(d.Description).Contains(q)));
        }
        seq = filter.NewestFirst
            ? seq.OrderByDescending(d => d.Date).ThenByDescending(d => d.CreatedAt)
            : seq.OrderBy(d => d.Date).ThenBy(d => d.CreatedAt);

        return seq.Select(d => ToItem(d, kind, party?.Name ?? "", counts.TryGetValue(d.Id, out var n) ? n : 0, null)).ToList();
    }

    public async Task<DocumentItem?> GetAsync(DocKind kind, string id)
    {
        var docs = await QueryDocsAsync(_db.Connection, kind, "Id = ?", new object[] { id });
        var d = docs.FirstOrDefault();
        if (d == null) return null;
        var party = await _db.Connection.FindAsync<Party>(d.PartyId);
        var atts = await LoadAttachmentsAsync(kind, id);
        return ToItem(d, kind, party?.Name ?? "", atts.Count, atts);
    }

    private async Task<List<AttachmentItem>> LoadAttachmentsAsync(DocKind kind, string docId)
    {
        var rows = await _db.Connection.QueryAsync<Attachment>(
            $"SELECT * FROM Attachments WHERE IsDeleted = 0 AND {kind.AttachmentColumn()} = ? ORDER BY CreatedAt", docId);
        return rows.Select(a =>
        {
            var full = Path.Combine(Paths.AttachmentsDirectory, a.FileName);
            return new AttachmentItem { Id = a.Id, FileName = a.FileName, FullPath = full, OriginalName = a.OriginalName, Exists = File.Exists(full) };
        }).ToList();
    }

    private static DocumentItem ToItem(FinancialDocument d, DocKind kind, string partyName, int attCount, List<AttachmentItem>? atts) => new()
    {
        Id = d.Id, Kind = kind, PartyId = d.PartyId, PartyName = partyName,
        Date = d.Date, Amount = d.Amount, Description = d.Description,
        AttachmentCount = attCount, CreatedAt = d.CreatedAt, UpdatedAt = d.UpdatedAt,
        Attachments = atts ?? new()
    };

    // ---------- save ----------

    public static string? ValidateAmountAndDate(long amount, DateTime date, JalaliDateService dates)
    {
        if (amount <= 0) return "مبلغ باید بیشتر از صفر باشد.";
        if (amount > MaxAmount) return "مبلغ بیش از حد بزرگ است.";
        if (!dates.IsStorable(date)) return "تاریخ معتبر نیست.";
        return null;
    }

    public async Task<string> SaveAsync(DocumentInput input)
    {
        var error = ValidateAmountAndDate(input.Amount, input.Date, _dates);
        if (error != null) throw new UserException(error);
        if (string.IsNullOrEmpty(input.PartyId)) throw new UserException("شخص انتخاب نشده است.");

        // 1) validate and copy new files into app storage (before touching the database)
        var copied = new List<(Attachment Row, string FullPath)>();
        try
        {
            Paths.EnsureDirectories();
            foreach (var nf in input.NewFiles)
            {
                var ext = Path.GetExtension(nf.SourcePath).ToLowerInvariant();
                if (!AllowedImageExtensions.Contains(ext))
                    throw new UserException($"فرمت فایل پشتیبانی نمی‌شود: {Path.GetFileName(nf.SourcePath)}\nفقط تصویر (jpg, png, webp, bmp, gif) مجاز است.");
                if (!File.Exists(nf.SourcePath))
                    throw new UserException($"فایل قابل خواندن نیست: {Path.GetFileName(nf.SourcePath)}");

                var now = DateTime.UtcNow;
                var att = new Attachment
                {
                    OriginalName = nf.OriginalName ?? Path.GetFileName(nf.SourcePath),
                    CreatedAt = now, UpdatedAt = now
                };
                att.FileName = att.Id + ext;
                var dest = Path.Combine(Paths.AttachmentsDirectory, att.FileName);
                try
                {
                    File.Copy(nf.SourcePath, dest, overwrite: false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new UserException($"فایل قابل خواندن نیست: {Path.GetFileName(nf.SourcePath)}", ex);
                }
                att.SizeBytes = new FileInfo(dest).Length;
                copied.Add((att, dest));
            }

            // 2) one transaction for the document and its attachment rows
            var docId = input.Id;
            var removedFiles = new List<string>();
            var kind = input.Kind;

            await _db.Connection.RunInTransactionAsync(c =>
            {
                var party = c.Find<Party>(input.PartyId);
                if (party == null || party.IsDeleted) throw new UserException("شخص موردنظر پیدا نشد.");
                var role = c.Query<PartyRole>("SELECT * FROM PartyRoles WHERE PartyId = ? AND Role = ? AND IsDeleted = 0",
                    input.PartyId, (int)kind.Side().Role()).FirstOrDefault();
                if (role == null) throw new UserException("این شخص در این بخش ثبت نشده است.");

                FinancialDocument doc;
                if (string.IsNullOrEmpty(docId))
                {
                    doc = (FinancialDocument)Activator.CreateInstance(kind.EntityType())!;
                    var now = DateTime.UtcNow;
                    doc.CreatedAt = now; doc.UpdatedAt = now;
                    doc.PartyId = input.PartyId;
                    doc.Date = input.Date.Date;
                    doc.Amount = input.Amount;
                    doc.Description = TextTools.NullIfBlank(input.Description);
                    c.Insert(doc);
                    docId = doc.Id;
                }
                else
                {
                    doc = c.Find(docId, c.GetMapping(kind.EntityType())) as FinancialDocument
                          ?? throw new UserException("سند موردنظر پیدا نشد.");
                    if (doc.IsDeleted) throw new UserException("این سند حذف شده است.");
                    doc.Date = input.Date.Date;
                    doc.Amount = input.Amount;
                    doc.Description = TextTools.NullIfBlank(input.Description);
                    doc.Touch();
                    c.Update(doc);

                    foreach (var attId in input.RemovedAttachmentIds)
                    {
                        var a = c.Find<Attachment>(attId);
                        if (a == null || a.IsDeleted || a.OwnerId != docId) continue;
                        a.IsDeleted = true;
                        a.Touch();
                        c.Update(a);
                        removedFiles.Add(Path.Combine(Paths.AttachmentsDirectory, a.FileName));
                    }
                }

                foreach (var (row, _) in copied)
                {
                    row.SetOwner(kind, docId!);
                    c.Insert(row);
                }
            });

            // 3) after commit: remove files of detached attachments
            foreach (var f in removedFiles) TryDelete(f);
            return docId!;
        }
        catch
        {
            foreach (var (_, path) in copied) TryDelete(path);
            throw;
        }
    }

    // ---------- delete ----------

    public async Task DeleteAsync(DocKind kind, string id)
    {
        var files = new List<string>();
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var doc = c.Find(id, c.GetMapping(kind.EntityType())) as FinancialDocument;
            if (doc == null || doc.IsDeleted) throw new UserException("سند موردنظر پیدا نشد.");
            doc.IsDeleted = true;
            doc.Touch();
            c.Update(doc);

            var atts = c.Query<Attachment>(
                $"SELECT * FROM Attachments WHERE IsDeleted = 0 AND {kind.AttachmentColumn()} = ?", id);
            foreach (var a in atts)
            {
                a.IsDeleted = true;
                a.Touch();
                c.Update(a);
                files.Add(Path.Combine(Paths.AttachmentsDirectory, a.FileName));
            }
        });
        foreach (var f in files) TryDelete(f);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
    }
}
