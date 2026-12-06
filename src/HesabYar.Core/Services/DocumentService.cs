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

    /// <summary>
    /// Receipts only: the wholesaler whose account the customer paid into. Creates (or keeps in sync) a mirror
    /// payment in that wholesaler's account. Null/empty removes an existing mirror.
    /// </summary>
    public string? LinkedPartyId { get; set; }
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

    /// <summary>Set when this receipt/payment belongs to a linked pair.</summary>
    public string? LinkId { get; init; }
    public bool IsLinked => LinkId != null;
    /// <summary>True for the automatic payment in a wholesaler's account (edited through the customer's receipt).</summary>
    public bool IsMirror => Kind == DocKind.Payment && LinkId != null;
    public string? PartnerDocId { get; init; }
    public string? CounterpartyId { get; init; }
    public string? CounterpartyName { get; init; }
    public long PartnerAmount { get; init; }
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

    private sealed class LinkRow
    {
        public string DocId { get; set; } = "";
        public string PartnerId { get; set; } = "";
        public string PartnerPartyId { get; set; } = "";
        public string PartnerPartyName { get; set; } = "";
        public long PartnerAmount { get; set; }
    }

    /// <summary>For receipts/payments: the partner document (and its person) of every linked document, by document id.</summary>
    private async Task<Dictionary<string, LinkRow>> LoadLinksAsync(DocKind kind, string? docId = null)
    {
        if (kind is not (DocKind.Receipt or DocKind.Payment)) return new();
        var me = kind.TableName();
        var other = kind == DocKind.Receipt ? "Payments" : "Receipts";
        var sql = $"SELECT a.Id AS DocId, b.Id AS PartnerId, b.PartyId AS PartnerPartyId, pa.Name AS PartnerPartyName, b.Amount AS PartnerAmount " +
                  $"FROM {me} a JOIN {other} b ON b.LinkId = a.LinkId AND b.IsDeleted = 0 JOIN Parties pa ON pa.Id = b.PartyId " +
                  $"WHERE a.IsDeleted = 0 AND a.LinkId IS NOT NULL" + (docId != null ? " AND a.Id = ?" : "");
        var rows = docId != null
            ? await _db.Connection.QueryAsync<LinkRow>(sql, docId)
            : await _db.Connection.QueryAsync<LinkRow>(sql);
        return rows.ToDictionary(r => r.DocId);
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
        var links = await LoadLinksAsync(kind);
        // a mirror payment shows the receipt's images (the transfer slip is stored once, on the receipt)
        var receiptCounts = kind == DocKind.Payment && links.Count > 0 ? await AttachmentCountsAsync(DocKind.Receipt) : null;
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

        return seq.Select(d =>
        {
            links.TryGetValue(d.Id, out var link);
            var n = link != null && receiptCounts != null
                ? (receiptCounts.TryGetValue(link.PartnerId, out var rc) ? rc : 0)
                : (counts.TryGetValue(d.Id, out var own) ? own : 0);
            return ToItem(d, kind, party?.Name ?? "", n, null, link);
        }).ToList();
    }

    public async Task<DocumentItem?> GetAsync(DocKind kind, string id)
    {
        var docs = await QueryDocsAsync(_db.Connection, kind, "Id = ?", new object[] { id });
        var d = docs.FirstOrDefault();
        if (d == null) return null;
        var party = await _db.Connection.FindAsync<Party>(d.PartyId);
        (await LoadLinksAsync(kind, id)).TryGetValue(id, out var link);
        var atts = kind == DocKind.Payment && link != null
            ? await LoadAttachmentsAsync(DocKind.Receipt, link.PartnerId)
            : await LoadAttachmentsAsync(kind, id);
        return ToItem(d, kind, party?.Name ?? "", atts.Count, atts, link);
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

    private static DocumentItem ToItem(FinancialDocument d, DocKind kind, string partyName, int attCount, List<AttachmentItem>? atts, LinkRow? link = null) => new()
    {
        LinkId = d.LinkId, PartnerDocId = link?.PartnerId, CounterpartyId = link?.PartnerPartyId,
        CounterpartyName = link?.PartnerPartyName, PartnerAmount = link?.PartnerAmount ?? 0,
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
                    if (kind == DocKind.Payment && doc.LinkId != null)
                        throw new UserException("این پرداخت به‌صورت خودکار از «دریافتی مشتری» ثبت شده است.\nبرای ویرایش، دریافتی همان مشتری را ویرایش کنید.");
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

                if (kind == DocKind.Receipt)
                    SyncMirror(c, (Receipt)doc, party, input.LinkedPartyId, input.Description);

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

    // ---------- linked receipt / mirror payment ----------

    /// <summary>
    /// Keeps the wholesaler-side payment in step with a receipt: creates it, updates it, or removes it when the
    /// receipt is no longer linked. Runs inside the caller's transaction.
    /// </summary>
    private void SyncMirror(SQLiteConnection c, Receipt receipt, Party customer, string? wholesalerId, string? description)
    {
        var mirror = receipt.LinkId == null ? null
            : c.Query<Payment>("SELECT * FROM Payments WHERE LinkId = ? AND IsDeleted = 0", receipt.LinkId).FirstOrDefault();

        if (string.IsNullOrEmpty(wholesalerId))
        {
            if (mirror == null) return;
            mirror.IsDeleted = true;
            mirror.Touch();
            c.Update(mirror);
            receipt.LinkId = null;
            c.Update(receipt);
            return;
        }

        var wholesaler = c.Find<Party>(wholesalerId);
        if (wholesaler == null || wholesaler.IsDeleted) throw new UserException("عمده‌فروش انتخاب‌شده پیدا نشد.");
        var role = c.Query<PartyRole>("SELECT * FROM PartyRoles WHERE PartyId = ? AND Role = ? AND IsDeleted = 0",
            wholesalerId, (int)PartyRoleType.Wholesaler).FirstOrDefault();
        if (role == null) throw new UserException($"«{wholesaler.Name}» در بخش خرید ثبت نشده است.");
        if (wholesalerId == receipt.PartyId) throw new UserException("عمده‌فروش و مشتری نمی‌توانند یک نفر باشند.");

        var text = $"واریز {AppTerms.Customer} «{customer.Name}» به حساب شما" +
                   (string.IsNullOrWhiteSpace(description) ? "" : " — " + description.Trim());
        var now = DateTime.UtcNow;
        if (mirror == null)
        {
            receipt.LinkId = Guid.NewGuid().ToString("D");
            c.Update(receipt);
            c.Insert(new Payment
            {
                PartyId = wholesalerId, Date = receipt.Date, Amount = receipt.Amount, Description = text,
                LinkId = receipt.LinkId, CreatedAt = now, UpdatedAt = now
            });
        }
        else
        {
            mirror.PartyId = wholesalerId;
            mirror.Date = receipt.Date;
            mirror.Amount = receipt.Amount;
            mirror.Description = text;
            mirror.Touch();
            c.Update(mirror);
        }
    }

    // ---------- full delete of a person ----------

    /// <summary>What <see cref="PurgePartyAsync"/> would remove.</summary>
    public sealed class PurgePreview
    {
        public string PartyName { get; init; } = "";
        public int InvoiceCount { get; init; }
        public int PaymentCount { get; init; }
        public int AttachmentCount { get; init; }
        /// <summary>Linked receipt/payment documents that sit in OTHER people's accounts and are removed too.</summary>
        public int LinkedOtherCount { get; init; }
        public List<string> LinkedOtherNames { get; init; } = new();
        public int TotalDocuments => InvoiceCount + PaymentCount + LinkedOtherCount;
    }

    private static readonly DocKind[] AllKinds =
        { DocKind.PurchaseInvoice, DocKind.SalesInvoice, DocKind.Payment, DocKind.Receipt };

    /// <summary>Every document to remove for a person: their own (all sections) plus the partners of linked ones.</summary>
    private List<(DocKind Kind, FinancialDocument Doc, bool Own)> CollectPurge(SQLiteConnection c, string partyId)
    {
        var result = new List<(DocKind, FinancialDocument, bool)>();
        var seen = new HashSet<string>();
        foreach (var kind in AllKinds)
        {
            var own = c.Query(c.GetMapping(kind.EntityType()),
                $"SELECT * FROM {kind.TableName()} WHERE PartyId = ? AND IsDeleted = 0", partyId).Cast<FinancialDocument>();
            foreach (var d in own)
                if (seen.Add(d.Id)) result.Add((kind, d, true));
        }
        foreach (var (kind, doc, _) in result.ToList())
        {
            if (doc.LinkId == null || kind is not (DocKind.Receipt or DocKind.Payment)) continue;
            var otherKind = kind == DocKind.Receipt ? DocKind.Payment : DocKind.Receipt;
            var partners = c.Query(c.GetMapping(otherKind.EntityType()),
                $"SELECT * FROM {otherKind.TableName()} WHERE LinkId = ? AND IsDeleted = 0", doc.LinkId).Cast<FinancialDocument>();
            foreach (var d in partners)
                if (seen.Add(d.Id)) result.Add((otherKind, d, false));
        }
        return result;
    }

    public async Task<PurgePreview> GetPurgePreviewAsync(string partyId)
    {
        var party = await _db.Connection.FindAsync<Party>(partyId);
        if (party == null || party.IsDeleted) throw new UserException("شخص پیدا نشد.");
        PurgePreview? preview = null;
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var docs = CollectPurge(c, partyId);
            var own = docs.Where(d => d.Own).ToList();
            var others = docs.Where(d => !d.Own).ToList();
            var atts = 0;
            foreach (var (kind, doc, _) in docs)
                atts += c.ExecuteScalar<int>(
                    $"SELECT COUNT(*) FROM Attachments WHERE IsDeleted = 0 AND {kind.AttachmentColumn()} = ?", doc.Id);
            var names = others.Select(o => o.Doc.PartyId).Distinct()
                .Select(id => c.Find<Party>(id)?.Name ?? "").Where(n => n.Length > 0).ToList();
            preview = new PurgePreview
            {
                PartyName = party.Name,
                InvoiceCount = own.Count(d => d.Kind is DocKind.PurchaseInvoice or DocKind.SalesInvoice),
                PaymentCount = own.Count(d => d.Kind is DocKind.Payment or DocKind.Receipt),
                AttachmentCount = atts,
                LinkedOtherCount = others.Count,
                LinkedOtherNames = names
            };
        });
        return preview!;
    }

    /// <summary>
    /// Removes a person completely: every invoice, payment and receipt in all sections, their pictures,
    /// the linked partner documents in other accounts, the person's roles and the person. Done in one transaction.
    /// (Records are marked deleted like everywhere else so the deletion also merges correctly into other devices.)
    /// </summary>
    public async Task PurgePartyAsync(string partyId)
    {
        var files = new List<string>();
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var party = c.Find<Party>(partyId);
            if (party == null || party.IsDeleted) throw new UserException("شخص پیدا نشد.");

            foreach (var (kind, doc, _) in CollectPurge(c, partyId))
                DeleteOne(c, kind, doc, files);

            foreach (var role in c.Query<PartyRole>("SELECT * FROM PartyRoles WHERE PartyId = ? AND IsDeleted = 0", partyId))
            {
                role.IsDeleted = true;
                role.Touch();
                c.Update(role);
            }
            party.IsDeleted = true;
            party.Touch();
            c.Update(party);
        });
        foreach (var f in files) TryDelete(f);
    }

    // ---------- delete ----------

    /// <summary>Deletes a document. A linked receipt/payment is deleted together with its partner.</summary>
    public async Task DeleteAsync(DocKind kind, string id)
    {
        var files = new List<string>();
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var doc = c.Find(id, c.GetMapping(kind.EntityType())) as FinancialDocument;
            if (doc == null || doc.IsDeleted) throw new UserException("سند موردنظر پیدا نشد.");
            DeleteOne(c, kind, doc, files);

            if (doc.LinkId != null && kind is DocKind.Receipt or DocKind.Payment)
            {
                var otherKind = kind == DocKind.Receipt ? DocKind.Payment : DocKind.Receipt;
                var partners = c.Query(c.GetMapping(otherKind.EntityType()),
                    $"SELECT * FROM {otherKind.TableName()} WHERE LinkId = ? AND IsDeleted = 0", doc.LinkId);
                foreach (var partner in partners.Cast<FinancialDocument>())
                    DeleteOne(c, otherKind, partner, files);
            }
        });
        foreach (var f in files) TryDelete(f);
    }

    private void DeleteOne(SQLiteConnection c, DocKind kind, FinancialDocument doc, List<string> files)
    {
        doc.IsDeleted = true;
        doc.Touch();
        c.Update(doc);

        var atts = c.Query<Attachment>(
            $"SELECT * FROM Attachments WHERE IsDeleted = 0 AND {kind.AttachmentColumn()} = ?", doc.Id);
        foreach (var a in atts)
        {
            a.IsDeleted = true;
            a.Touch();
            c.Update(a);
            files.Add(Path.Combine(Paths.AttachmentsDirectory, a.FileName));
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
    }
}
