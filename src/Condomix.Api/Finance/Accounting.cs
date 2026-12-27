using Condomix.Api.Data;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;
using static Condomix.Domain.Language;

namespace Condomix.Api.Finance;

public record NamedAmount(string Name, decimal Amount);
public record CashReport(string Name, decimal Opening, decimal In, decimal Out, decimal Closing);
public record AnnualReport(int Year, bool Closed, IReadOnlyList<CashReport> Money, IReadOnlyList<NamedAmount> Income, IReadOnlyList<NamedAmount> Costs, decimal Result,
    IReadOnlyList<NamedAmount> OwedByOwners, IReadOnlyList<NamedAmount> OwedToSuppliers, decimal OwnersCredit, decimal ReserveFund, decimal ReserveBank, decimal ReserveUnpaid,
    decimal Budgeted, decimal EarlierResults);

/// <summary>
/// The books are worked out from the records of quotas, payments and invoices, never stored next to them.
/// This way the accounting and the rest of the app cannot disagree.
/// </summary>
public class Accounting(AppDb db, AccountViews views)
{
    private static readonly string[] DayOrder = ["charge", "payment", "expense", "expensePayment", "manual"];

    public async Task<List<JournalEntry>> Journal(Guid buildingId, int untilYear)
    {
        var end = new DateOnly(untilYear + 1, 1, 1);
        var units = await db.Units.Where(u => u.BuildingId == buildingId).ToDictionaryAsync(u => u.Id, u => u.Label);
        var people = await db.People.ToDictionaryAsync(p => p.Id, p => p.Name);
        var suppliers = await db.Suppliers.ToDictionaryAsync(s => s.Id, s => s.Name);
        string Party(Guid unit, Guid person) => $"{units[unit]}, {people[person]}";
        var journal = new List<JournalEntry>();

        foreach (var c in await db.Charges.Where(c => units.Keys.Contains(c.UnitId) && c.Period < end).ToListAsync())
        {
            var account = c.Kind switch { ChargeKind.Quota => ChartOfAccounts.Quotas, ChargeKind.Reserve => ChartOfAccounts.ReserveFund, ChargeKind.Interest or ChargeKind.Penalty => ChartOfAccounts.LateIncome, _ => ChartOfAccounts.ExtraQuotas };
            var party = Party(c.UnitId, c.PersonId);
            journal.Add(new(c.Period, "charge", c.Id, c.Description, [Books.Debit(ChartOfAccounts.Owners, c.Amount, party), Books.Credit(account, c.Amount, party)]));
        }
        foreach (var p in await db.Payments.Where(p => units.Keys.Contains(p.UnitId) && p.Date < end).ToListAsync())
        {
            var party = Party(p.UnitId, p.PersonId);
            journal.Add(new(p.Date, "payment", p.Id, p.Amount < 0 ? Say($"Anulação de recebimento, registo {p.ReceiptNumber}", $"Reversal of payment received, record {p.ReceiptNumber}") : Say($"Recebimento, recibo {p.ReceiptNumber}", $"Payment received, receipt {p.ReceiptNumber}"),
                [Books.Debit(p.Method == PaymentMethod.Cash ? ChartOfAccounts.Cash : ChartOfAccounts.Bank, p.Amount, party), Books.Credit(ChartOfAccounts.Owners, p.Amount, party)]));
        }

        var expenses = await db.Expenses.Where(x => x.BuildingId == buildingId).ToDictionaryAsync(x => x.Id);
        foreach (var x in expenses.Values.Where(x => x.Date < end))
        {
            var party = suppliers[x.SupplierId];
            var lines = new List<JournalLine> { Books.Debit(x.Account, x.Amount, party), Books.Credit(ChartOfAccounts.Suppliers, x.Amount, party) };
            // The fund covers this cost, so it does not count against the year's result.
            if (x.PaidFromReserve) lines.AddRange([Books.Debit(ChartOfAccounts.ReserveFund, x.Amount), Books.Credit(ChartOfAccounts.ReserveUsed, x.Amount)]);
            journal.Add(new(x.Date, "expense", x.Id, x.InvoiceNumber is null ? x.Description : Say($"{x.Description}, fatura {x.InvoiceNumber}", $"{x.Description}, invoice {x.InvoiceNumber}"), lines));
        }
        foreach (var p in await db.ExpensePayments.Where(p => expenses.Keys.Contains(p.ExpenseId) && p.Date < end).ToListAsync())
        {
            var x = expenses[p.ExpenseId];
            var account = p.Account switch { MoneyAccount.Bank => ChartOfAccounts.Bank, MoneyAccount.Reserve => ChartOfAccounts.ReserveBank, _ => ChartOfAccounts.Cash };
            var party = suppliers[x.SupplierId];
            journal.Add(new(p.Date, "expensePayment", p.Id, $"{(p.Amount < 0 ? Say("Anulação de pagamento", "Reversal of payment") : Say("Pagamento", "Payment"))}: {x.Description}", [Books.Debit(ChartOfAccounts.Suppliers, p.Amount, party), Books.Credit(account, p.Amount, party)]));
        }

        var manual = await db.ManualEntries.Where(m => m.BuildingId == buildingId && m.Date < end).ToListAsync();
        var ids = manual.Select(m => m.Id).ToList();
        var manualLines = (await db.ManualLines.Where(l => ids.Contains(l.ManualEntryId)).ToListAsync()).ToLookup(l => l.ManualEntryId);
        journal.AddRange(manual.Select(m => new JournalEntry(m.Date, "manual", m.Id, m.Description, manualLines[m.Id].OrderBy(l => l.Id).Select(l => new JournalLine(l.Account, l.Debit, l.Credit)).ToList())));
        // On the same day money comes in before it goes out, so the running balance does not dip below zero for no reason.
        return journal.OrderBy(e => e.Date).ThenBy(e => Array.IndexOf(DayOrder, e.Kind)).ThenBy(e => e.Description).ThenBy(e => e.SourceId).ToList();
    }

    public async Task<AnnualReport> Report(Guid buildingId, int year)
    {
        var journal = await Journal(buildingId, year);
        var balances = Books.TrialBalance(journal, year);
        decimal Balance(string code) => balances.SingleOrDefault(b => b.Code == code)?.Balance ?? 0;
        var income = balances.Where(b => b.Code[0] == '7').Select(b => new NamedAmount(b.Name, -b.Balance)).ToList();
        var costs = balances.Where(b => b.Code[0] == '6').Select(b => new NamedAmount(b.Name, b.Balance)).ToList();
        var owners = Parties(ChartOfAccounts.Owners);
        var suppliers = Parties(ChartOfAccounts.Suppliers);
        var accounts = await views.Year(buildingId, year);
        var fund = -Balance(ChartOfAccounts.ReserveFund);
        var end = new DateOnly(year + 1, 1, 1);
        // Part of the fund may still be owed by the owners, so it cannot be in the bank yet.
        var charged = await db.Charges.Where(c => c.Kind == ChargeKind.Reserve && c.Period < end && db.Units.Any(u => u.Id == c.UnitId && u.BuildingId == buildingId)).SumAsync(c => c.Amount);
        var paid = await (from a in db.Allocations join c in db.Charges on a.ChargeId equals c.Id join p in db.Payments on a.PaymentId equals p.Id
                          where c.Kind == ChargeKind.Reserve && c.Period < end && p.Date < end && db.Units.Any(u => u.Id == c.UnitId && u.BuildingId == buildingId) select a.Amount).SumAsync();
        return new AnnualReport(year, await db.ClosedYears.AnyAsync(c => c.BuildingId == buildingId && c.Year >= year),
            new[] { ChartOfAccounts.Bank, ChartOfAccounts.ReserveBank, ChartOfAccounts.Cash }.Select(code => balances.SingleOrDefault(b => b.Code == code) is { } b
                ? new CashReport(b.Name, b.Opening, b.Debit, b.Credit, b.Balance) : new CashReport(ChartOfAccounts.Find(code)!.Name, 0, 0, 0, 0)).ToList(),
            income, costs, income.Sum(i => i.Amount) - costs.Sum(c => c.Amount),
            owners.Where(o => o.Amount > 0).ToList(), suppliers.Where(s => s.Amount < 0).Select(s => s with { Amount = -s.Amount }).ToList(),
            -owners.Where(o => o.Amount < 0).Sum(o => o.Amount), fund, Balance(ChartOfAccounts.ReserveBank), charged - paid, accounts.BudgetedQuotas, -Balance(ChartOfAccounts.Earlier));

        List<NamedAmount> Parties(string account) => journal.SelectMany(e => e.Lines).Where(l => l.Account == account).GroupBy(l => l.Party!)
            .Select(g => new NamedAmount(g.Key, g.Sum(l => l.Debit - l.Credit))).Where(p => p.Amount != 0).OrderBy(p => p.Name).ToList();
    }
}
