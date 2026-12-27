using System.Text.Json;
using Condomix.Domain;

namespace Condomix.Tests;

[Collection("app")]
public class AccountingTests(App app) : IDisposable
{
    public void Dispose() => app.Today.Date = new(2026, 3, 20);

    [Fact]
    public async Task Every_movement_reaches_the_books_and_the_books_balance()
    {
        var s = await Sample.Create(app);
        await s.Issue();                                       // 300 quotas + 30 reserve
        await s.Pay(s.UnitA, 200);                             // 2 more than A owes
        await s.Staff.Post("/payments", new { unitId = s.UnitB, date = "2026-03-10", amount = 44, method = "Cash" });
        var supplier = await Supplier(s);
        await Expense(s, supplier, 100, paidFrom: "Bank", invoice: "FT 1");
        var second = await Expense(s, supplier, 50);
        await s.Staff.Post($"/expenses/{second}/pay", new { date = "2026-03-15", amount = 20, account = "Cash" });
        await Expense(s, supplier, 10, paidFrom: "Reserve", reserve: true);
        await Entry(s, "Passar o fundo para a sua conta", ("13", 33, 0), ("12", 0, 33));

        var balances = await Balances(s, 2026);
        Assert.Equal(0, balances.Values.Sum());
        Assert.Equal((67m, 23m, 24m), (balances["12"], balances["13"], balances["11"]));     // 200-100-33, 33-10, 44-20
        Assert.Equal((86m, -30m, -20m), (balances["21"], balances["22"], balances["551"]));  // 330-244, 50-20, 30-10
        Assert.Equal((-300m, 160m, -10m), (balances["7221"], balances["6267"], balances["788"]));

        var report = await s.Staff.Get($"/buildings/{s.Building}/report/2026");
        Assert.Equal((150m, 20m, 23m, 2m), (report.Number("result"), report.Number("reserveFund"), report.Number("reserveBank"), report.Number("ownersCredit")));
        Assert.Equal(88, report.GetProperty("owedByOwners")[0].Number("amount"));
        Assert.Equal(30, report.GetProperty("owedToSuppliers")[0].Number("amount"));
        Assert.All((await s.Staff.Get($"/buildings/{s.Building}/journal/2026")).EnumerateArray(), e =>
            Assert.Equal(e.GetProperty("lines").EnumerateArray().Sum(l => l.Number("debit")), e.GetProperty("lines").EnumerateArray().Sum(l => l.Number("credit"))));
    }

    [Fact]
    public async Task Cancelling_leaves_every_account_at_zero()
    {
        var s = await Sample.Create(app);
        var supplier = await Supplier(s);
        var expense = await Expense(s, supplier, 100, paidFrom: "Reserve", reserve: true, invoice: "FT 9");
        Assert.Contains("já foi registada", await s.Staff.Refused($"/buildings/{s.Building}/expenses", Body(supplier, 100, null, false, "FT 9")));
        await s.Staff.Post($"/expenses/{expense}/reverse");
        await Entry(s, "Comissão", ("6888", 5, 0), ("12", 0, 5));
        var entry = (await s.Staff.Get($"/buildings/{s.Building}/journal/2026")).EnumerateArray().Single(e => e.Text("kind") == "manual").GetProperty("sourceId").GetGuid();
        await s.Staff.Post($"/entries/{entry}/reverse");
        await s.Staff.Refused($"/entries/{entry}/reverse", new { });
        Assert.All((await Balances(s, 2026)).Values, balance => Assert.Equal(0, balance));
        await s.Staff.Refused($"/expenses/{expense}/pay", new { date = "2026-03-15", amount = 1, account = "Bank" });
        // The same invoice can be entered again, correctly this time.
        await Expense(s, supplier, 90, invoice: "FT 9");
    }

    [Fact]
    public async Task An_invoice_is_never_paid_twice()
    {
        var s = await Sample.Create(app);
        var expense = await Expense(s, await Supplier(s), 100);
        var paid = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var content = System.Net.Http.Json.JsonContent.Create(new { date = "2026-03-15", amount = 60, account = "Bank" });
            return (int)(await s.Staff.PostAsync($"/api/expenses/{expense}/pay", content)).StatusCode;
        }));
        Assert.Single(paid, code => code == 204);
        Assert.Equal(4, paid.Count(code => code == 400));
    }

    [Fact]
    public async Task A_new_year_starts_costs_at_zero_and_carries_the_rest()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        await Expense(s, await Supplier(s), 120, paidFrom: "Bank");
        app.Today.Date = new(2027, 1, 10);
        await Entry(s, "Juros", "2027-01-05", ("12", 1, 0), ("791", 0, 1));
        var balances = await Balances(s, 2027);
        // 2026: twelve months of quotas are not issued yet, so three count. 300 - 120 = 180 earned.
        Assert.Equal((-180m, -119m, false), (balances["56"], balances["12"], balances.ContainsKey("6267")));
        Assert.Equal(0, balances.Values.Sum());
    }

    [Fact]
    public async Task A_closed_year_accepts_nothing_until_an_admin_reopens_it()
    {
        var s = await Sample.Create(app);
        var supplier = await Supplier(s);
        await s.Staff.Refused($"/buildings/{s.Building}/years/2026/close", new { });
        app.Today.Date = new(2027, 2, 1);
        await s.Staff.Post($"/buildings/{s.Building}/years/2026/close");
        Assert.Contains("fechadas", await s.Staff.Refused("/payments", new { unitId = s.UnitA, date = "2026-12-01", amount = 10, method = "Cash" }));
        await s.Staff.Refused($"/buildings/{s.Building}/expenses", Body(supplier, 10, null, false, null));
        await s.Staff.Refused($"/buildings/{s.Building}/entries", new { date = "2025-05-01", description = "x", lines = new[] { new { account = "12", debit = 1, credit = 0 }, new { account = "56", debit = 0, credit = 1 } } });
        Assert.Equal(0, (await s.Issue()).Number("issued"));
        await s.Staff.Post($"/buildings/{s.Building}/years/2026/reopen");
        await s.Pay(s.UnitA, 10);
    }

    [Theory]
    [InlineData("12", 10, 0, "56", 0, 9)]   // does not balance
    [InlineData("12", 10, 0, "21", 0, 10)]  // follows the units
    [InlineData("12", 10, 0, "999", 0, 10)] // does not exist
    [InlineData("12", 10, 10, "56", 0, 0)]  // both sides at once
    public void Wrong_manual_entries_are_refused(string a, int da, int ca, string b, int db, int cb) =>
        Assert.Throws<DomainException>(() => Books.CheckManual([new(a, da, ca), new(b, db, cb)]));

    [Fact]
    public void The_court_duty_starts_at_the_social_index() =>
        Assert.Equal((522.50m, 537.13m, 537.13m), (DebtRules.LegalActionMinimum(2025), DebtRules.LegalActionMinimum(2026), DebtRules.LegalActionMinimum(2030)));

    private static async Task<Guid> Supplier(Sample s) => (await s.Staff.Post("/suppliers", new { name = "Limpezas" })).Id();
    private static object Body(Guid supplier, decimal amount, string? paidFrom, bool reserve, string? invoice) =>
        new { supplierId = supplier, date = "2026-02-10", account = "6267", description = "Limpeza", amount, paidFromReserve = reserve, paidFrom, invoiceNumber = invoice };
    private static async Task<Guid> Expense(Sample s, Guid supplier, decimal amount, string? paidFrom = null, bool reserve = false, string? invoice = null) =>
        (await s.Staff.Post($"/buildings/{s.Building}/expenses", Body(supplier, amount, paidFrom, reserve, invoice))).Id();
    private static Task<JsonElement> Entry(Sample s, string description, params (string Account, decimal Debit, decimal Credit)[] lines) => Entry(s, description, "2026-03-01", lines);
    private static Task<JsonElement> Entry(Sample s, string description, string date, params (string Account, decimal Debit, decimal Credit)[] lines) =>
        s.Staff.Post($"/buildings/{s.Building}/entries", new { date, description, lines = lines.Select(l => new { account = l.Account, debit = l.Debit, credit = l.Credit }) });
    private static async Task<Dictionary<string, decimal>> Balances(Sample s, int year) =>
        (await s.Staff.Get($"/buildings/{s.Building}/balances/{year}")).EnumerateArray().ToDictionary(b => b.Text("code"), b => b.Number("balance"));
}
