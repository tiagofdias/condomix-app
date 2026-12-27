using Condomix.Domain;

namespace Condomix.Tests;

[Collection("app")]
public class LateTests(App app)
{
    [Fact]
    public void Interest_is_simple_and_never_counts_a_day_twice()
    {
        var due = new DateOnly(2026, 1, 8);
        Assert.Equal(40m, DebtRules.Interest(1000, due, null, due.AddDays(365)));
        Assert.Equal(0m, DebtRules.Interest(1000, due, null, due));
        Assert.Equal(DebtRules.Interest(1000, due, null, due.AddDays(100)),
            DebtRules.Interest(1000, due, null, due.AddDays(60)) + DebtRules.Interest(1000, due, due.AddDays(60), due.AddDays(100)), 10);
    }

    [Fact]
    public async Task Interest_and_penalties_are_charged_paid_and_cancelled()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        var debt = $"/buildings/{s.Building}/debts/{s.UnitA}/{s.OwnerA}";
        // 66 € due on the 8th of January, February and March; today is 20 March: 66 × 4% × (71 + 40 + 12) / 365.
        Assert.Equal(0.89m, (await Debt()).Number("interest"));
        await s.Staff.Post($"{debt}/interest");
        await s.Staff.Refused($"{debt}/interest", new { });                          // nothing new today
        Assert.Equal(0m, (await Debt()).Number("interest"));
        await s.Staff.Refused($"{debt}/penalty", new { amount = 20, dueDate = "2026-03-20", reason = "" });
        await s.Staff.Post($"{debt}/penalty", new { amount = 20, dueDate = "2026-03-20", reason = "Assembleia de 10/01/2026, ponto 4" });
        Assert.Equal(218.89m, (await s.Account(s.UnitA, s.OwnerA)).Number("dueNow"));

        await s.Pay(s.UnitA, 218.89m);
        var penalty = (await s.Account(s.UnitA, s.OwnerA)).GetProperty("charges").EnumerateArray().Single(c => c.Text("kind") == "Penalty").Id();
        await s.Staff.Post($"/charges/{penalty}/reverse", new { reason = "Engano" });
        await s.Staff.Refused($"/charges/{penalty}/reverse", new { reason = "Outra vez" });
        var after = await s.Account(s.UnitA, s.OwnerA);
        Assert.Equal((0m, 20m), (after.Number("dueNow"), after.Number("credit")));
        var quota = after.GetProperty("charges").EnumerateArray().First(c => c.Text("kind") == "Quota").Id();
        await s.Staff.Refused($"/charges/{quota}/reverse", new { reason = "Não" });

        // The books agree: only the interest is income, and the owner has 20 € of credit.
        var report = await s.Staff.Get($"/buildings/{s.Building}/report/2026");
        Assert.Equal(0.89m, report.GetProperty("income").EnumerateArray().Single(i => i.Text("name").StartsWith("Juros e multas")).Number("amount"));
        Assert.Equal(20m, report.Number("ownersCredit"));
        Assert.Equal(0.89m, (await s.Staff.Get($"/buildings/{s.Building}/accounts/2026")).Number("chargedLate"));

        var stranger = await Sample.Create(app);
        await stranger.Staff.Refused($"/charges/{penalty}/reverse", new { reason = "x" }, 404);
        await stranger.Staff.Refused($"/buildings/{stranger.Building}/debts/{s.UnitA}/{s.OwnerA}/interest", new { }, 404);

        async Task<System.Text.Json.JsonElement> Debt() => (await s.Staff.Get($"/buildings/{s.Building}/debts")).EnumerateArray().Single(d => d.GetProperty("unitId").GetGuid() == s.UnitA);
    }

    [Fact]
    public async Task Owners_are_told_about_processes_every_six_months()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        var cases = $"/buildings/{s.Building}/cases";
        await s.Staff.Post(cases, new { kind = "Injunction", title = "Cobrança de quotas", startedOn = "2026-01-10", confidential = false, unitId = s.UnitA, personId = s.OwnerA });
        await s.Staff.Post(cases, new { kind = "Court", title = "Em segredo", startedOn = "2026-01-05", confidential = true });
        await s.Staff.Refused(cases, new { kind = "Court", title = "Trocado", startedOn = "2026-01-05", confidential = false, unitId = s.UnitA, personId = s.OwnerB });
        var item = (await s.Staff.Get(cases))[0];
        Assert.Equal("2026-01-10", item.Text("nextNotice"));
        await s.Staff.Post($"{cases}/{item.Id()}/events", new { date = "2026-02-01", text = "Notificação enviada." });
        await s.Staff.Post($"{cases}/{item.Id()}/informed", new { on = "2026-02-02" });
        Assert.Equal("2026-08-02", (await s.Staff.Get(cases))[0].Text("nextNotice"));
        Assert.True((await s.Staff.Get($"/buildings/{s.Building}/debts")).EnumerateArray().Single(d => d.GetProperty("unitId").GetGuid() == s.UnitA).GetProperty("hasCase").GetBoolean());

        var seen = Assert.Single((await (await s.SignInOwner(app, s.OwnerB)).Get("/my/cases")).EnumerateArray());
        Assert.Equal(("Cobrança de quotas", "Notificação enviada."), (seen.Text("title"), seen.GetProperty("events")[0].Text("text")));
        var stranger = await Sample.Create(app);
        await stranger.Staff.Refused($"/buildings/{stranger.Building}/cases/{item.Id()}/events", new { date = "2026-02-01", text = "x" }, 404);
        Assert.Empty((await (await stranger.SignInOwner(app, stranger.OwnerA)).Get("/my/cases")).EnumerateArray());
    }
}
