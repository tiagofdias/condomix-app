using System.Net.Http.Json;
using System.Text.Json;

namespace Condomix.Tests;

[Collection("app")]
public class FinanceTests(App app) : IDisposable
{
    public void Dispose() => app.Today.Date = new(2026, 3, 20);

    [Fact]
    public async Task Issuing_twice_charges_once()
    {
        var s = await Sample.Create(app);
        Assert.Equal(6, (await s.Issue()).Number("issued"));
        Assert.Equal(0, (await s.Issue()).Number("issued"));
        Assert.Equal(198, (await s.Account(s.UnitA, s.OwnerA)).Number("dueNow"));
        Assert.Equal(132, (await s.Account(s.UnitB, s.OwnerB)).Number("dueNow"));
    }

    [Fact]
    public async Task Issuing_at_the_same_time_charges_once()
    {
        var s = await Sample.Create(app);
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => s.Issue()));
        Assert.Equal(6, results.Sum(r => r.Number("issued")));
    }

    [Fact]
    public async Task Twelve_months_add_up_to_the_year()
    {
        app.Today.Date = new(2026, 12, 31);
        var s = await Sample.Create(app, budget: false);
        await s.Staff.Post($"/buildings/{s.Building}/budgets", new { year = 2026, fromMonth = 1, annualAmount = 1000.01, reservePercent = 10 });
        await s.Issue();
        var year = await s.Staff.Get($"/buildings/{s.Building}/accounts/2026");
        Assert.Equal(1000.01m, year.Number("chargedQuotas"));
        Assert.Equal(year.Number("budgetedReserve"), year.Number("chargedReserve"));
    }

    [Fact]
    public async Task Payment_covers_the_oldest_months_and_the_rest_becomes_credit()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        await s.Pay(s.UnitA, 100);
        var months = await MapRow(s, "A");
        Assert.Equal(["paid", "partial", "late", "none"], months.Take(4).Select(m => m.Text("status")));

        await s.Pay(s.UnitA, 150);
        var account = await s.Account(s.UnitA, s.OwnerA);
        Assert.Equal((0m, 52m), (account.Number("dueNow"), account.Number("credit")));

        // The credit pays April when it is issued.
        app.Today.Date = new(2026, 4, 1);
        await s.Issue();
        account = await s.Account(s.UnitA, s.OwnerA);
        Assert.Equal(0, account.Number("credit"));
        Assert.Equal(52, (await MapRow(s, "A"))[3].Number("paid"));
    }

    [Fact]
    public async Task Payments_at_the_same_time_never_pay_a_charge_twice()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        var receipts = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => s.Pay(s.UnitA, 50)));
        Assert.Equal(Enumerable.Range(1, 6), receipts.Select(r => (int)r.Number("receiptNumber")).Order());
        var account = await s.Account(s.UnitA, s.OwnerA);
        Assert.Equal((0m, 102m), (account.Number("dueNow"), account.Number("credit")));
        Assert.All(account.GetProperty("charges").EnumerateArray(), c => Assert.True(c.Number("paid") <= c.Number("amount")));
    }

    [Fact]
    public async Task Reversing_a_payment_brings_the_debt_back_and_keeps_both_records()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        var payment = (await s.Pay(s.UnitA, 198)).Id();
        await s.Staff.Post($"/payments/{payment}/reverse", new { reason = "Engano" });
        var account = await s.Account(s.UnitA, s.OwnerA);
        Assert.Equal((198m, 0m), (account.Number("dueNow"), account.Number("credit")));
        Assert.Equal(2, account.GetProperty("payments").GetArrayLength());
        Assert.Contains("já foi anulado", await s.Staff.Refused($"/payments/{payment}/reverse", new { reason = "Outra vez" }));
    }

    [Fact]
    public async Task Debt_stays_with_the_owner_who_had_the_unit()
    {
        var s = await Sample.Create(app);
        app.Today.Date = new(2026, 2, 20);
        await s.Issue();
        var buyer = (await s.Staff.Post("/people", new { name = "Duarte" })).Id();
        await s.Staff.Post($"/units/{s.UnitA}/owner", new { personId = buyer, from = "2026-03-01" });
        app.Today.Date = new(2026, 3, 20);
        await s.Issue();
        Assert.Equal(132, (await s.Account(s.UnitA, s.OwnerA)).Number("dueNow"));
        Assert.Equal(66, (await s.Account(s.UnitA, buyer)).Number("dueNow"));
        // The new owner's money never pays the old owner's debt.
        await s.Pay(s.UnitA, 100);
        Assert.Equal(132, (await s.Account(s.UnitA, s.OwnerA)).Number("dueNow"));
        Assert.Equal(34, (await s.Account(s.UnitA, buyer)).Number("credit"));
    }

    [Fact]
    public async Task A_budget_revision_changes_only_the_months_that_follow()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        Assert.Contains("Já foram emitidas", await s.Staff.Refused($"/buildings/{s.Building}/budgets", new { year = 2026, fromMonth = 3, annualAmount = 2400, reservePercent = 10 }));
        await s.Staff.Post($"/buildings/{s.Building}/budgets", new { year = 2026, fromMonth = 4, annualAmount = 2400, reservePercent = 10 });
        app.Today.Date = new(2026, 4, 2);
        await s.Issue();
        Assert.Equal([66m, 66m, 66m, 132m], (await MapRow(s, "A")).Take(4).Select(m => m.Number("amount")));
        Assert.Equal(3 * 100 + 9 * 200, (await s.Staff.Get($"/buildings/{s.Building}/accounts/2026")).Number("budgetedQuotas"));
    }

    [Fact]
    public async Task The_debt_list_counts_ninety_days_from_the_first_missed_quota()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        await s.Pay(s.UnitB, 132);
        var debt = Assert.Single((await s.Staff.Get($"/buildings/{s.Building}/debts")).EnumerateArray());
        Assert.Equal(("Bruno", 198m, "2026-01-08", 71m, "2026-04-08", 19m), (debt.Text("personName"), debt.Number("total"), debt.Text("oldestDueDate"), debt.Number("daysLate"), debt.Text("legalDeadline"), debt.Number("daysToLegalDeadline")));
        Assert.Equal(537.13m, debt.Number("legalMinimum"));
    }

    [Fact]
    public async Task Extra_charges_and_expenses_reach_the_yearly_accounts()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        await s.Pay(s.UnitA, 66);
        await s.Staff.Post($"/buildings/{s.Building}/extra-charges", new { description = "Obras na cobertura", amount = 1000.01, dueDate = "2026-06-30" });
        var supplier = (await s.Staff.Post("/suppliers", new { name = "Loja" })).Id();
        foreach (var (amount, reserve) in new[] { (80m, false), (5m, true) })
            await s.Staff.Post($"/buildings/{s.Building}/expenses", new { date = "2026-02-01", supplierId = supplier, account = "6267", description = "Material", amount, paidFromReserve = reserve });
        var expense = (await s.Staff.Get($"/buildings/{s.Building}/expenses")).EnumerateArray().Single(x => x.Number("amount") == 80);
        await s.Staff.Post($"/expenses/{expense.Id()}/reverse");
        await s.Staff.Refused($"/expenses/{expense.Id()}/reverse", new { });

        var year = await s.Staff.Get($"/buildings/{s.Building}/accounts/2026");
        Assert.Equal((1000.01m, 66m, 0m, 5m, 1m), (year.Number("chargedExtra"), year.Number("received"), year.Number("expenses"), year.Number("expensesFromReserve"), year.Number("reserveBalance")));
    }

    [Fact]
    public async Task A_statement_is_imported_once_and_matched_by_reference()
    {
        var s = await Sample.Create(app);
        await s.Issue();
        var reference = (await s.Staff.Get($"/buildings/{s.Building}/units"))[1].Text("paymentReference");
        var csv = $"Data;Descrição;Valor\n08-03-2026;TRF {reference[..3]} {reference[3..]};44,00\n09-03-2026;TRF BRUNO;198,00\n09-03-2026;Café;5,00\n09-03-2026;Café;5,00\n10-03-2026;Eletricidade;-30,00";
        Assert.Equal(4, (await s.Staff.Post($"/buildings/{s.Building}/bank", new { csv })).Number("added"));
        Assert.Equal((0m, 4m, 1m), await Again());

        var lines = (await s.Staff.Get($"/buildings/{s.Building}/bank")).EnumerateArray().ToList();
        Assert.Equal(["reference", null, null, "amount"], lines.Select(l => l.GetProperty("reason").GetString()));
        Assert.Equal([s.UnitB, s.UnitA], new[] { lines[0], lines[3] }.Select(l => l.GetProperty("suggestedUnitId").GetGuid()));

        var id = lines[0].Id();
        await s.Staff.Post($"/bank-transactions/{id}/match", new { unitId = s.UnitB });
        await s.Staff.Refused($"/bank-transactions/{id}/match", new { unitId = s.UnitB });
        await s.Staff.Post($"/bank-transactions/{lines[1].Id()}/ignore");
        Assert.Equal(88, (await s.Account(s.UnitB, s.OwnerB)).Number("dueNow"));
        Assert.Equal(2, (await s.Staff.Get($"/buildings/{s.Building}/bank")).GetArrayLength());

        // Cancelling the payment puts the bank line back in the list.
        var payment = (await s.Account(s.UnitB, s.OwnerB)).GetProperty("payments")[0].Id();
        await s.Staff.Post($"/payments/{payment}/reverse", new { reason = "Fração errada" });
        Assert.Equal(3, (await s.Staff.Get($"/buildings/{s.Building}/bank")).GetArrayLength());

        async Task<(decimal, decimal, decimal)> Again()
        {
            var r = await s.Staff.Post($"/buildings/{s.Building}/bank", new { csv });
            return (r.Number("added"), r.Number("repeated"), r.Number("debits"));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1.005)]
    public async Task Impossible_amounts_are_refused(double amount)
    {
        var s = await Sample.Create(app);
        await s.Staff.Refused("/payments", new { unitId = s.UnitA, date = "2026-03-01", amount, method = "Cash" });
    }

    [Fact]
    public async Task An_unused_building_is_deleted_and_a_used_one_is_archived()
    {
        var unused = await Sample.Create(app, budget: false);
        Assert.False((await unused.Staff.Post($"/buildings/{unused.Building}/remove")).GetProperty("archived").GetBoolean());
        Assert.Empty((await unused.Staff.Get("/buildings")).EnumerateArray());
        Assert.Equal(2, (await unused.Staff.Get("/people")).GetArrayLength());

        var used = await Sample.Create(app);
        await used.Issue();
        Assert.True((await used.Staff.Post($"/buildings/{used.Building}/remove")).GetProperty("archived").GetBoolean());
        Assert.Contains("arquivado", await used.Staff.Refused($"/buildings/{used.Building}/issue-quotas", new { }));
        Assert.Equal(198, (await used.Account(used.UnitA, used.OwnerA)).Number("dueNow"));
        await used.Staff.Post($"/buildings/{used.Building}/restore");
        await used.Issue();

        // Another company can do neither.
        await unused.Staff.Refused($"/buildings/{used.Building}/remove", new { }, 404);
        await unused.Staff.Refused($"/buildings/{used.Building}/restore", new { }, 404);
    }

    [Fact]
    public async Task The_scheduled_job_needs_its_key_and_issues_for_every_company()
    {
        var (one, two) = (await Sample.Create(app), await Sample.Create(app));
        var client = app.CreateClient();
        Assert.Equal(404, (int)(await client.PostAsync("/api/jobs/issue-quotas", null)).StatusCode);
        client.DefaultRequestHeaders.Add("X-Job-Key", App.JobKey);
        var result = await (await client.PostAsync("/api/jobs/issue-quotas", null)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(result.Number("issued") >= 12);
        Assert.Equal(198, (await one.Account(one.UnitA, one.OwnerA)).Number("dueNow"));
        Assert.Equal(198, (await two.Account(two.UnitA, two.OwnerA)).Number("dueNow"));
    }

    private static async Task<List<JsonElement>> MapRow(Sample s, string unit) => (await s.Staff.Get($"/buildings/{s.Building}/map/2026")).EnumerateArray()
        .Single(r => r.Text("unitLabel") == unit).GetProperty("months").EnumerateArray().ToList();
}
