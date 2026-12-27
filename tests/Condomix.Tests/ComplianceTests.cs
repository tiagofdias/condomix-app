namespace Condomix.Tests;

[Collection("app")]
public class ComplianceTests(App app)
{
    [Fact]
    public async Task An_owner_asks_for_the_declaration_and_it_never_changes_afterwards()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        var owner = await s.SignInOwner(app, s.OwnerA);
        await owner.Post($"/my/units/{s.UnitA}/statement");
        await owner.Refused($"/my/units/{s.UnitA}/statement", new { });              // already waiting
        await owner.Refused($"/my/units/{s.UnitB}/statement", new { }, 404);         // not theirs
        var request = (await s.Staff.Get($"/buildings/{s.Building}/statements"))[0];
        Assert.Equal(("2026-03-30", "Bruno"), (request.Text("deadline"), request.Text("person")));
        Assert.Equal(404, (int)(await owner.GetAsync($"/api/my/statements/{request.Id()}")).StatusCode);

        await s.Staff.Post($"/statements/{request.Id()}/issue");
        await s.Staff.Refused($"/statements/{request.Id()}/issue", new { });
        await s.Pay(s.UnitA, 198);
        var content = (await owner.Get($"/my/statements/{request.Id()}")).GetProperty("content");
        Assert.Equal((60m, 6m), (content.Number("monthlyQuota"), content.Number("monthlyReserve")));
        // Three months of 66, each as a quota and a reserve part.
        Assert.Equal((6, 198m), (content.GetProperty("debts").GetArrayLength(), content.GetProperty("debts").EnumerateArray().Sum(d => d.Number("amount"))));
        Assert.Equal(("2026-01-01", "2026-01-08"), (content.GetProperty("debts")[0].Text("createdOn"), content.GetProperty("debts")[0].Text("dueDate")));

        var other = await s.SignInOwner(app, s.OwnerB);
        Assert.Equal(404, (int)(await other.GetAsync($"/api/my/statements/{request.Id()}")).StatusCode);
        var stranger = await Sample.Create(app);
        await stranger.Staff.Refused($"/units/{s.UnitA}/statements", new { requestedOn = "2026-03-20" }, 404);
        Assert.Equal(404, (int)(await stranger.Staff.GetAsync($"/api/statements/{request.Id()}")).StatusCode);
    }

    [Fact]
    public async Task Missing_and_expired_insurance_is_shown()
    {
        var s = await Sample.Create(app);
        await Add("CommonParts", "2026-12-31");
        await Add("Unit", "2026-12-31", s.UnitA);
        await Add("Unit", "2026-03-19", s.UnitB);                                     // ended yesterday
        var before = await s.Staff.Get($"/buildings/{s.Building}/insurance");
        Assert.True(before.GetProperty("commonPartsCovered").GetBoolean());
        Assert.Equal("B", Assert.Single(before.GetProperty("uncoveredUnits").EnumerateArray()).GetString());
        await Add("WholeBuilding", "2026-03-20");                                     // the last day still counts
        Assert.Empty((await s.Staff.Get($"/buildings/{s.Building}/insurance")).GetProperty("uncoveredUnits").EnumerateArray());

        var stranger = await Sample.Create(app);
        await s.Staff.Refused($"/buildings/{s.Building}/insurance", new { coverage = "Unit", insurer = "X", number = "1", insuredAmount = 1, until = "2026-12-31", unitId = stranger.UnitA });
        await stranger.Staff.Refused($"/insurance/{before.GetProperty("policies")[0].Id()}/remove", new { }, 404);
        await s.Staff.Post($"/insurance/{before.GetProperty("policies")[0].Id()}/remove");

        Task Add(string coverage, string until, Guid? unit = null) => s.Staff.Post($"/buildings/{s.Building}/insurance", new { coverage, insurer = "Seguros Exemplo", number = "1", insuredAmount = 100000, until, unitId = unit });
    }
}
