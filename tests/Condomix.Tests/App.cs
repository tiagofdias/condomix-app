using System.Net.Http.Json;
using System.Text.Json;

using Condomix.Api.Finance;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Condomix.Tests;

/// <summary>The real app on a real PostgreSQL database that is created for the run and dropped after it.</summary>
public class App : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string JobKey = "test-job-key", Password = "uma frase longa";
    private static readonly string DatabaseServer = Environment.GetEnvironmentVariable("TEST_DATABASE") ?? "Host=localhost;Username=condomix;Password=condomix";
    private readonly string name = $"condomix_test_{Guid.NewGuid():N}";
    private int companies;

    public string ConnectionString => $"{DatabaseServer};Database={name}";
    public Today Today { get; } = new();
    public Outbox Outbox { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Database", ConnectionString);
        builder.UseSetting("Jobs:Key", JobKey);
        builder.UseSetting("RateLimit:AuthPerMinute", "100000");
        builder.UseSetting("Email:Key", "test-key");
        builder.UseSetting("Email:From", "envio@exemplo.pt");
        builder.UseSetting("AppUrl", "https://condomix.example/");
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton(new LisbonClock(Today));
            s.AddHttpClient("email").ConfigurePrimaryHttpMessageHandler(() => Outbox);
        });
    }

    public async Task InitializeAsync() => await OnServer($"CREATE DATABASE {name}");

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await OnServer($"DROP DATABASE {name} WITH (FORCE)");
    }

    private static async Task OnServer(string sql)
    {
        await using var source = NpgsqlDataSource.Create($"{DatabaseServer};Database=postgres");
        await using var command = source.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<(HttpClient Client, string Email)> NewCompany()
    {
        var number = Interlocked.Increment(ref companies);
        var client = CreateClient();
        var email = $"admin{number}@exemplo.pt";
        (await client.PostAsJsonAsync("/api/auth/register", new { companyName = $"Empresa {number}", nif = Nif(number), fullName = "Alice", email, password = Password })).EnsureSuccessStatusCode();
        return (client, email);
    }

    public static string Nif(int number)
    {
        var digits = $"5{number:0000000}";
        var rest = digits.Select((c, i) => (c - '0') * (9 - i)).Sum() % 11;
        return digits + (rest < 2 ? 0 : 11 - rest);
    }
}

/// <summary>Stands in for the email service. It refuses addresses that start with "recusa".</summary>
public class Outbox : HttpMessageHandler
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<(string To, JsonElement Message)> sent = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.Equal("test-key", request.Headers.GetValues("api-key").Single());
        var message = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
        var to = message.GetProperty("to")[0].Text("email");
        if (to.StartsWith("recusa")) return new(System.Net.HttpStatusCode.BadRequest);
        sent.Enqueue((to, message));
        return new(System.Net.HttpStatusCode.Created);
    }

    // The factory drops handlers after a while; this one stays for the whole run.
    protected override void Dispose(bool disposing) { }

    public List<JsonElement> To(string email) => sent.Where(m => m.To == email).Select(m => m.Message).ToList();
    public async Task<JsonElement> Wait(string email, string subject)
    {
        for (var i = 0; i < 100; i++, await Task.Delay(50))
            if (To(email).LastOrDefault(m => m.Text("subject").Contains(subject)) is { ValueKind: JsonValueKind.Object } message) return message;
        throw new Xunit.Sdk.XunitException($"No email to {email} about {subject}.");
    }
}

public class Today : TimeProvider
{
    public DateOnly Date { get; set; } = new(2026, 3, 20);
    public override DateTimeOffset GetUtcNow() => new(Date.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
}

[CollectionDefinition("app")]
public class AppCollection : ICollectionFixture<App>;

public static class Http
{
    public static async Task<JsonElement> Get(this HttpClient client, string path)
    {
        var response = await client.GetAsync($"/api{path}");
        Assert.True(response.IsSuccessStatusCode, $"GET {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static async Task<JsonElement> Post(this HttpClient client, string path, object? body = null)
    {
        var response = await client.PostAsJsonAsync($"/api{path}", body ?? new { });
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"POST {path}: {(int)response.StatusCode} {text}");
        return text == "" ? default : JsonSerializer.Deserialize<JsonElement>(text);
    }

    public static async Task<string> Refused(this HttpClient client, string path, object body, int status = 400)
    {
        var response = await client.PostAsJsonAsync($"/api{path}", body);
        Assert.Equal(status, (int)response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        return text == "" ? "" : JsonSerializer.Deserialize<JsonElement>(text).GetProperty("detail").GetString()!;
    }

    public static Guid Id(this JsonElement e) => e.GetProperty("id").GetGuid();
    public static decimal Number(this JsonElement e, string name) => e.GetProperty(name).GetDecimal();
    public static string Text(this JsonElement e, string name) => e.GetProperty(name).GetString()!;
}

/// <summary>One building with two units: A has 600 permilage, B has 400. The budget is 1200 a year plus 10% reserve.</summary>
public record Sample(HttpClient Staff, Guid Building, Guid UnitA, Guid UnitB, Guid OwnerA, Guid OwnerB)
{
    // Monthly: A pays 60 + 6, B pays 40 + 4.
    public static async Task<Sample> Create(App app, bool budget = true)
    {
        var (client, email) = await app.NewCompany();
        var building = (await client.Post("/buildings", new { name = "Edifício", address = "Rua 1", postalCode = "4000-001", city = "Porto", nif = "900000007", iban = "PT50000201231234567890154", dueDay = 8 })).Id();
        var (a, b) = (await Unit("A", 600), await Unit("B", 400));
        var (ownerA, ownerB) = (await Owner(a, "Bruno", "bruno." + email), await Owner(b, "Carla", "carla." + email));
        if (budget) await client.Post($"/buildings/{building}/budgets", new { year = 2026, fromMonth = 1, annualAmount = 1200, reservePercent = 10 });
        return new(client, building, a, b, ownerA, ownerB);

        async Task<Guid> Unit(string label, int permilage) => (await client.Post($"/buildings/{building}/units", new { label, type = "Apartment", permilage })).Id();
        async Task<Guid> Owner(Guid unit, string name, string mail)
        {
            var person = (await client.Post("/people", new { name, email = mail })).Id();
            await client.Post($"/units/{unit}/owner", new { personId = person, from = "2020-01-01" });
            return person;
        }
    }

    public Task<JsonElement> Issue() => Staff.Post($"/buildings/{Building}/issue-quotas");
    public Task<JsonElement> Pay(Guid unit, decimal amount, string date = "2026-03-10") => Staff.Post("/payments", new { unitId = unit, date, amount, method = "Transfer" });
    public async Task<JsonElement> Account(Guid unit, Guid person) => (await Staff.Get($"/units/{unit}/accounts")).EnumerateArray().Single(a => a.GetProperty("personId").GetGuid() == person);
    public async Task<HttpClient> SignInOwner(App app, Guid person)
    {
        var path = (await Staff.Post($"/people/{person}/invite")).Text("path");
        var query = System.Web.HttpUtility.ParseQueryString(path.Split('?')[1]);
        var client = app.CreateClient();
        await client.Post("/auth/accept-invite", new { userId = query["id"], token = query["codigo"], password = App.Password });
        return client;
    }
}
