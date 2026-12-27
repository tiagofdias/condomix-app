using Condomix.Api.Data;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;

namespace Condomix.Api.Finance;

public record PaymentView(Guid Id, int ReceiptNumber, DateOnly Date, decimal Amount, PaymentMethod Method, string? Note, bool Cancelled, bool IsReversal);
public record AccountView(Guid UnitId, string UnitLabel, string BuildingName, Guid BuildingId, string BuildingNif, string Iban, string PaymentReference,
    Guid PersonId, string PersonName, bool CurrentOwner, decimal DueNow, decimal Credit, IReadOnlyList<ChargeStatus> Charges, IReadOnlyList<PaymentView> Payments);
public record DebtView(Guid UnitId, string UnitLabel, Guid PersonId, string PersonName, decimal Total, DateOnly OldestDueDate, int DaysLate, DateOnly LegalDeadline, int DaysToLegalDeadline, decimal LegalMinimum, decimal Interest, bool HasCase);
public record MonthCell(int Month, decimal Amount, decimal Paid, string Status);
public record MapRow(Guid UnitId, string UnitLabel, string? OwnerName, IReadOnlyList<MonthCell> Months);
public record YearAccounts(int Year, decimal BudgetedQuotas, decimal BudgetedReserve, decimal ChargedQuotas, decimal ChargedReserve, decimal ChargedExtra, decimal ChargedLate,
    decimal Received, decimal Expenses, decimal ExpensesFromReserve, decimal ReserveBalance);

/// <summary>Read-only pictures of the accounts, shared by the staff pages and the owner page.</summary>
public class AccountViews(AppDb db, Ledger ledger, LisbonClock clock)
{
    public async Task<List<AccountView>> Accounts(Guid? unitId, Guid? personId)
    {
        var owners = await db.Ownerships.Where(o => (unitId == null || o.UnitId == unitId) && (personId == null || o.PersonId == personId))
            .Join(db.Units, o => o.UnitId, u => u.Id, (o, u) => new { o, u }).Join(db.Buildings, x => x.u.BuildingId, b => b.Id, (x, b) => new { x.o, x.u, b })
            .Join(db.People, x => x.o.PersonId, p => p.Id, (x, p) => new { x.o, x.u, x.b, p.Name }).ToListAsync();
        var result = new List<AccountView>();
        foreach (var group in owners.GroupBy(x => (x.u.Id, x.o.PersonId)))
        {
            var (unit, building, name) = (group.First().u, group.First().b, group.First().Name);
            var person = group.Key.PersonId;
            var charges = await ledger.Charges(db.Charges.Where(c => c.UnitId == unit.Id && c.PersonId == person).OrderByDescending(c => c.DueDate).ThenBy(c => c.Kind)).ToListAsync();
            var payments = await db.Payments.Where(p => p.UnitId == unit.Id && p.PersonId == person).OrderByDescending(p => p.ReceiptNumber)
                .Select(p => new PaymentView(p.Id, p.ReceiptNumber, p.Date, p.Amount, p.Method, p.Note, db.Payments.Any(r => r.ReversesPaymentId == p.Id), p.ReversesPaymentId != null)).ToListAsync();
            result.Add(new AccountView(unit.Id, unit.Label, building.Name, building.Id, building.Nif, building.Iban, unit.PaymentReference, person, name, group.Any(x => x.o.To is null),
                charges.Where(c => c.DueDate <= clock.Today).Sum(c => c.Outstanding),
                payments.Sum(p => p.Amount) - charges.Sum(c => c.Paid), charges, payments));
        }
        return result.OrderByDescending(a => a.CurrentOwner).ThenBy(a => a.BuildingName).ThenBy(a => a.UnitLabel).ToList();
    }

    public async Task<List<DebtView>> Debts(Guid buildingId)
    {
        var today = clock.Today;
        var units = await db.Units.Where(u => u.BuildingId == buildingId).ToDictionaryAsync(u => u.Id, u => u.Label);
        var late = (await ledger.Charges(db.Charges.Where(c => units.Keys.Contains(c.UnitId) && c.DueDate < today)).ToListAsync()).Where(c => c.Outstanding > 0).ToList();
        var people = late.Select(c => c.PersonId).Distinct().ToList();
        var names = await db.People.Where(p => people.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        var interest = await ledger.Interest(buildingId);
        var cases = (await db.LegalCases.Where(c => c.BuildingId == buildingId && c.ClosedOn == null && c.UnitId != null).Select(c => new { c.UnitId, c.PersonId }).ToListAsync()).Select(c => (c.UnitId!.Value, c.PersonId!.Value)).ToHashSet();
        return late.GroupBy(c => (c.UnitId, c.PersonId)).Select(g =>
        {
            var oldest = g.Min(c => c.DueDate);
            var deadline = DebtRules.LegalActionDeadline(oldest);
            return new DebtView(g.Key.UnitId, units[g.Key.UnitId], g.Key.PersonId, names[g.Key.PersonId], g.Sum(c => c.Outstanding),
                oldest, today.DayNumber - oldest.DayNumber, deadline, deadline.DayNumber - today.DayNumber, DebtRules.LegalActionMinimum(today.Year), interest.GetValueOrDefault(g.Key), cases.Contains(g.Key));
        }).OrderByDescending(d => d.DaysLate).ThenBy(d => d.UnitLabel).ToList();
    }

    public async Task<List<MapRow>> Map(Guid buildingId, int year)
    {
        var (start, end, today) = (new DateOnly(year, 1, 1), new DateOnly(year + 1, 1, 1), clock.Today);
        var units = await db.Units.Where(u => u.BuildingId == buildingId).OrderBy(u => u.Label).Select(u => new
        {
            u.Id, u.Label,
            Owner = db.Ownerships.Where(o => o.UnitId == u.Id && o.To == null).Join(db.People, o => o.PersonId, p => p.Id, (o, p) => p.Name).FirstOrDefault(),
        }).ToListAsync();
        var ids = units.Select(u => u.Id).ToList();
        var charges = (await ledger.Charges(db.Charges.Where(c => ids.Contains(c.UnitId) && (c.Kind == ChargeKind.Quota || c.Kind == ChargeKind.Reserve) && c.Period >= start && c.Period < end)).ToListAsync())
            .ToLookup(c => (c.UnitId, c.Period.Month));
        return units.Select(u => new MapRow(u.Id, u.Label, u.Owner, Enumerable.Range(1, 12).Select(month =>
        {
            var cell = charges[(u.Id, month)].ToList();
            decimal amount = cell.Sum(c => c.Amount), paid = cell.Sum(c => c.Paid);
            var status = cell.Count == 0 ? "none" : paid >= amount ? "paid" : cell.Any(c => c.DueDate < today) ? (paid > 0 ? "partial" : "late") : "open";
            return new MonthCell(month, amount, paid, status);
        }).ToList())).ToList();
    }

    public async Task<YearAccounts> Year(Guid buildingId, int year)
    {
        var (start, end) = (new DateOnly(year, 1, 1), new DateOnly(year + 1, 1, 1));
        var units = await db.Units.Where(u => u.BuildingId == buildingId).Select(u => u.Id).ToListAsync();
        var budgets = await db.Budgets.Where(b => b.BuildingId == buildingId && b.Year == year).OrderBy(b => b.FromMonth).ToListAsync();
        decimal budgetedQuotas = 0, budgetedReserve = 0;
        for (var i = 0; i < budgets.Count; i++)
        {
            var id = budgets[i].Id;
            var (from, to) = (budgets[i].FromMonth, i + 1 < budgets.Count ? budgets[i + 1].FromMonth - 1 : 12);
            foreach (var s in await db.BudgetShares.Where(s => s.BudgetId == id).ToListAsync())
            {
                budgetedQuotas += Money.SplitIntoMonths(s.AnnualQuota)[(from - 1)..to].Sum();
                budgetedReserve += Money.SplitIntoMonths(s.AnnualReserve)[(from - 1)..to].Sum();
            }
        }
        var charged = await db.Charges.Where(c => units.Contains(c.UnitId) && c.Period >= start && c.Period < end).GroupBy(c => c.Kind).Select(g => new { g.Key, Total = g.Sum(c => c.Amount) }).ToListAsync();
        decimal Charged(ChargeKind kind) => charged.SingleOrDefault(c => c.Key == kind)?.Total ?? 0;
        var received = await db.Payments.Where(p => units.Contains(p.UnitId) && p.Date >= start && p.Date < end).SumAsync(p => p.Amount);
        var expenses = db.Expenses.Where(x => x.BuildingId == buildingId);
        var inYear = expenses.Where(x => x.Date >= start && x.Date < end);
        // The fund carries over from year to year, so its balance counts everything paid into it so far.
        var reserveIn = await db.Allocations.Join(db.Charges.Where(c => c.Kind == ChargeKind.Reserve && units.Contains(c.UnitId)), a => a.ChargeId, c => c.Id, (a, c) => a.Amount).SumAsync();
        var reserveAdjustments = await db.ManualLines.Where(l => l.Account == ChartOfAccounts.ReserveFund && db.ManualEntries.Any(m => m.Id == l.ManualEntryId && m.BuildingId == buildingId)).SumAsync(l => l.Credit - l.Debit);
        return new YearAccounts(year, budgetedQuotas, budgetedReserve, Charged(ChargeKind.Quota), Charged(ChargeKind.Reserve), Charged(ChargeKind.Extra), Charged(ChargeKind.Interest) + Charged(ChargeKind.Penalty), received,
            await inYear.Where(x => !x.PaidFromReserve).SumAsync(x => x.Amount), await inYear.Where(x => x.PaidFromReserve).SumAsync(x => x.Amount),
            reserveIn + reserveAdjustments - await expenses.Where(x => x.PaidFromReserve).SumAsync(x => x.Amount));
    }
}
