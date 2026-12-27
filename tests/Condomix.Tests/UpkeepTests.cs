using System.Text.Json;

namespace Condomix.Tests;

[Collection("app")]
public class UpkeepTests(App app)
{
    [Fact]
    public async Task An_owner_reports_an_incident_and_follows_the_answer()
    {
        var s = await Sample.Create(app);
        var stranger = await Sample.Create(app);
        var (owner, neighbour) = (await s.SignInOwner(app, s.OwnerA), await s.SignInOwner(app, s.OwnerB));
        Assert.Equal(404, (int)(await owner.PostAsync("/api/my/incidents", Form(("building", stranger.Building.ToString()), ("title", "x")))).StatusCode);
        var report = Form(("building", s.Building.ToString()), ("title", "Luz fundida"), ("description", "No 2.º andar."));
        report.Add(new ByteArrayContent([1, 2, 3]), "file", "foto.jpg");
        Assert.True((await owner.PostAsync("/api/my/incidents", report)).IsSuccessStatusCode);

        Assert.Equal(1, (await s.Staff.Get($"/buildings/{s.Building}/alerts")).GetProperty("newIncidents").GetInt32());
        var incident = (await s.Staff.Get($"/buildings/{s.Building}/incidents"))[0];
        Assert.Equal("Bruno", incident.Text("person"));
        await s.Staff.Refused($"/buildings/{s.Building}/documents/{incident.GetProperty("documentId").GetGuid()}/remove", new { });
        await s.Staff.Post($"/buildings/{s.Building}/incidents/{incident.Id()}/answer", new { status = "InProgress", text = "O eletricista vai amanhã." });
        await owner.Post($"/my/incidents/{incident.Id()}/notes", new { text = "Obrigado." });
        var mine = Assert.Single((await owner.Get("/my/incidents")).EnumerateArray());
        Assert.Equal(new[] { true, false }, mine.GetProperty("notes").EnumerateArray().Select(n => n.GetProperty("fromStaff").GetBoolean()));
        await s.Staff.Post($"/buildings/{s.Building}/incidents/{incident.Id()}/answer", new { status = "Solved" });
        await owner.Refused($"/my/incidents/{incident.Id()}/notes", new { text = "Outra vez" });

        Assert.Empty((await neighbour.Get("/my/incidents")).EnumerateArray());
        await neighbour.Refused($"/my/incidents/{incident.Id()}/notes", new { text = "x" }, 404);
        await stranger.Staff.Refused($"/buildings/{stranger.Building}/incidents/{incident.Id()}/answer", new { status = "Solved" }, 404);
    }

    [Fact]
    public async Task Maintenance_moves_to_the_next_date()
    {
        var s = await Sample.Create(app);
        var path = $"/buildings/{s.Building}/maintenance";
        await s.Staff.Refused(path, new { title = "Extintores", everyMonths = 0, nextOn = "2026-04-01" });
        await s.Staff.Post(path, new { title = "Extintores", everyMonths = 12, nextOn = "2026-04-01" });
        Assert.Equal(1, (await s.Staff.Get($"/buildings/{s.Building}/alerts")).GetProperty("dueMaintenance").GetInt32());
        var id = (await Task()).Id();
        Assert.Equal(400, (int)(await s.Staff.PostAsync($"/api{path}/{id}/done", Form(("date", "2026-03-21")))).StatusCode);
        Assert.True((await s.Staff.PostAsync($"/api{path}/{id}/done", Form(("date", "2026-03-15")))).IsSuccessStatusCode);
        Assert.True((await s.Staff.PostAsync($"/api{path}/{id}/done", Form(("date", "2025-03-10")))).IsSuccessStatusCode);
        Assert.Equal(("2027-03-15", 2), ((await Task()).Text("nextOn"), (await Task()).GetProperty("records").GetArrayLength()));
        Assert.Equal(404, (int)(await (await Sample.Create(app)).Staff.PostAsync($"/api{path}/{id}/done", Form(("date", "2026-03-15")))).StatusCode);

        async Task<JsonElement> Task() => (await s.Staff.Get(path))[0];
    }

    [Fact]
    public async Task Owners_read_the_announcements_of_their_building()
    {
        var s = await Sample.Create(app);
        var path = $"/buildings/{s.Building}/announcements";
        await s.Staff.Refused(path, new { title = "Água", text = "Corte.", until = "2026-03-19" });
        await s.Staff.Post(path, new { title = "Água", text = "Corte na segunda-feira.", until = "2026-03-20" });
        var owner = await s.SignInOwner(app, s.OwnerA);
        Assert.Equal("Água", Assert.Single((await owner.Get("/my/announcements")).EnumerateArray()).Text("title"));
        var stranger = await Sample.Create(app);
        Assert.Empty((await (await stranger.SignInOwner(app, stranger.OwnerA)).Get("/my/announcements")).EnumerateArray());
        await s.Staff.Post($"{path}/{(await s.Staff.Get(path))[0].Id()}/remove");
        Assert.Empty((await owner.Get("/my/announcements")).EnumerateArray());
    }

    private static MultipartFormDataContent Form(params (string Name, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
        return form;
    }
}
