using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;

namespace HesabYar.Core.Services;

public sealed class PartyInput
{
    public string? Id { get; set; }
    public string Name { get; set; } = "";
    public string? Mobile { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? NationalId { get; set; }
    public string? Notes { get; set; }
}

public sealed class PartyListItem
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Mobile { get; init; }
    public bool IsActive { get; init; }
    public long InvoiceTotal { get; init; }
    public long PaymentTotal { get; init; }
    public BalanceInfo Balance { get; init; }
}

public enum RemoveResult
{
    Deleted,
    Deactivated
}

public static class PartyValidator
{
    /// <summary>Returns a user-facing error, or null when the input is valid.</summary>
    public static string? Validate(PartyInput p)
    {
        if (string.IsNullOrWhiteSpace(p.Name)) return "نام نمی‌تواند خالی باشد.";
        if (p.Name.Trim().Length > 150) return "نام بیش از حد طولانی است.";

        var mobile = TextTools.DigitsOnly(p.Mobile);
        if (!string.IsNullOrWhiteSpace(p.Mobile) && (mobile.Length < 10 || mobile.Length > 11 || mobile.Length != TextTools.ToLatinDigits(p.Mobile).Trim().Length))
            return "شماره موبایل معتبر نیست (فقط رقم، ۱۰ یا ۱۱ رقم).";

        var phone = TextTools.DigitsOnly(p.Phone);
        if (!string.IsNullOrWhiteSpace(p.Phone) && (phone.Length < 5 || phone.Length > 12 || phone.Length != TextTools.ToLatinDigits(p.Phone).Trim().Length))
            return "شماره تلفن ثابت معتبر نیست.";

        var nid = TextTools.DigitsOnly(p.NationalId);
        if (!string.IsNullOrWhiteSpace(p.NationalId) && (nid.Length is not (10 or 11) || nid.Length != TextTools.ToLatinDigits(p.NationalId).Trim().Length))
            return "کد ملی (۱۰ رقم) یا شناسه ملی (۱۱ رقم) معتبر نیست.";

        return null;
    }
}

public sealed class PartyService
{
    private readonly Database _db;
    private readonly LedgerService _ledger;

    public PartyService(Database db, LedgerService ledger)
    {
        _db = db;
        _ledger = ledger;
    }

    public async Task<List<PartyListItem>> GetListAsync(PartySide side, string? search = null, bool includeInactive = false)
    {
        var roles = await _db.Connection.QueryAsync<PartyRole>(
            "SELECT * FROM PartyRoles WHERE Role = ? AND IsDeleted = 0", (int)side.Role());
        if (!includeInactive) roles = roles.Where(r => r.IsActive).ToList();

        var parties = (await _db.Connection.QueryAsync<Party>("SELECT * FROM Parties WHERE IsDeleted = 0"))
            .ToDictionary(p => p.Id);
        var totals = await _ledger.GetTotalsAsync(side);
        var q = TextTools.NormalizeForSearch(search);

        var list = new List<PartyListItem>();
        foreach (var role in roles)
        {
            if (!parties.TryGetValue(role.PartyId, out var p)) continue;
            if (q.Length > 0 &&
                !TextTools.NormalizeForSearch(p.Name).Contains(q) &&
                !TextTools.NormalizeForSearch(p.Mobile).Contains(q))
                continue;
            totals.TryGetValue(p.Id, out var t);
            list.Add(new PartyListItem
            {
                Id = p.Id,
                Name = p.Name,
                Mobile = p.Mobile,
                IsActive = role.IsActive,
                InvoiceTotal = t.InvoiceTotal,
                PaymentTotal = t.PaymentTotal,
                Balance = BalanceCalculator.Compute(side, t.InvoiceTotal, t.PaymentTotal)
            });
        }
        return list.OrderBy(i => !i.IsActive).ThenBy(i => i.Name, StringComparer.CurrentCulture).ToList();
    }

    public async Task<Party?> GetAsync(string partyId)
    {
        var p = await _db.Connection.FindAsync<Party>(partyId);
        return p is { IsDeleted: false } ? p : null;
    }

    /// <summary>Is this person registered (not deleted, active) on the given side?</summary>
    public async Task<PartyRole?> GetRoleAsync(string partyId, PartySide side)
    {
        var roles = await _db.Connection.QueryAsync<PartyRole>(
            "SELECT * FROM PartyRoles WHERE PartyId = ? AND Role = ? AND IsDeleted = 0", partyId, (int)side.Role());
        return roles.FirstOrDefault();
    }

    /// <summary>Finds a person with the same name who is not yet registered on this side (e.g. an existing customer being added as wholesaler).</summary>
    public async Task<Party?> FindSameNameWithoutRoleAsync(string name, PartySide side)
    {
        var key = TextTools.NormalizeForSearch(name);
        if (key.Length == 0) return null;
        var parties = await _db.Connection.QueryAsync<Party>("SELECT * FROM Parties WHERE IsDeleted = 0");
        foreach (var p in parties.Where(p => TextTools.NormalizeForSearch(p.Name) == key))
        {
            var role = await GetRoleAsync(p.Id, side);
            if (role == null) return p;
        }
        return null;
    }

    public async Task<string> CreateAsync(PartyInput input, PartySide side)
    {
        var error = PartyValidator.Validate(input);
        if (error != null) throw new UserException(error);

        var now = DateTime.UtcNow;
        var party = new Party { CreatedAt = now, UpdatedAt = now };
        Apply(party, input);
        await _db.Connection.RunInTransactionAsync(c =>
        {
            c.Insert(party);
            c.Insert(new PartyRole { PartyId = party.Id, Role = side.Role(), IsActive = true, CreatedAt = now, UpdatedAt = now });
        });
        return party.Id;
    }

    /// <summary>Registers an existing person on another side (the same person can be wholesaler and customer).</summary>
    public async Task AddRoleAsync(string partyId, PartySide side)
    {
        var role = side.Role();
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var party = c.Find<Party>(partyId);
            if (party == null || party.IsDeleted) throw new UserException("شخص موردنظر پیدا نشد.");
            var existing = c.Query<PartyRole>("SELECT * FROM PartyRoles WHERE PartyId = ? AND Role = ?", partyId, (int)role).FirstOrDefault();
            if (existing == null)
            {
                var now = DateTime.UtcNow;
                c.Insert(new PartyRole { PartyId = partyId, Role = role, IsActive = true, CreatedAt = now, UpdatedAt = now });
            }
            else
            {
                existing.IsDeleted = false;
                existing.IsActive = true;
                existing.Touch();
                c.Update(existing);
            }
        });
    }

    public async Task UpdateAsync(PartyInput input)
    {
        var error = PartyValidator.Validate(input);
        if (error != null) throw new UserException(error);
        if (string.IsNullOrEmpty(input.Id)) throw new UserException("شناسه شخص نامعتبر است.");

        await _db.Connection.RunInTransactionAsync(c =>
        {
            var party = c.Find<Party>(input.Id);
            if (party == null || party.IsDeleted) throw new UserException("شخص موردنظر پیدا نشد.");
            Apply(party, input);
            party.Touch();
            c.Update(party);
        });
    }

    private static void Apply(Party party, PartyInput input)
    {
        party.Name = input.Name.Trim();
        party.Mobile = TextTools.NullIfBlank(TextTools.ToLatinDigits(input.Mobile));
        party.Phone = TextTools.NullIfBlank(TextTools.ToLatinDigits(input.Phone));
        party.NationalId = TextTools.NullIfBlank(TextTools.ToLatinDigits(input.NationalId));
        party.Address = TextTools.NullIfBlank(input.Address);
        party.Notes = TextTools.NullIfBlank(input.Notes);
    }

    /// <summary>
    /// "Delete" from one side. A person with financial records on that side is only deactivated,
    /// so their history is never lost by accident. Otherwise the role (and, if nothing else
    /// references the person, the person) is removed.
    /// </summary>
    public async Task<RemoveResult> RemoveAsync(string partyId, PartySide side)
    {
        var result = RemoveResult.Deleted;
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var role = c.Query<PartyRole>("SELECT * FROM PartyRoles WHERE PartyId = ? AND Role = ? AND IsDeleted = 0",
                partyId, (int)side.Role()).FirstOrDefault();
            if (role == null) throw new UserException("این شخص در این بخش ثبت نشده است.");

            var docs = CountDocs(c, partyId, side.InvoiceKind()) + CountDocs(c, partyId, side.PaymentKind());
            if (docs > 0)
            {
                role.IsActive = false;
                role.Touch();
                c.Update(role);
                result = RemoveResult.Deactivated;
                return;
            }

            role.IsDeleted = true;
            role.Touch();
            c.Update(role);

            var otherRoles = c.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM PartyRoles WHERE PartyId = ? AND IsDeleted = 0", partyId);
            if (otherRoles == 0)
            {
                var party = c.Find<Party>(partyId);
                if (party != null && !party.IsDeleted)
                {
                    party.IsDeleted = true;
                    party.Touch();
                    c.Update(party);
                }
            }
        });
        return result;
    }

    /// <summary>
    /// "Deactivate": hides the person from lists but keeps every record; can be undone with <see cref="ReactivateAsync"/>.
    /// (Removing a person for good is a separate action: DocumentService.PurgePartyAsync.)
    /// </summary>
    public async Task DeactivateAsync(string partyId, PartySide side)
    {
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var role = c.Query<PartyRole>("SELECT * FROM PartyRoles WHERE PartyId = ? AND Role = ? AND IsDeleted = 0",
                partyId, (int)side.Role()).FirstOrDefault();
            if (role == null) throw new UserException("این شخص در این بخش ثبت نشده است.");
            if (!role.IsActive) return;
            role.IsActive = false;
            role.Touch();
            c.Update(role);
        });
    }

    private static int CountDocs(SQLite.SQLiteConnection c, string partyId, DocKind kind) =>
        c.ExecuteScalar<int>($"SELECT COUNT(*) FROM {kind.TableName()} WHERE PartyId = ? AND IsDeleted = 0", partyId);

    public async Task ReactivateAsync(string partyId, PartySide side)
    {
        await _db.Connection.RunInTransactionAsync(c =>
        {
            var role = c.Query<PartyRole>("SELECT * FROM PartyRoles WHERE PartyId = ? AND Role = ? AND IsDeleted = 0",
                partyId, (int)side.Role()).FirstOrDefault();
            if (role == null) return;
            role.IsActive = true;
            role.Touch();
            c.Update(role);
        });
    }
}
