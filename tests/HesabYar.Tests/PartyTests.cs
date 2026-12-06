using HesabYar.Core.Infrastructure;
using HesabYar.Core.Models;
using HesabYar.Core.Services;
using Xunit;

namespace HesabYar.Tests;

public class PartyTests
{
    [Fact]
    public void Validation_rules()
    {
        Assert.NotNull(PartyValidator.Validate(new PartyInput { Name = "  " }));
        Assert.Null(PartyValidator.Validate(new PartyInput { Name = "علی" }));
        Assert.Null(PartyValidator.Validate(new PartyInput { Name = "علی", Mobile = "۰۹۱۲۱۲۳۴۵۶۷" }));
        Assert.NotNull(PartyValidator.Validate(new PartyInput { Name = "علی", Mobile = "0912abc4567" }));
        Assert.NotNull(PartyValidator.Validate(new PartyInput { Name = "علی", Mobile = "123" }));
        Assert.Null(PartyValidator.Validate(new PartyInput { Name = "علی", NationalId = "0012345678" }));
        Assert.NotNull(PartyValidator.Validate(new PartyInput { Name = "علی", NationalId = "123" }));
    }

    [Fact]
    public async Task Create_requires_name_and_stores_latin_digits()
    {
        using var e = await TestEnv.CreateAsync();
        await Assert.ThrowsAsync<UserException>(() => e.Parties.CreateAsync(new PartyInput { Name = "" }, PartySide.Purchase));

        var id = await e.Parties.CreateAsync(new PartyInput { Name = " علی ", Mobile = "۰۹۱۲۱۲۳۴۵۶۷" }, PartySide.Purchase);
        var p = await e.Parties.GetAsync(id);
        Assert.Equal("علی", p!.Name);
        Assert.Equal("09121234567", p.Mobile);
        Assert.NotEqual(p.CreatedAt, default);
    }

    [Fact]
    public async Task Search_matches_name_and_mobile_with_arabic_variants()
    {
        using var e = await TestEnv.CreateAsync();
        await e.Parties.CreateAsync(new PartyInput { Name = "علی رضایی", Mobile = "09121234567" }, PartySide.Purchase);
        await e.AddParty("حسین کریمی");

        Assert.Single(await e.Parties.GetListAsync(PartySide.Purchase, "علي")); // Arabic yeh
        Assert.Single(await e.Parties.GetListAsync(PartySide.Purchase, "1234567"));
        Assert.Equal(2, (await e.Parties.GetListAsync(PartySide.Purchase)).Count);
        Assert.Empty(await e.Parties.GetListAsync(PartySide.Sales)); // other side is separate
    }

    [Fact]
    public async Task Update_changes_data_and_bumps_revision()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.AddParty("قدیم");
        await e.Parties.UpdateAsync(new PartyInput { Id = id, Name = "جدید", Address = "تهران" });
        var p = await e.Parties.GetAsync(id);
        Assert.Equal("جدید", p!.Name);
        Assert.Equal("تهران", p.Address);
        Assert.Equal(2, p.Revision);
    }

    [Fact]
    public async Task Person_without_records_is_really_removed()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.AddParty("بدون سابقه");
        Assert.Equal(RemoveResult.Deleted, await e.Parties.RemoveAsync(id, PartySide.Purchase));
        Assert.Null(await e.Parties.GetAsync(id));
        Assert.Empty(await e.Parties.GetListAsync(PartySide.Purchase, null, includeInactive: true));
    }

    [Fact]
    public async Task Person_with_records_is_only_deactivated_and_history_survives()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.AddParty("دارای سابقه");
        await e.AddDoc(DocKind.PurchaseInvoice, id, 5000);

        Assert.Equal(RemoveResult.Deactivated, await e.Parties.RemoveAsync(id, PartySide.Purchase));
        Assert.Empty(await e.Parties.GetListAsync(PartySide.Purchase));
        var all = await e.Parties.GetListAsync(PartySide.Purchase, null, includeInactive: true);
        Assert.Single(all);
        Assert.False(all[0].IsActive);
        Assert.Equal(5000, all[0].Balance.Signed);

        await e.Parties.ReactivateAsync(id, PartySide.Purchase);
        Assert.Single(await e.Parties.GetListAsync(PartySide.Purchase));
    }

    [Fact]
    public async Task Removing_one_role_keeps_person_for_the_other_side()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.AddParty("هر دو", PartySide.Purchase);
        await e.Parties.AddRoleAsync(id, PartySide.Sales);
        await e.Parties.RemoveAsync(id, PartySide.Purchase);
        Assert.NotNull(await e.Parties.GetAsync(id));
        Assert.Single(await e.Parties.GetListAsync(PartySide.Sales));
        Assert.Empty(await e.Parties.GetListAsync(PartySide.Purchase));

        // can be re-added on the first side later without breaking the unique role index
        await e.Parties.AddRoleAsync(id, PartySide.Purchase);
        Assert.Single(await e.Parties.GetListAsync(PartySide.Purchase));
    }

    [Fact]
    public async Task Finds_same_name_person_without_role()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.AddParty("مشترک", PartySide.Sales);
        var found = await e.Parties.FindSameNameWithoutRoleAsync("مشترک", PartySide.Purchase);
        Assert.Equal(id, found?.Id);
        Assert.Null(await e.Parties.FindSameNameWithoutRoleAsync("مشترک", PartySide.Sales));
    }
}

public class DeactivateTests
{
    [Fact]
    public async Task Deactivate_hides_person_but_keeps_everything_even_without_records()
    {
        using var e = await TestEnv.CreateAsync();
        var id = await e.AddParty("بدون سابقه", PartySide.Purchase);
        await e.Parties.DeactivateAsync(id, PartySide.Purchase);
        Assert.Empty(await e.Parties.GetListAsync(PartySide.Purchase));
        Assert.Single(await e.Parties.GetListAsync(PartySide.Purchase, null, true));
        Assert.Equal(1, await e.CountAsync("Parties"));          // not deleted

        await e.Parties.ReactivateAsync(id, PartySide.Purchase);
        Assert.Single(await e.Parties.GetListAsync(PartySide.Purchase));
    }
}
