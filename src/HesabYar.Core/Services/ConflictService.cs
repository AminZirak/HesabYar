using System.Text.Json;
using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;

namespace HesabYar.Core.Services;

public sealed class ConflictItem
{
    public string Id { get; init; } = "";
    public string TypeLabel { get; init; } = "";
    public string Local { get; init; } = "";
    public string Incoming { get; init; } = "";
}

/// <summary>Lists and resolves records that were edited on both devices.</summary>
public sealed class ConflictService
{
    private readonly Database _db;
    private readonly JalaliDateService _dates;

    public ConflictService(Database db, JalaliDateService dates)
    {
        _db = db;
        _dates = dates;
    }

    public Task<int> CountAsync() =>
        _db.Connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM MergeConflicts WHERE IsResolved = 0");

    public async Task<List<ConflictItem>> ListAsync()
    {
        var rows = await _db.Connection.QueryAsync<MergeConflict>(
            "SELECT * FROM MergeConflicts WHERE IsResolved = 0 ORDER BY DetectedAt");
        var parties = (await _db.Connection.QueryAsync<Party>("SELECT * FROM Parties")).ToDictionary(p => p.Id);
        var list = new List<ConflictItem>();
        foreach (var c in rows)
        {
            var inc = Deserialize(c.EntityType, c.IncomingJson);
            if (inc == null) continue;
            var loc = await FindLocalAsync(c.EntityType, c.RecordId);
            list.Add(new ConflictItem
            {
                Id = c.Id,
                TypeLabel = TypeLabel(c.EntityType),
                Local = loc == null ? "—" : Describe(loc, parties),
                Incoming = Describe(inc, parties)
            });
        }
        return list;
    }

    /// <summary>useIncoming = take the other device's version; otherwise keep the current one.</summary>
    public async Task ResolveAsync(string conflictId, bool useIncoming)
    {
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var conflict = c.Find<MergeConflict>(conflictId);
            if (conflict == null || conflict.IsResolved) return;

            if (useIncoming)
            {
                var inc = (BaseEntity?)Deserialize(conflict.EntityType, conflict.IncomingJson)
                          ?? throw new UserException("اطلاعات تعارض خوانده نشد.");
                var map = c.GetMapping(inc.GetType());
                var local = c.Find(conflict.RecordId, map) as BaseEntity;
                if (local != null)
                {
                    inc.Revision = Math.Max(local.Revision, inc.Revision) + 1;
                    inc.UpdatedAt = DateTime.UtcNow;
                    c.Update(inc);
                }
                else
                {
                    c.Insert(inc);
                }
            }
            conflict.IsResolved = true;
            c.Update(conflict);
        });
    }

    private async Task<object?> FindLocalAsync(string type, string id)
    {
        var t = ResolveType(type);
        return t == null ? null : await QueryByIdAsync(t, id);
    }

    private async Task<object?> QueryByIdAsync(Type t, string id)
    {
        if (t == typeof(Party)) return await _db.Connection.FindAsync<Party>(id);
        if (t == typeof(PartyRole)) return await _db.Connection.FindAsync<PartyRole>(id);
        if (t == typeof(PurchaseInvoice)) return await _db.Connection.FindAsync<PurchaseInvoice>(id);
        if (t == typeof(SalesInvoice)) return await _db.Connection.FindAsync<SalesInvoice>(id);
        if (t == typeof(Payment)) return await _db.Connection.FindAsync<Payment>(id);
        if (t == typeof(Receipt)) return await _db.Connection.FindAsync<Receipt>(id);
        if (t == typeof(Expense)) return await _db.Connection.FindAsync<Expense>(id);
        if (t == typeof(Attachment)) return await _db.Connection.FindAsync<Attachment>(id);
        return null;
    }

    private static Type? ResolveType(string name) => name switch
    {
        nameof(Party) => typeof(Party),
        nameof(PartyRole) => typeof(PartyRole),
        nameof(PurchaseInvoice) => typeof(PurchaseInvoice),
        nameof(SalesInvoice) => typeof(SalesInvoice),
        nameof(Payment) => typeof(Payment),
        nameof(Receipt) => typeof(Receipt),
        nameof(Expense) => typeof(Expense),
        nameof(Attachment) => typeof(Attachment),
        _ => null
    };

    private static object? Deserialize(string type, string json) => type switch
    {
        nameof(Party) => JsonSerializer.Deserialize<Party>(json),
        nameof(PartyRole) => JsonSerializer.Deserialize<PartyRole>(json),
        nameof(PurchaseInvoice) => JsonSerializer.Deserialize<PurchaseInvoice>(json),
        nameof(SalesInvoice) => JsonSerializer.Deserialize<SalesInvoice>(json),
        nameof(Payment) => JsonSerializer.Deserialize<Payment>(json),
        nameof(Receipt) => JsonSerializer.Deserialize<Receipt>(json),
        nameof(Expense) => JsonSerializer.Deserialize<Expense>(json),
        nameof(Attachment) => JsonSerializer.Deserialize<Attachment>(json),
        _ => null
    };

    private static string TypeLabel(string type) => type switch
    {
        nameof(Party) => "مشخصات شخص",
        nameof(PartyRole) => "نقش شخص",
        nameof(PurchaseInvoice) => "فاکتور خرید",
        nameof(SalesInvoice) => "فاکتور فروش",
        nameof(Payment) => "پرداخت",
        nameof(Receipt) => "دریافت",
        nameof(Expense) => "هزینه",
        nameof(Attachment) => "تصویر پیوست",
        _ => type
    };

    private string Describe(object e, Dictionary<string, Party> parties)
    {
        string Name(string id) => parties.TryGetValue(id, out var p) ? p.Name : "؟";
        var state = e is BaseEntity { IsDeleted: true } ? " [حذف‌شده]" : "";
        switch (e)
        {
            case Party p:
                return $"{p.Name}{(p.Mobile != null ? " | موبایل: " + TextTools.ToPersianDigits(p.Mobile) : "")}" +
                       $"{(p.Phone != null ? " | تلفن: " + TextTools.ToPersianDigits(p.Phone) : "")}" +
                       $"{(p.Address != null ? " | آدرس: " + p.Address : "")}" +
                       $"{(p.Notes != null ? " | توضیحات: " + p.Notes : "")}{state}";
            case PartyRole r:
                return $"{Name(r.PartyId)} — {(r.Role == PartyRoleType.Wholesaler ? "عمده‌فروش" : "مشتری")} — {(r.IsActive ? "فعال" : "غیرفعال")}{state}";
            case FinancialDocument d:
                return $"{Name(d.PartyId)} | {_dates.Format(d.Date)} | {TextTools.FormatToman(d.Amount)}" +
                       $"{(string.IsNullOrWhiteSpace(d.Description) ? "" : " | " + d.Description)}{state}";
            case Expense x:
                return $"{x.Title} | {_dates.Format(x.Date)} | {TextTools.FormatToman(x.Amount)}" +
                       $"{(string.IsNullOrWhiteSpace(x.Notes) ? "" : " | " + x.Notes)}{state}";
            case Attachment a:
                return $"{a.OriginalName ?? a.FileName}{state}";
            default:
                return e.ToString() ?? "";
        }
    }
}
