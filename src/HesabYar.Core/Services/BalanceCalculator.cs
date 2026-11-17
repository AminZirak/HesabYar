using HesabYar.Core.Models;

namespace HesabYar.Core.Services;

/// <summary>
/// Balance of one person's account. Signed = invoices - payments (or receipts) for both sides:
///   Purchase: positive → we owe the wholesaler, negative → the wholesaler owes us.
///   Sales:    positive → the customer owes us,  negative → we owe the customer.
/// This is the single place where that rule lives; dashboard, lists and reports all use it.
/// </summary>
public readonly record struct BalanceInfo(PartySide Side, long Signed)
{
    public long Amount => Math.Abs(Signed);

    public BalanceStatus Status
    {
        get
        {
            if (Signed == 0) return BalanceStatus.Settled;
            var positive = Signed > 0;
            return Side == PartySide.Purchase
                ? (positive ? BalanceStatus.WeOwe : BalanceStatus.OwedToUs)
                : (positive ? BalanceStatus.OwedToUs : BalanceStatus.WeOwe);
        }
    }

    /// <summary>Short label shown next to a name.</summary>
    public string StatusText => Status switch
    {
        BalanceStatus.WeOwe => "ما بدهکاریم",
        BalanceStatus.OwedToUs => "ما طلبکاریم",
        _ => "تسویه‌شده"
    };

    /// <summary>Full sentence for the person's page.</summary>
    public string Sentence
    {
        get
        {
            var who = Side.PartyTitle();
            return Status switch
            {
                BalanceStatus.WeOwe => $"ما به {who} بدهکاریم",
                BalanceStatus.OwedToUs => $"{who} به ما بدهکار است",
                _ => "حساب تسویه شده است"
            };
        }
    }
}

public static class BalanceCalculator
{
    public static BalanceInfo Compute(PartySide side, long invoicesTotal, long paymentsTotal) =>
        new(side, checked(invoicesTotal - paymentsTotal));
}
