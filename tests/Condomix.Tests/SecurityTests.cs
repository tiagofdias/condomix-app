using System.Net.Http.Json;
using Npgsql;

namespace Condomix.Tests;

[Collection("app")]
public class SecurityTests(App app)
{
    [Fact]
    public async Task One_company_cannot_reach_another()
    {
        var (mine, theirs) = (await Sample.Create(app), await Sample.Create(app));
        await theirs.Issue();
        var payment = (await theirs.Pay(theirs.UnitA, 10)).Id();
        Assert.Single((await mine.Staff.Get("/buildings")).EnumerateArray());
        Assert.Equal(2, (await mine.Staff.Get("/people")).GetArrayLength());
        Assert.Empty((await mine.Staff.Get($"/units/{theirs.UnitA}/accounts")).EnumerateArray());
        foreach (var path in new[] { "", "/budgets", "/map/2026", "/debts", "/accounts/2026", "/expenses", "/bank", "/balances/2026", "/journal/2026", "/report/2026", "/assemblies", "/statements", "/insurance", "/documents", "/works", "/cases", "/incidents", "/maintenance", "/announcements", "/alerts" })
            Assert.Equal(404, (int)(await mine.Staff.GetAsync($"/api/buildings/{theirs.Building}{path}")).StatusCode);
        await mine.Staff.Refused("/payments", new { unitId = theirs.UnitA, date = "2026-03-01", amount = 10, method = "Cash" }, 404);
        await mine.Staff.Refused($"/payments/{payment}/reverse", new { reason = "x" }, 404);
        await mine.Staff.Refused($"/units/{mine.UnitA}/owner", new { personId = theirs.OwnerA, from = "2026-01-01" }, 404);
        await mine.Staff.Refused($"/people/{theirs.OwnerA}/invite", new { }, 404);
    }

    [Fact]
    public async Task The_database_separates_companies_without_the_app()
    {
        var (one, _) = (await Sample.Create(app), await Sample.Create(app));
        await using var source = NpgsqlDataSource.Create(app.ConnectionString);
        await using var connection = await source.OpenConnectionAsync();
        await Run("SET ROLE condomix_app");
        Assert.Equal(0L, await Scalar("""SELECT count(*) FROM "Units" """));
        var company = await Scalar($"""SELECT "CompanyId" FROM "AspNetUsers" WHERE "Email" = (SELECT "Email" FROM "AspNetUsers" LIMIT 1)""");
        await Run($"SELECT set_config('app.company_id', '{company}', false)");
        Assert.Equal(1L, await Scalar("""SELECT count(DISTINCT "CompanyId") FROM "Companies" c JOIN "AspNetUsers" u ON u."CompanyId" = c."Id" """));
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Run($"""INSERT INTO "People" ("Id","CompanyId","Name") VALUES (gen_random_uuid(), gen_random_uuid(), 'x')"""))).SqlState);
        foreach (var table in new[] { "Charges", "Payments", "Allocations", "Expenses", "ExpensePayments", "ManualEntries", "ManualLines", "Budgets", "BudgetShares", "AuditEntries" })
        {
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Run($"""UPDATE "{table}" SET "Id" = "Id" """))).SqlState);
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Run($"""DELETE FROM "{table}" """))).SqlState);
        }

        async Task Run(string sql) { await using var c = new NpgsqlCommand(sql, connection); await c.ExecuteNonQueryAsync(); }
        async Task<object?> Scalar(string sql) { await using var c = new NpgsqlCommand(sql, connection); return await c.ExecuteScalarAsync(); }
    }

    [Fact]
    public async Task Every_company_table_has_row_rules()
    {
        app.CreateClient();
        await using var source = NpgsqlDataSource.Create(app.ConnectionString);
        await using var command = source.CreateCommand("""
            SELECT coalesce(string_agg(c.relname, ', '), '') FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind = 'r' AND NOT (c.relrowsecurity AND c.relforcerowsecurity)
              AND c.relname NOT LIKE 'AspNetUser%' AND c.relname NOT IN ('DataProtectionKeys', '__EFMigrationsHistory')
            """);
        Assert.Equal("", await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Owners_see_only_their_own_units()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        var owner = await s.SignInOwner(app, s.OwnerA);
        var account = Assert.Single((await owner.Get("/my/accounts")).EnumerateArray());
        Assert.Equal(("A", 198m), (account.Text("unitLabel"), account.Number("dueNow")));
        await owner.Get($"/my/buildings/{s.Building}/accounts/2026");
        foreach (var path in new[] { "/buildings", "/people", "/team", $"/units/{s.UnitB}/accounts", $"/buildings/{s.Building}/debts" })
            Assert.Equal(403, (int)(await owner.GetAsync($"/api{path}")).StatusCode);
        await owner.Refused("/payments", new { unitId = s.UnitA, date = "2026-03-01", amount = 198, method = "Cash" }, 403);
        Assert.Equal(403, (int)(await s.Staff.GetAsync("/api/my/accounts")).StatusCode);

        // After selling, an owner still sees their own account, but not the building's new accounts.
        app.Today.Date = new(2026, 3, 20);
        var buyer = (await s.Staff.Post("/people", new { name = "Duarte" })).Id();
        await s.Staff.Post($"/units/{s.UnitA}/owner", new { personId = buyer, from = "2026-04-01" });
        Assert.Single((await owner.Get("/my/accounts")).EnumerateArray());
        Assert.Equal(404, (int)(await owner.GetAsync($"/api/my/buildings/{s.Building}/accounts/2026")).StatusCode);
    }

    [Fact]
    public async Task An_invite_works_once()
    {
        var s = await Sample.Create(app);
        var path = (await s.Staff.Post($"/people/{s.OwnerA}/invite")).Text("path");
        var query = System.Web.HttpUtility.ParseQueryString(path.Split('?')[1]);
        var body = new { userId = query["id"], token = query["codigo"], password = App.Password };
        var client = app.CreateClient();
        await client.Refused("/auth/accept-invite", body with { token = "x" });
        await client.Refused("/auth/accept-invite", body with { password = "curta" });
        await client.Post("/auth/accept-invite", body);
        await app.CreateClient().Refused("/auth/accept-invite", body);
        await s.Staff.Refused($"/people/{s.OwnerA}/invite", new { });
    }

    [Fact]
    public async Task Staff_cannot_manage_the_team()
    {
        var (admin, email) = await app.NewCompany();
        var path = (await admin.Post("/team", new { fullName = "Eva", email = "eva." + email, role = "Staff" })).Text("path");
        await admin.Refused("/team", new { fullName = "Rui", email = "rui." + email, role = "Owner" });
        var query = System.Web.HttpUtility.ParseQueryString(path.Split('?')[1]);
        var staff = app.CreateClient();
        await staff.Post("/auth/accept-invite", new { userId = query["id"], token = query["codigo"], password = App.Password });
        await staff.Get("/buildings");
        Assert.Equal(403, (int)(await staff.GetAsync("/api/team")).StatusCode);
    }

    [Fact]
    public async Task Signing_in_is_required_and_locks_after_five_wrong_passwords()
    {
        var (_, email) = await app.NewCompany();
        var client = app.CreateClient();
        Assert.Equal(401, (int)(await client.GetAsync("/api/buildings")).StatusCode);
        for (var i = 0; i < 5; i++) await client.Refused("/auth/login", new { email, password = "errada" }, 401);
        Assert.Contains("15 minutos", await client.Refused("/auth/login", new { email, password = App.Password }, 401));
    }

    [Fact]
    public async Task A_missing_field_is_a_bad_request() =>
        Assert.Equal(400, (int)(await app.CreateClient().PostAsJsonAsync("/api/auth/login", new { })).StatusCode);

    [Fact]
    public async Task Another_site_cannot_send_changes()
    {
        var (client, _) = await app.NewCompany();
        client.DefaultRequestHeaders.Add("Sec-Fetch-Site", "cross-site");
        Assert.Equal(403, (int)(await client.PostAsJsonAsync("/api/people", new { name = "x" })).StatusCode);
    }
}
