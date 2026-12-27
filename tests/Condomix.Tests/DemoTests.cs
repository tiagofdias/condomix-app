using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;

namespace Condomix.Tests;

public class DemoApp : App
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Demo", "true");
    }
}

// In the same collection, so two apps never create the shared database role at the same moment.
[Collection("app")]
public class DemoTests(DemoApp app) : IClassFixture<DemoApp>
{
    private async Task<HttpClient> Visit(bool asOwner = false, string language = "pt")
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.Add(new StringWithQualityHeaderValue(language));
        await client.Post("/demo", new { key = (await client.Post("/demo/prepare")).Text("key"), asOwner });
        return client;
    }

    [Fact]
    public async Task Each_visitor_has_a_separate_copy_in_their_language()
    {
        var (one, two) = (await Visit(), await Visit(language: "en"));
        Assert.Equal("Administração Exemplo", (await one.Get("/account/me")).Text("companyName"));
        Assert.Equal("Example Management", (await two.Get("/account/me")).Text("companyName"));
        var mine = (await one.Get("/buildings")).EnumerateArray().Select(b => b.Id()).ToList();
        var theirs = (await two.Get("/buildings")).EnumerateArray().Select(b => b.Id()).ToList();
        Assert.Equal((2, 2), (mine.Count, theirs.Count));
        Assert.Empty(mine.Intersect(theirs));
        Assert.Equal(HttpStatusCode.NotFound, (await two.GetAsync($"/api/buildings/{mine[0]}")).StatusCode);
    }

    [Fact]
    public async Task A_visitor_can_switch_between_the_management_and_the_owner()
    {
        var client = await Visit();
        await client.Post("/demo/switch");
        var owner = await client.Get("/account/me");
        Assert.Equal(("Owner", true), (owner.Text("role"), owner.GetProperty("demo").GetBoolean()));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/buildings")).StatusCode);
        await client.Post("/demo/switch");
        Assert.Equal("Admin", (await client.Get("/account/me")).Text("role"));
        Assert.Equal("Owner", (await (await Visit(asOwner: true)).Get("/account/me")).Text("role"));
    }

    [Fact]
    public async Task It_takes_no_accounts_and_no_large_files()
    {
        var client = await Visit();
        await client.Refused("/auth/register", new { companyName = "Empresa", nif = App.Nif(1), fullName = "Alice", email = "a@exemplo.pt", password = App.Password });
        Assert.Contains("1 MB", await client.Refused("/buildings", new { name = new string('a', 1_100_000) }, 413));
    }

    [Fact]
    public async Task The_next_day_starts_empty()
    {
        var client = await Visit();
        app.Today.Date = app.Today.Date.AddDays(1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account/me")).StatusCode);
        await client.Refused("/demo", new { key = "000000000000", asOwner = false }, 404);
        // The browser still has the old session, and can start again with it.
        await client.Post("/demo", new { key = (await client.Post("/demo/prepare")).Text("key"), asOwner = false });
        Assert.Equal(2, (await client.Get("/buildings")).GetArrayLength());
    }
}

[Collection("app")]
public class NoDemoTests(App app)
{
    [Fact]
    public async Task Without_the_setting_there_is_no_demo()
    {
        var (client, _) = await app.NewCompany();
        Assert.False((await client.Get("/demo")).GetBoolean());
        Assert.False((await client.Get("/account/me")).GetProperty("demo").GetBoolean());
        foreach (var path in new[] { "/api/demo", "/api/demo/prepare", "/api/demo/switch" })
            Assert.Contains((await client.PostAsJsonAsync(path, new { key = "a", asOwner = false })).StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
    }

    [Fact]
    public async Task A_demo_never_starts_on_a_database_with_accounts()
    {
        await app.NewCompany();
        var settings = new Microsoft.Extensions.Configuration.ConfigurationBuilder();
        Microsoft.Extensions.Configuration.MemoryConfigurationBuilderExtensions.AddInMemoryCollection(settings, new Dictionary<string, string?> { ["Demo"] = "true", ["ConnectionStrings:Database"] = app.ConnectionString });
        var demo = new Condomix.Api.Data.Demo(settings.Build(), new Condomix.Api.Finance.LisbonClock(app.Today));
        await Assert.ThrowsAsync<InvalidOperationException>(demo.EraseYesterday);
    }
}
