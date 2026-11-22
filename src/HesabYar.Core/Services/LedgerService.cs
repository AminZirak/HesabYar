using HesabYar.Core.Data;
using HesabYar.Core.Models;

namespace HesabYar.Core.Services;

public readonly record struct SideTotals(int InvoiceCount, long InvoiceTotal, int PaymentCount, long PaymentTotal)
{
    public static SideTotals Empty => new(0, 0, 0, 0);
}

public sealed class SideSummary
{
    public PartySide Side { get; init; }
    public int PartyCount { get; init; }
    public int InvoiceCount { get; init; }
    public long InvoiceTotal { get; init; }
    public int PaymentCount { get; init; }
    public long PaymentTotal { get; init; }

    /// <summary>Sum of what we owe, over all persons whose balance says "we owe".</summary>
    public long WeOweTotal { get; init; }
    public long OwedToUsTotal { get; init; }
    public int WeOweParties { get; init; }
    public int OwedToUsParties { get; init; }
    public int SettledParties { get; init; }
}

/// <summary>Business-wide totals. Profit = sales invoices − purchase invoices − expenses.</summary>
public sealed class Overview
{
    public int PurchaseCount { get; init; }
    public long PurchaseTotal { get; init; }
    public int SalesCount { get; init; }
    public long SalesTotal { get; init; }
    public int ExpenseCount { get; init; }
    public long ExpenseTotal { get; init; }
    public long Profit => SalesTotal - PurchaseTotal - ExpenseTotal;
}

/// <summary>Aggregate queries. Every balance in the app is produced through <see cref="BalanceCalculator"/>.</summary>
public sealed class LedgerService
{
    private readonly Database _db;

    public LedgerService(Database db)
    {
        _db = db;
    }

    private sealed class TotalRow
    {
        public string PartyId { get; set; } = "";
        public int Cnt { get; set; }
        public long Total { get; set; }
    }

    private async Task<List<TotalRow>> QueryTotalsAsync(DocKind kind, DateTime? from, DateTime? to, DateTime? before = null)
    {
        var sql = $"SELECT PartyId, COUNT(*) AS Cnt, COALESCE(SUM(Amount), 0) AS Total FROM {kind.TableName()} WHERE IsDeleted = 0";
        var args = new List<object>();
        if (from.HasValue) { sql += " AND Date >= ?"; args.Add(from.Value.Date); }
        if (to.HasValue) { sql += " AND Date <= ?"; args.Add(to.Value.Date); }
        if (before.HasValue) { sql += " AND Date < ?"; args.Add(before.Value.Date); }
        sql += " GROUP BY PartyId";
        return await _db.Connection.QueryAsync<TotalRow>(sql, args.ToArray());
    }

    /// <summary>Invoice and payment/receipt totals per person for one side, optionally within a date range.</summary>
    public async Task<Dictionary<string, SideTotals>> GetTotalsAsync(PartySide side, DateTime? from = null, DateTime? to = null)
    {
        var inv = await QueryTotalsAsync(side.InvoiceKind(), from, to);
        var pay = await QueryTotalsAsync(side.PaymentKind(), from, to);
        var result = new Dictionary<string, SideTotals>();
        foreach (var r in inv)
            result[r.PartyId] = new SideTotals(r.Cnt, r.Total, 0, 0);
        foreach (var r in pay)
        {
            result.TryGetValue(r.PartyId, out var t);
            result[r.PartyId] = t with { PaymentCount = r.Cnt, PaymentTotal = r.Total };
        }
        return result;
    }

    /// <summary>Totals of one person before a given date (opening balance for statements).</summary>
    public async Task<SideTotals> GetTotalsBeforeAsync(string partyId, PartySide side, DateTime before)
    {
        async Task<(int, long)> One(DocKind kind)
        {
            var rows = await _db.Connection.QueryAsync<TotalRow>(
                $"SELECT PartyId, COUNT(*) AS Cnt, COALESCE(SUM(Amount), 0) AS Total FROM {kind.TableName()} " +
                "WHERE IsDeleted = 0 AND PartyId = ? AND Date < ? GROUP BY PartyId", partyId, before.Date);
            var r = rows.FirstOrDefault();
            return r == null ? (0, 0L) : (r.Cnt, r.Total);
        }
        var (ic, it) = await One(side.InvoiceKind());
        var (pc, pt) = await One(side.PaymentKind());
        return new SideTotals(ic, it, pc, pt);
    }

    public async Task<SideTotals> GetPartyTotalsAsync(string partyId, PartySide side)
    {
        var all = await GetTotalsAsync(side);
        return all.TryGetValue(partyId, out var t) ? t : SideTotals.Empty;
    }

    public async Task<BalanceInfo> GetPartyBalanceAsync(string partyId, PartySide side)
    {
        var t = await GetPartyTotalsAsync(partyId, side);
        return BalanceCalculator.Compute(side, t.InvoiceTotal, t.PaymentTotal);
    }

    public async Task<Overview> GetOverviewAsync()
    {
        async Task<(int, long)> Sum(string table)
        {
            var rows = await _db.Connection.QueryAsync<TotalRow>(
                $"SELECT '' AS PartyId, COUNT(*) AS Cnt, COALESCE(SUM(Amount), 0) AS Total FROM {table} WHERE IsDeleted = 0");
            var r = rows.First();
            return (r.Cnt, r.Total);
        }
        var (pc, pt) = await Sum("PurchaseInvoices");
        var (sc, st) = await Sum("SalesInvoices");
        var (ec, et) = await Sum("Expenses");
        return new Overview { PurchaseCount = pc, PurchaseTotal = pt, SalesCount = sc, SalesTotal = st, ExpenseCount = ec, ExpenseTotal = et };
    }

    public async Task<SideSummary> GetSideSummaryAsync(PartySide side)
    {
        var totals = await GetTotalsAsync(side);
        var roleCount = await _db.Connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM PartyRoles WHERE Role = ? AND IsDeleted = 0", (int)side.Role());

        int ic = 0, pc = 0, weOweParties = 0, owedParties = 0, settled = 0;
        long it = 0, pt = 0, weOwe = 0, owed = 0;
        foreach (var t in totals.Values)
        {
            ic += t.InvoiceCount; it += t.InvoiceTotal;
            pc += t.PaymentCount; pt += t.PaymentTotal;
            var b = BalanceCalculator.Compute(side, t.InvoiceTotal, t.PaymentTotal);
            switch (b.Status)
            {
                case BalanceStatus.WeOwe: weOwe += b.Amount; weOweParties++; break;
                case BalanceStatus.OwedToUs: owed += b.Amount; owedParties++; break;
                default: settled++; break;
            }
        }
        var partyCount = Math.Max(roleCount, totals.Count);
        return new SideSummary
        {
            Side = side,
            PartyCount = partyCount,
            InvoiceCount = ic, InvoiceTotal = it,
            PaymentCount = pc, PaymentTotal = pt,
            WeOweTotal = weOwe, OwedToUsTotal = owed,
            WeOweParties = weOweParties, OwedToUsParties = owedParties,
            SettledParties = Math.Max(0, partyCount - weOweParties - owedParties)
        };
    }
}
