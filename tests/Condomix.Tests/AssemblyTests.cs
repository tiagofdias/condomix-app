using System.Net.Http.Json;
using System.Text.Json;
using Condomix.Domain;

namespace Condomix.Tests;

[Collection("app")]
public class AssemblyTests(App app) : IDisposable
{
    public void Dispose() => app.Today.Date = new(2026, 3, 20);
    private static readonly DateOnly Day = new(2026, 3, 20);

    // Three owners: 1 has 500, 2 has 300, 3 has 200.
    private static Outcome Decide(Majority majority, bool secondCall, string one, string two, string three, DateOnly? informed = null, DateOnly? today = null)
    {
        Ballot Of(int n, decimal share, string vote) => new(new Guid(n, 0, 0, new byte[8]), share, !vote.StartsWith('-'),
            vote.TrimStart('-') switch { "yes" => VoteChoice.For, "no" => VoteChoice.Against, "blank" => VoteChoice.Abstain, _ => null }, informed);
        return Meetings.Decide(majority, secondCall, [Of(1, 500, one), Of(2, 300, two), Of(3, 200, three)], today ?? Day);
    }

    [Theory]
    [InlineData(Majority.Simple, false, "yes", "-", "-", Outcome.Rejected)]          // exactly half of the building is not a majority
    [InlineData(Majority.Simple, false, "yes", "no", "yes", Outcome.Approved)]
    [InlineData(Majority.Simple, false, "-", "yes", "-", Outcome.Rejected)]
    [InlineData(Majority.Simple, true, "-", "yes", "-", Outcome.Approved)]           // enough on the second call: 300 of 300 present
    [InlineData(Majority.Simple, true, "-", "-", "yes", Outcome.NoQuorum)]           // 200 is under a quarter
    [InlineData(Majority.Simple, true, "-", "yes", "blank", Outcome.Approved)]
    [InlineData(Majority.TwoThirds, false, "yes", "no", "no", Outcome.Rejected)]
    [InlineData(Majority.TwoThirds, false, "yes", "no", "yes", Outcome.Approved)]
    [InlineData(Majority.Innovation, false, "yes", "-", "yes", Outcome.Approved)]
    [InlineData(Majority.NoOpposition, false, "yes", "blank", "yes", Outcome.Approved)]
    [InlineData(Majority.NoOpposition, false, "yes", "no", "yes", Outcome.Rejected)]
    [InlineData(Majority.Unanimous, false, "yes", "yes", "yes", Outcome.Approved)]
    [InlineData(Majority.Unanimous, false, "yes", "yes", "blank", Outcome.Rejected)]
    [InlineData(Majority.Unanimous, false, "yes", "yes", "-", Outcome.WaitingForAbsent)]
    [InlineData(Majority.Unanimous, false, "yes", "yes", "-yes", Outcome.Approved)]
    [InlineData(Majority.Unanimous, false, "yes", "yes", "-no", Outcome.Rejected)]
    [InlineData(Majority.Unanimous, false, "yes", "-", "-", Outcome.Rejected)]       // under two thirds present
    [InlineData(Majority.None, false, "-", "-", "-", Outcome.Information)]
    public void Decisions_follow_the_majority_the_law_asks_for(Majority majority, bool secondCall, string one, string two, string three, Outcome expected) =>
        Assert.Equal(expected, Decide(majority, secondCall, one, two, three));

    [Fact]
    public void An_innovation_also_needs_most_of_the_owners()
    {
        Ballot Of(int n, decimal share, VoteChoice vote) => new(new Guid(n, 0, 0, new byte[8]), share, true, vote);
        Assert.Equal(Outcome.Rejected, Meetings.Decide(Majority.Innovation, false, [Of(1, 700, VoteChoice.For), Of(2, 300, VoteChoice.Against)], Day));
        Assert.Equal(Outcome.Approved, Meetings.Decide(Majority.TwoThirds, false, [Of(1, 700, VoteChoice.For), Of(2, 300, VoteChoice.Against)], Day));
    }

    [Fact]
    public void Silence_for_90_days_is_a_yes()
    {
        Assert.Equal(Outcome.WaitingForAbsent, Decide(Majority.Unanimous, false, "yes", "yes", "-", Day, Day.AddDays(90)));
        Assert.Equal(Outcome.Approved, Decide(Majority.Unanimous, false, "yes", "yes", "-", Day, Day.AddDays(91)));
    }

    [Fact]
    public async Task A_meeting_goes_from_notice_to_closed_minutes()
    {
        var s = await Sample.Create(app);
        var id = await New(s, "2026-04-02");
        var owner = await s.SignInOwner(app, s.OwnerB);
        Assert.Empty((await owner.Get("/my/assemblies")).EnumerateArray());

        await s.Staff.Post($"/assemblies/{id}/send", new { sentOn = "2026-03-20" });
        var view = await s.Staff.Get($"/assemblies/{id}");
        Assert.Equal(("2026-03-23", false), (view.Text("lastDayToSend"), view.GetProperty("lateNotice").GetBoolean()));
        Assert.Equal(400, await Put(s, $"/assemblies/{id}", Body("2026-05-01")));
        Assert.Equal(400, await Attend(s, id, false, (s.UnitA, "Present")));        // still in the future
        app.Today.Date = new(2026, 4, 3);
        Assert.Equal(204, await Attend(s, id, false, (s.UnitA, "Present"), (s.UnitB, "Absent")));

        Assert.Contains("votação do ponto 1", await s.Staff.Refused($"/assemblies/{id}/close", new { chair = "Bruno" }));
        var items = view.GetProperty("items").EnumerateArray().Select(i => i.Id()).ToList();
        Assert.Equal(400, await Put(s, $"/assemblies/{id}/items/{items[0]}", Votes((s.UnitB, "For"))));   // absent
        Assert.Equal(204, await Put(s, $"/assemblies/{id}/items/{items[0]}", Votes((s.UnitA, "For"))));
        Assert.Equal(204, await Put(s, $"/assemblies/{id}/items/{items[1]}", Votes((s.UnitA, "For"))));
        Assert.Empty((await owner.Get($"/my/assemblies/{id}")).GetProperty("attendance").EnumerateArray());
        await s.Staff.Post($"/assemblies/{id}/close", new { chair = "Bruno" });

        Assert.Equal(400, await Put(s, $"/assemblies/{id}/items/{items[0]}", Votes((s.UnitA, "Against"))));
        Assert.Equal(400, await Attend(s, id, false, (s.UnitB, "Present")));
        await s.Staff.Refused($"/assemblies/{id}/remove", new { });
        var minutes = await owner.Get($"/my/assemblies/{id}");
        Assert.Equal(("Approved", 600m), (minutes.GetProperty("items")[0].Text("outcome"), minutes.GetProperty("items")[0].Number("inFavour")));
        // A has 600, under two thirds, so the unanimous point cannot pass.
        Assert.Equal("Rejected", minutes.GetProperty("items")[1].Text("outcome"));
        Assert.Equal(403, (int)(await owner.GetAsync($"/api/assemblies/{id}")).StatusCode);
    }

    [Fact]
    public async Task Absent_owners_answer_after_the_meeting()
    {
        var s = await Sample.Create(app);
        await s.Staff.PutAsJsonAsync($"/api/units/{s.UnitB}", new { label = "B", type = "Apartment", permilage = 300 });
        await s.Staff.PutAsJsonAsync($"/api/units/{s.UnitA}", new { label = "A", type = "Apartment", permilage = 700 });
        var id = await New(s, "2026-03-19");
        await s.Staff.Post($"/assemblies/{id}/send", new { sentOn = "2026-03-12" });
        Assert.True((await s.Staff.Get($"/assemblies/{id}")).GetProperty("lateNotice").GetBoolean());
        await Attend(s, id, false, (s.UnitA, "Present"));
        var items = (await s.Staff.Get($"/assemblies/{id}")).GetProperty("items").EnumerateArray().Select(i => i.Id()).ToList();
        foreach (var item in items.Take(2)) await Put(s, $"/assemblies/{id}/items/{item}", Votes((s.UnitA, "For")));
        await s.Staff.Post($"/assemblies/{id}/close", new { chair = "Bruno" });
        Assert.Equal("WaitingForAbsent", await Outcome());

        var answer = new { itemId = items[1], personId = s.OwnerB, choice = "For" };
        await s.Staff.Refused($"/assemblies/{id}/answers", answer);
        await s.Staff.Refused($"/assemblies/{id}/informed", new { personId = s.OwnerA, on = "2026-03-20" }, 404);
        await s.Staff.Post($"/assemblies/{id}/informed", new { personId = s.OwnerB, on = "2026-03-20" });
        await s.Staff.Post($"/assemblies/{id}/answers", answer);
        Assert.Equal("Approved", await Outcome());
        await s.Staff.Refused($"/assemblies/{id}/answers", answer);

        async Task<string> Outcome() => (await s.Staff.Get($"/assemblies/{id}")).GetProperty("items")[1].Text("outcome");
    }

    [Fact]
    public async Task Other_companies_and_other_owners_see_nothing()
    {
        var (mine, theirs) = (await Sample.Create(app), await Sample.Create(app));
        var id = await New(theirs, "2026-04-02");
        Assert.Equal(404, (int)(await mine.Staff.GetAsync($"/api/assemblies/{id}")).StatusCode);
        await mine.Staff.Refused($"/assemblies/{id}/remove", new { }, 404);
        await theirs.Staff.Post($"/assemblies/{id}/send", new { sentOn = "2026-03-20" });
        var owner = await mine.SignInOwner(app, mine.OwnerA);
        Assert.Equal(404, (int)(await owner.GetAsync($"/api/my/assemblies/{id}")).StatusCode);
        await theirs.Staff.Post($"/assemblies/{id}/remove");
        Assert.Empty((await theirs.Staff.Get($"/buildings/{theirs.Building}/assemblies")).EnumerateArray());
    }

    private static object Body(string date) => new
    {
        date, time = "20:30:00", place = "Átrio", secondCall = "WeekLater",
        items = new[] { new { title = "Contas de 2025", majority = "Simple" }, new { title = "Alterar o título", majority = "Unanimous" }, new { title = "Outros assuntos", majority = "None" } },
    };
    private static async Task<Guid> New(Sample s, string date) => (await s.Staff.Post($"/buildings/{s.Building}/assemblies", Body(date))).Id();
    private static object Votes(params (Guid Unit, string Choice)[] votes) => new { notes = "", votes = votes.Select(v => new { unitId = v.Unit, choice = v.Choice }) };
    private static async Task<int> Put(Sample s, string path, object body) => (int)(await s.Staff.PutAsJsonAsync($"/api{path}", body)).StatusCode;
    private static Task<int> Attend(Sample s, Guid id, bool second, params (Guid Unit, string Presence)[] units) =>
        Put(s, $"/assemblies/{id}/attendance", new { secondCall = second, units = units.Select(u => new { unitId = u.Unit, presence = u.Presence }) });
}
