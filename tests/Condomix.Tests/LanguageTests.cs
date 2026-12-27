using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Condomix.Tests;

[Collection("app")]
public class LanguageTests(App app)
{
    [Theory]
    [InlineData("en", "The shares of the units add up to 500 and must add up to 1000.", "Current account")]
    [InlineData("en-GB,en;q=0.9,pt;q=0.8", "The shares of the units add up to 500 and must add up to 1000.", "Current account")]
    [InlineData("pt", "As permilagens das frações somam 500 e têm de somar 1000.", "Conta à ordem")]
    [InlineData("fr", "As permilagens das frações somam 500 e têm de somar 1000.", "Conta à ordem")]
    public async Task Answers_follow_the_language_of_each_request(string language, string refusal, string account)
    {
        var (client, _) = await app.NewCompany();
        var building = (await client.Post("/buildings", new { name = "Edifício", address = "Rua", postalCode = "1000-001", city = "Lisboa", nif = "501964843", iban = "PT50000201231234567890154", dueDay = 8 })).GetProperty("id").GetGuid();
        await client.Post($"/buildings/{building}/units", new { label = "A", type = "Apartment", permilage = 500 });
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        var response = await client.PostAsJsonAsync($"/api/buildings/{building}/budgets", new { year = 2026, fromMonth = 1, annualAmount = 1200, reservePercent = 10 });
        Assert.Equal(refusal, (await response.Content.ReadFromJsonAsync<JsonElement>()).Text("detail"));
        Assert.Contains((await client.Get("/chart-of-accounts")).EnumerateArray(), a => a.Text("name") == account && !a.TryGetProperty("portuguese", out _));
    }

    [Fact]
    public async Task Records_stay_in_Portuguese()
    {
        var s = await Sample.Create(app);
        s.Staff.DefaultRequestHeaders.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));
        await s.Issue();
        var owner = await s.SignInOwner(app, s.OwnerA);
        Assert.Contains("\"Quota 01/2026\"", (await owner.Get("/my/accounts")).GetRawText());
    }

    [Fact]
    public async Task The_copy_of_personal_data_can_be_in_English()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        await s.Pay(s.UnitA, 10);
        var data = await (await s.SignInOwner(app, s.OwnerA)).Get("/my/data?lang=en");
        Assert.Equal("Bruno", data.Text("name"));
        Assert.Equal("Edifício, A", Assert.Single(data.GetProperty("payments").EnumerateArray()).Text("unit"));
        // Every Portuguese name has an English one.
        var portuguese = Names(await s.Staff.Get($"/people/{s.OwnerA}/data")).Except(["nif", "email"]);
        Assert.Empty(portuguese.Intersect(Names(data)));
    }

    private static IEnumerable<string> Names(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().SelectMany(p => Names(p.Value).Prepend(p.Name)),
        JsonValueKind.Array => e.EnumerateArray().SelectMany(Names),
        _ => [],
    };
}
