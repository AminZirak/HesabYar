using HesabYar.Core.Data;
using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;

namespace HesabYar.Core.Services;

public sealed class ExpenseInput
{
    public string? Id { get; set; }
    public string Title { get; set; } = "";
    public long Amount { get; set; }
    public DateTime Date { get; set; }
    public string? Notes { get; set; }
}

public sealed class ExpenseQuery
{
    public string? Search { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public bool NewestFirst { get; set; } = true;
}

public sealed class ExpenseListResult
{
    public List<Expense> Items { get; init; } = new();
    public long Total { get; init; }
}

/// <summary>Create / read / update / delete of expenses.</summary>
public sealed class ExpenseService
{
    public const int MaxTitle = 150;
    public const int MaxNotes = 2000;

    private readonly Database _db;
    private readonly JalaliDateService _dates;

    public ExpenseService(Database db, JalaliDateService dates)
    {
        _db = db;
        _dates = dates;
    }

    public static string? Validate(string? title, long amount, DateTime date, JalaliDateService dates, string? notes = null)
    {
        if (string.IsNullOrWhiteSpace(title)) return "موضوع هزینه را وارد کنید.";
        if (title.Trim().Length > MaxTitle) return $"موضوع حداکثر {MaxTitle} حرف می‌تواند باشد.";
        if (notes != null && notes.Length > MaxNotes) return "توضیحات بیش از حد طولانی است.";
        return DocumentService.ValidateAmountAndDate(amount, date, dates);
    }

    public async Task<string> SaveAsync(ExpenseInput input)
    {
        var error = Validate(input.Title, input.Amount, input.Date, _dates, input.Notes);
        if (error != null) throw new UserException(error);

        var now = DateTime.UtcNow;
        var notes = TextTools.NullIfBlank(input.Notes);
        if (string.IsNullOrEmpty(input.Id))
        {
            var e = new Expense
            {
                Title = input.Title.Trim(), Amount = input.Amount, Date = input.Date.Date, Notes = notes,
                CreatedAt = now, UpdatedAt = now
            };
            await _db.Connection.InsertAsync(e);
            return e.Id;
        }

        var existing = await _db.Connection.FindAsync<Expense>(input.Id);
        if (existing == null || existing.IsDeleted) throw new UserException("هزینه پیدا نشد (ممکن است حذف شده باشد).");
        existing.Title = input.Title.Trim();
        existing.Amount = input.Amount;
        existing.Date = input.Date.Date;
        existing.Notes = notes;
        existing.Touch();
        await _db.Connection.UpdateAsync(existing);
        return existing.Id;
    }

    public async Task<Expense?> GetAsync(string id)
    {
        var e = await _db.Connection.FindAsync<Expense>(id);
        return e == null || e.IsDeleted ? null : e;
    }

    public async Task DeleteAsync(string id)
    {
        var e = await _db.Connection.FindAsync<Expense>(id);
        if (e == null || e.IsDeleted) return;
        e.IsDeleted = true;
        e.Touch();
        await _db.Connection.UpdateAsync(e);
    }

    public async Task<ExpenseListResult> ListAsync(ExpenseQuery? q = null)
    {
        q ??= new ExpenseQuery();
        var sql = "SELECT * FROM Expenses WHERE IsDeleted = 0";
        var args = new List<object>();
        if (q.From.HasValue) { sql += " AND Date >= ?"; args.Add(q.From.Value.Date); }
        if (q.To.HasValue) { sql += " AND Date <= ?"; args.Add(q.To.Value.Date); }
        sql += q.NewestFirst ? " ORDER BY Date DESC, CreatedAt DESC" : " ORDER BY Date ASC, CreatedAt ASC";
        var rows = await _db.Connection.QueryAsync<Expense>(sql, args.ToArray());

        var needle = TextTools.NormalizeForSearch(q.Search);
        if (needle.Length > 0)
            rows = rows.Where(e => TextTools.NormalizeForSearch(e.Title).Contains(needle) ||
                                   TextTools.NormalizeForSearch(e.Notes).Contains(needle)).ToList();
        return new ExpenseListResult { Items = rows, Total = rows.Sum(e => e.Amount) };
    }

    public Task<long> TotalAsync() =>
        _db.Connection.ExecuteScalarAsync<long>("SELECT COALESCE(SUM(Amount), 0) FROM Expenses WHERE IsDeleted = 0");
}
