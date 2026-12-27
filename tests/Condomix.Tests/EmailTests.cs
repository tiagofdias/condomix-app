using System.Text.Json;
using System.Text.RegularExpressions;

namespace Condomix.Tests;

[Collection("app")]
public class EmailTests(App app)
{
    [Fact]
    public async Task A_forgotten_password_is_replaced_with_the_link_from_the_email()
    {
        var (_, email) = await app.NewCompany();
        var client = app.CreateClient();
        for (var i = 0; i < 5; i++) await client.Refused("/auth/login", new { email, password = "errada" }, 401);
        await client.Post("/auth/forgot", new { email = "ninguem@exemplo.pt" });
        await client.Post("/auth/forgot", new { email });
        await client.Post("/auth/forgot", new { email });
        var (id, token) = LinkIn(await app.Outbox.Wait(email, "palavra-passe"));
        Assert.Empty(app.Outbox.To("ninguem@exemplo.pt"));

        await client.Refused("/auth/accept-invite", new { userId = id, token, password = "outra frase longa" });
        await client.Refused("/auth/new-password", new { userId = id, token = token + "x", password = "outra frase longa" });
        await client.Refused("/auth/new-password", new { userId = id, token, password = "curta" });
        await client.Post("/auth/new-password", new { userId = id, token, password = "outra frase longa" });
        await client.Get("/buildings");
        await app.CreateClient().Refused("/auth/new-password", new { userId = id, token, password = "terceira frase longa" });
        await app.CreateClient().Refused("/auth/login", new { email, password = App.Password }, 401);
        await app.CreateClient().Post("/auth/login", new { email, password = "outra frase longa" });
        // The second request came too soon.
        Assert.Single(app.Outbox.To(email));
    }

    [Fact]
    public async Task Staff_create_password_links_only_for_their_own_company()
    {
        var (s, stranger) = (await Sample.Create(app), await Sample.Create(app));
        await s.Staff.Refused($"/people/{s.OwnerA}/password-link", new { }, 404);
        var owner = await s.SignInOwner(app, s.OwnerA);
        var user = (await s.Staff.Get("/account/me")).Id();
        var ownerUser = (await owner.Get("/account/me")).Id();
        Assert.StartsWith($"/nova-palavra-passe?id={ownerUser}", (await s.Staff.Post($"/people/{s.OwnerA}/password-link")).Text("path"));
        Assert.StartsWith($"/nova-palavra-passe?id={user}", (await s.Staff.Post($"/team/{user}/password-link")).Text("path"));
        await s.Staff.Refused($"/team/{ownerUser}/password-link", new { }, 404);
        await stranger.Staff.Refused($"/people/{s.OwnerA}/password-link", new { }, 404);
        await stranger.Staff.Refused($"/team/{user}/password-link", new { }, 404);
        await owner.Refused($"/team/{user}/password-link", new { }, 403);
    }

    [Fact]
    public async Task Announcements_go_by_email_when_asked_and_within_the_limit()
    {
        var s = await Sample.Create(app);
        var staff = (await s.Staff.Get("/account/me")).Text("email");
        var path = $"/buildings/{s.Building}/announcements";
        Assert.Equal(0, (await s.Staff.Post(path, new { title = "Só no Condomix", text = "x" })).GetProperty("emailed").GetInt32());
        Assert.Empty(app.Outbox.To("bruno." + staff));
        await s.Staff.PutAsync($"/api/people/{s.OwnerB}", System.Net.Http.Json.JsonContent.Create(new { name = "Carla", email = "recusa." + staff }));
        var result = await s.Staff.Post(path, new { title = "Água", text = "Corte <b>amanhã</b>.", email = true });
        Assert.Equal((1, "Carla"), (result.GetProperty("emailed").GetInt32(), result.GetProperty("failed")[0].GetString()));
        var message = Assert.Single(app.Outbox.To("bruno." + staff));
        Assert.Equal(staff, message.GetProperty("replyTo").Text("email"));
        Assert.Contains("&lt;b&gt;", message.Text("htmlContent"));
        for (var i = 1; i < 50; i++) await s.Staff.Post(path, new { title = "x", text = "x", email = true });
        Assert.Contains("100 e-mails por dia", await s.Staff.Refused(path, new { title = "A mais", text = "x", email = true }));
        Assert.DoesNotContain((await s.Staff.Get(path)).EnumerateArray(), a => a.Text("title") == "A mais");
    }

    [Fact]
    public async Task A_notice_goes_by_email_to_the_chosen_owners_who_then_confirm_it()
    {
        var s = await Sample.Create(app);
        var staff = (await s.Staff.Get("/account/me")).Text("email");
        var id = await Meeting("2026-05-04");
        Assert.All((await s.Staff.Get($"/assemblies/{id}/email")).EnumerateArray(), p => Assert.False(p.GetProperty("before").GetBoolean()));
        await s.Staff.Refused($"/assemblies/{id}/email", new { people = Array.Empty<Guid>() });
        await s.Staff.Post($"/assemblies/{id}/email", new { people = new[] { s.OwnerA } });
        await s.Staff.Refused($"/assemblies/{id}/email", new { people = new[] { s.OwnerA } });
        var text = Assert.Single(app.Outbox.To("bruno." + staff)).Text("textContent");
        Assert.Contains("4 de maio de 2026, às 20:30", text);
        Assert.Contains("1. Contas", text);
        Assert.Contains("11 de maio de 2026", text);
        Assert.Empty(app.Outbox.To("carla." + staff));
        Assert.Equal("2026-03-20", (await s.Staff.Get($"/assemblies/{id}")).Text("noticeSentOn"));

        await s.Staff.Refused($"/assemblies/{id}/confirmed", new { personId = s.OwnerA, on = "2026-03-19" });
        await s.Staff.Refused($"/assemblies/{id}/confirmed", new { personId = s.OwnerB, on = "2026-03-20" }, 404);
        await s.Staff.Post($"/assemblies/{id}/confirmed", new { personId = s.OwnerA, on = "2026-03-20" });
        Assert.Equal("2026-03-20", Bruno(await s.Staff.Get($"/assemblies/{id}/email")).GetProperty("delivery").Text("confirmedOn"));
        Assert.True(Bruno(await s.Staff.Get($"/assemblies/{await Meeting("2026-06-01")}/email")).GetProperty("before").GetBoolean());
        await (await Sample.Create(app)).Staff.Refused($"/assemblies/{id}/email", new { people = new[] { s.OwnerA } }, 404);
        await s.Staff.Post($"/assemblies/{id}/remove");

        async Task<Guid> Meeting(string date) => (await s.Staff.Post($"/buildings/{s.Building}/assemblies", new { date, time = "20:30:00", place = "Átrio", secondCall = "WeekLater", items = new[] { new { title = "Contas", majority = "Simple" } } })).Id();
        static JsonElement Bruno(JsonElement list) => list.EnumerateArray().Single(p => p.Text("name") == "Bruno");
    }

    private static (string Id, string Token) LinkIn(JsonElement message)
    {
        var link = Regex.Match(message.Text("textContent"), @"https://condomix\.example/nova-palavra-passe\?id=(\S+?)&codigo=(\S+)");
        Assert.True(link.Success);
        return (link.Groups[1].Value, Uri.UnescapeDataString(link.Groups[2].Value));
    }
}
