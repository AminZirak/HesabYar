using HesabYar.Core.Models;
using HesabYar.Core.Services;
using Xunit;

namespace HesabYar.Tests;

public class LedgerTests
{
    [Theory]
    [InlineData(PartySide.Purchase, 1000, 400, BalanceStatus.WeOwe, 600)]
    [InlineData(PartySide.Purchase, 400, 1000, BalanceStatus.OwedToUs, 600)]
    [InlineData(PartySide.Purchase, 500, 500, BalanceStatus.Settled, 0)]
    [InlineData(PartySide.Sales, 1000, 400, BalanceStatus.OwedToUs, 600)]
    [InlineData(PartySide.Sales, 400, 1000, BalanceStatus.WeOwe, 600)]
    [InlineData(PartySide.Sales, 0, 0, BalanceStatus.Settled, 0)]
    public void Balance_follows_the_spec(PartySide side, long inv, long pay, BalanceStatus status, long amount)
    {
        var b = BalanceCalculator.Compute(side, inv, pay);
        Assert.Equal(status, b.Status);
        Assert.Equal(amount, b.Amount);
    }

    [Fact]
    public async Task Party_balance_ignores_deleted_documents_and_other_parties()
    {
        using var e = await TestEnv.CreateAsync();
        var a = await e.AddParty("الف");
        var b = await e.AddParty("ب");
        await e.AddDoc(DocKind.PurchaseInvoice, a, 1_000_000);
        var inv2 = await e.AddDoc(DocKind.PurchaseInvoice, a, 500_000);
        await e.AddDoc(DocKind.Payment, a, 300_000);
        await e.AddDoc(DocKind.PurchaseInvoice, b, 9_999);

        var bal = await e.Ledger.GetPartyBalanceAsync(a, PartySide.Purchase);
        Assert.Equal(1_200_000, bal.Signed);
        Assert.Equal(BalanceStatus.WeOwe, bal.Status);

        await e.Docs.DeleteAsync(DocKind.PurchaseInvoice, inv2);
        bal = await e.Ledger.GetPartyBalanceAsync(a, PartySide.Purchase);
        Assert.Equal(700_000, bal.Signed);
    }

    [Fact]
    public async Task Same_person_can_be_wholesaler_and_customer_with_separate_books()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.AddParty("علی", PartySide.Purchase);
        await e.Parties.AddRoleAsync(id, PartySide.Sales);
        await e.AddDoc(DocKind.PurchaseInvoice, id, 100);
        await e.AddDoc(DocKind.SalesInvoice, id, 250);

        Assert.Equal(1, await e.CountAsync("Parties"));
        Assert.Equal(2, await e.CountAsync("PartyRoles"));
        Assert.Equal(100, (await e.Ledger.GetPartyBalanceAsync(id, PartySide.Purchase)).Signed);
        Assert.Equal(250, (await e.Ledger.GetPartyBalanceAsync(id, PartySide.Sales)).Signed);
    }

    [Fact]
    public async Task Side_summary_matches_party_list()
    {
        using var e = await TestEnv.CreateAsync();
        var a = await e.AddParty("الف", PartySide.Sales);
        var b = await e.AddParty("ب", PartySide.Sales);
        var c = await e.AddParty("ج", PartySide.Sales);
        await e.AddDoc(DocKind.SalesInvoice, a, 1000);
        await e.AddDoc(DocKind.SalesInvoice, b, 1000);
        await e.AddDoc(DocKind.Receipt, b, 1500); // we owe b 500
        await e.AddDoc(DocKind.SalesInvoice, c, 300);
        await e.AddDoc(DocKind.Receipt, c, 300); // settled

        var s = await e.Ledger.GetSideSummaryAsync(PartySide.Sales);
        Assert.Equal(3, s.PartyCount);
        Assert.Equal(1000, s.OwedToUsTotal);
        Assert.Equal(500, s.WeOweTotal);
        Assert.Equal(1, s.OwedToUsParties);
        Assert.Equal(1, s.WeOweParties);
        Assert.Equal(1, s.SettledParties);

        var list = await e.Parties.GetListAsync(PartySide.Sales);
        Assert.Equal(s.OwedToUsTotal, list.Where(i => i.Balance.Status == BalanceStatus.OwedToUs).Sum(i => i.Balance.Amount));
        Assert.Equal(s.WeOweTotal, list.Where(i => i.Balance.Status == BalanceStatus.WeOwe).Sum(i => i.Balance.Amount));
    }
}
