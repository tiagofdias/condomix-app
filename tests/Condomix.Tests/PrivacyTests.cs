using Npgsql;

namespace Condomix.Tests;

[Collection("app")]
public class PrivacyTests(App app)
{
    [Fact]
    public async Task A_person_gets_a_copy_of_their_own_data()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        await s.Pay(s.UnitA, 10);
        await s.Staff.Post($"/buildings/{s.Building}/cases", new { title = "Público", kind = "Court", startedOn = "2026-01-10", unitId = s.UnitA, personId = s.OwnerA, confidential = false });
        await s.Staff.Post($"/buildings/{s.Building}/cases", new { title = "Segredo", kind = "Court", startedOn = "2026-01-10", unitId = s.UnitA, personId = s.OwnerA, confidential = true });
        var owner = await s.SignInOwner(app, s.OwnerA);
        var data = await owner.Get("/my/data");
        Assert.Equal("Bruno", data.Text("nome"));
        Assert.Equal("Edifício, A", Assert.Single(data.GetProperty("pagamentos").EnumerateArray()).Text("fração"));
        Assert.Equal("Público", Assert.Single(data.GetProperty("processos").EnumerateArray()).Text("assunto"));
        Assert.DoesNotContain("Carla", data.GetRawText());
        Assert.Equal(data.GetRawText(), (await s.Staff.Get($"/people/{s.OwnerA}/data")).GetRawText());

        Assert.Equal(403, (int)(await owner.GetAsync($"/api/people/{s.OwnerB}/data")).StatusCode);
        var stranger = await Sample.Create(app);
        Assert.Equal(404, (int)(await stranger.Staff.GetAsync($"/api/people/{s.OwnerA}/data")).StatusCode);
        await stranger.Staff.Refused($"/people/{s.OwnerA}/erase", new { }, 404);
    }

    [Fact]
    public async Task Erasing_keeps_only_what_the_records_need()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        var owner = await s.SignInOwner(app, s.OwnerA);
        var email = (await owner.Get("/account/me")).Text("email");
        var staff = (await s.Staff.Get("/account/me")).Text("email");
        Assert.NotEqual(0L, await Count(staff, $"""SELECT count(*) FROM "AuditEntries" WHERE "Changes"::text LIKE '%"{email}"%'"""));
        Assert.Contains("proprietária", await s.Staff.Refused($"/people/{s.OwnerA}/erase", new { }));
        app.Today.Date = new(2026, 3, 20);
        var buyer = (await s.Staff.Post("/people", new { name = "Duarte", email = "x" + email })).Id();
        await s.Staff.Post($"/units/{s.UnitA}/owner", new { personId = buyer, from = "2026-04-01" });
        Assert.Contains("por pagar", await s.Staff.Refused($"/people/{s.OwnerA}/erase", new { }));
        await s.Staff.Post("/payments", new { unitId = s.UnitA, personId = s.OwnerA, date = "2026-03-10", amount = 198, method = "Transfer" });
        Assert.True((await s.Staff.Post($"/people/{s.OwnerA}/erase")).GetProperty("kept").GetBoolean());

        var person = (await s.Staff.Get("/people")).EnumerateArray().Single(p => p.Id() == s.OwnerA);
        Assert.Equal(("Bruno", null, false), (person.Text("name"), person.GetProperty("email").GetString(), person.GetProperty("hasAccount").GetBoolean()));
        await app.CreateClient().Refused("/auth/login", new { email, password = App.Password }, 401);
        Assert.Equal(0L, await Count(staff, $"""SELECT count(*) FROM "AuditEntries" WHERE "Changes"::text LIKE '%"{email}"%'"""));
        Assert.Equal(2L, await Count(staff, $"""SELECT count(*) FROM "AuditEntries" WHERE "EntityId" = '{s.OwnerA}'"""));
        // The rest of the log stays.
        Assert.Equal(1L, await Count(staff, $"""SELECT count(*) FROM "AuditEntries" WHERE "EntityId" = '{buyer}' AND "Changes"::text LIKE '%Duarte%'"""));
    }

    [Fact]
    public async Task A_person_without_records_is_deleted()
    {
        var s = await Sample.Create(app);
        var person = (await s.Staff.Post("/people", new { name = "Engano" })).Id();
        Assert.False((await s.Staff.Post($"/people/{person}/erase")).GetProperty("kept").GetBoolean());
        Assert.DoesNotContain((await s.Staff.Get("/people")).EnumerateArray(), p => p.Id() == person);
    }

    /// <summary>Counts what one company has, because the row rules hide everything else.</summary>
    private async Task<object?> Count(string staff, string sql)
    {
        await using var source = NpgsqlDataSource.Create(app.ConnectionString);
        await using var connection = await source.OpenConnectionAsync();
        await using var command = new NpgsqlCommand($"""SELECT set_config('app.company_id', "CompanyId"::text, false) FROM "AspNetUsers" WHERE "Email" = '{staff}'""", connection);
        await command.ExecuteNonQueryAsync();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }
}
