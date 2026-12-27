using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Condomix.Tests;

[Collection("app")]
public class DocumentTests(App app)
{
    [Fact]
    public async Task Owners_see_only_shared_documents_of_their_building()
    {
        var s = await Sample.Create(app);
        var documents = $"/api/buildings/{s.Building}/documents";
        await Ok(await s.Staff.PostAsync(documents, File("Regulamento", "Regulation", "regulamento.pdf", shared: true)));
        await Ok(await s.Staff.PostAsync(documents, File("Contrato do elevador", "Contract", "contrato.pdf")));
        Assert.Equal(400, (int)(await s.Staff.PostAsync(documents, File("Página", "Other", "pagina.html"))).StatusCode);
        Assert.Equal(400, (int)(await s.Staff.PostAsync(documents, File("Grande", "Other", "grande.pdf", size: 10 * 1024 * 1024 + 1))).StatusCode);

        var all = (await s.Staff.Get($"/buildings/{s.Building}/documents")).EnumerateArray().ToList();
        Assert.Equal(2, all.Count);
        var contract = all.Single(d => d.Text("title").StartsWith("Contrato")).Id();
        var owner = await s.SignInOwner(app, s.OwnerA);
        var shared = Assert.Single((await owner.Get("/my/documents")).EnumerateArray());
        var file = await owner.GetAsync($"/api/my/documents/{shared.Id()}/file");
        Assert.Equal(("%PDF", "attachment", "application/octet-stream"), (await file.Content.ReadAsStringAsync(), file.Content.Headers.ContentDisposition!.DispositionType, file.Content.Headers.ContentType!.MediaType));
        Assert.Equal(404, (int)(await owner.GetAsync($"/api/my/documents/{contract}/file")).StatusCode);
        Assert.Equal(403, (int)(await owner.GetAsync($"{documents}/{contract}/file")).StatusCode);

        // A company cannot reach another one's document, not even through its own building.
        var stranger = await Sample.Create(app);
        Assert.Equal(404, (int)(await stranger.Staff.GetAsync($"{documents}/{contract}/file")).StatusCode);
        Assert.Equal(404, (int)(await stranger.Staff.GetAsync($"/api/buildings/{stranger.Building}/documents/{contract}/file")).StatusCode);
        Assert.Empty((await (await stranger.SignInOwner(app, stranger.OwnerA)).Get("/my/documents")).EnumerateArray());

        await Ok(await s.Staff.PutAsJsonAsync($"{documents}/{shared.Id()}", new { title = "Regulamento", category = "Regulation", date = "2026-01-01", sharedWithOwners = false }));
        Assert.Empty((await owner.Get("/my/documents")).EnumerateArray());
        await s.Staff.Post($"/buildings/{s.Building}/documents/{contract}/remove");
        Assert.Single((await s.Staff.Get($"/buildings/{s.Building}/documents")).EnumerateArray());
        // A building with documents is kept.
        Assert.True((await s.Staff.Post($"/buildings/{s.Building}/remove")).GetProperty("archived").GetBoolean());
    }

    [Fact]
    public async Task Big_works_need_three_quotes_from_different_companies()
    {
        var s = await Sample.Create(app);
        var works = $"/buildings/{s.Building}/works";
        await s.Staff.Post(works, new { title = "Cobertura", kind = "Extraordinary", fewerQuotesAllowed = false });
        var work = $"{works}/{(await Work()).Id()}";
        var suppliers = new List<Guid>();
        foreach (var name in new[] { "Um", "Dois", "Três" }) suppliers.Add((await s.Staff.Post("/suppliers", new { name })).Id());

        await Ok(await Quote(suppliers[0], "9000.50", "orcamento.pdf"));
        await Ok(await Quote(suppliers[1], "8000"));
        Assert.Equal(400, (int)(await Quote(suppliers[1], "7000")).StatusCode);
        Assert.Equal(1, (await Work()).GetProperty("missingQuotes").GetInt32());
        var cheapest = (await Work()).GetProperty("quotes")[0];
        Assert.Equal(8000m, cheapest.Number("amount"));
        await s.Staff.Refused($"{work}/quotes/{cheapest.Id()}/choose", new { });

        await Ok(await Quote(suppliers[2], "9500"));
        await s.Staff.Post($"{work}/quotes/{cheapest.Id()}/choose");
        var second = (await Work()).GetProperty("quotes")[1];
        await s.Staff.Post($"{work}/quotes/{second.Id()}/choose");
        Assert.Equal(second.Id(), (await Work()).GetProperty("quotes").EnumerateArray().Single(q => q.GetProperty("chosen").GetBoolean()).Id());
        await s.Staff.Refused($"{work}/quotes/{cheapest.Id()}/remove", new { });     // would leave two
        await s.Staff.Refused($"{work}/remove", new { });
        await s.Staff.Refused($"/buildings/{s.Building}/documents/{second.GetProperty("documentId").GetGuid()}/remove", new { });
        Assert.Equal(404, (int)(await (await Sample.Create(app)).Staff.PostAsync($"/api{work}/quotes", Form(("supplier", suppliers[0].ToString())))).StatusCode);

        async Task<JsonElement> Work() => (await s.Staff.Get(works))[0];
        Task<HttpResponseMessage> Quote(Guid supplier, string amount, string? file = null)
        {
            var form = Form(("supplier", supplier.ToString()), ("amount", amount), ("date", "2026-03-01"));
            if (file is not null) form.Add(new ByteArrayContent("%PDF"u8.ToArray()), "file", file);
            return s.Staff.PostAsync($"/api{work}/quotes", form);
        }
    }

    private static MultipartFormDataContent Form(params (string Name, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
        return form;
    }

    private static MultipartFormDataContent File(string title, string category, string name, bool shared = false, int size = 0)
    {
        var form = Form(("title", title), ("category", category), ("date", "2026-01-01"));
        if (shared) form.Add(new StringContent("on"), "shared");
        form.Add(new ByteArrayContent(size > 0 ? new byte[size] : Encoding.ASCII.GetBytes("%PDF")), "file", name);
        return form;
    }

    private static async Task Ok(HttpResponseMessage response) => Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
}
