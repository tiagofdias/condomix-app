using System.Text.Json;
using Condomix.Api.Data;
using Condomix.Api.Finance;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;

namespace Condomix.Api.Compliance;

public record StatementLine(string Description, decimal Amount, DateOnly CreatedOn, DateOnly DueDate, string Debtor);
public record StatementContent(string Building, string Address, string BuildingNif, string Iban, string PaymentReference, string Unit, decimal Permilage, string Owner, string? OwnerNif, string Company,
    decimal MonthlyQuota, decimal MonthlyReserve, int DueDay, IReadOnlyList<StatementLine> Upcoming, IReadOnlyList<StatementLine> Debts);

public class Statements(AppDb db, Ledger ledger, LisbonClock clock)
{
    public async Task<DebtStatement> Request(Guid unitId, Guid personId, DateOnly on)
    {
        if (on > clock.Today) throw new DomainException("A data do pedido não pode ser no futuro.", "The date of the request cannot be in the future.");
        if (await db.DebtStatements.AnyAsync(s => s.UnitId == unitId && s.IssuedOn == null)) throw new DomainException("Já há um pedido por responder para esta fração.", "This unit already has a request waiting for an answer.");
        var statement = new DebtStatement { UnitId = unitId, PersonId = personId, RequestedOn = on };
        db.Add(statement);
        await db.SaveChangesAsync();
        return statement;
    }

    public async Task Issue(DebtStatement statement)
    {
        if (statement.IssuedOn is not null) throw new DomainException("Esta declaração já foi emitida.", "This statement has already been issued.");
        var today = clock.Today;
        var unit = await db.Units.SingleAsync(u => u.Id == statement.UnitId);
        var building = await db.Buildings.SingleAsync(b => b.Id == unit.BuildingId);
        var owner = await db.People.SingleAsync(p => p.Id == statement.PersonId);
        var share = await (from s in db.BudgetShares join b in db.Budgets on s.BudgetId equals b.Id
                           where s.UnitId == unit.Id && b.Year == today.Year && b.FromMonth <= today.Month orderby b.FromMonth descending select s).FirstOrDefaultAsync();
        var open = (await ledger.Charges(db.Charges.Where(c => c.UnitId == unit.Id).OrderBy(c => c.DueDate).ThenBy(c => c.Kind)).ToListAsync()).Where(c => c.Outstanding > 0).ToList();
        var people = open.Select(c => c.PersonId).Distinct().ToList();
        var names = await db.People.Where(p => people.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        var lines = open.Select(c => new StatementLine(c.Description, c.Outstanding, c.Period, c.DueDate, names[c.PersonId])).ToList();
        decimal Month(decimal? annual) => annual is { } amount ? Money.SplitIntoMonths(amount)[today.Month - 1] : 0;

        statement.Content = JsonSerializer.Serialize(new StatementContent(building.Name, $"{building.Address}, {building.PostalCode} {building.City}", building.Nif, building.Iban, unit.PaymentReference,
            unit.Label, unit.Permilage, owner.Name, owner.Nif, await db.Companies.Select(c => c.Name).SingleAsync(), Month(share?.AnnualQuota), Month(share?.AnnualReserve), building.DueDay,
            // On the due date itself the owner can still pay in time.
            lines.Where(l => l.DueDate >= today).ToList(), lines.Where(l => l.DueDate < today).ToList()));
        statement.IssuedOn = today;
        await db.SaveChangesAsync();
    }

    public async Task<object> List(IQueryable<DebtStatement> statements) => (await (from s in statements join u in db.Units on s.UnitId equals u.Id join p in db.People on s.PersonId equals p.Id
        orderby s.RequestedOn descending select new { s.Id, s.UnitId, unit = u.Label, person = p.Name, s.RequestedOn, s.IssuedOn }).ToListAsync())
        .Select(s => new { s.Id, s.UnitId, s.unit, s.person, s.RequestedOn, s.IssuedOn, deadline = s.RequestedOn.AddDays(DebtRules.StatementDays) });

    public static object View(DebtStatement s) => new { s.Id, s.RequestedOn, s.IssuedOn, content = JsonSerializer.Deserialize<StatementContent>(s.Content!) };
}
