using Condomix.Api.Data;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;

namespace Condomix.Api.Finance;

public class LisbonClock(TimeProvider time)
{
    private static readonly TimeZoneInfo Lisbon = TimeZoneInfo.FindSystemTimeZoneById("Europe/Lisbon");
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Lisbon).DateTime);
}

public record ChargeStatus(Guid Id, Guid UnitId, Guid PersonId, ChargeKind Kind, DateOnly Period, DateOnly DueDate, string Description, decimal Amount, decimal Paid)
{
    public decimal Outstanding => Amount - Paid;
}

/// <summary>All rules that move money. Records are only ever added; a mistake is cancelled with an opposite record.</summary>
public class Ledger(AppDb db, Tenant tenant, LisbonClock clock)
{
    public IQueryable<ChargeStatus> Charges(IQueryable<Charge> charges) => charges.Select(c => new ChargeStatus(
        c.Id, c.UnitId, c.PersonId, c.Kind, c.Period, c.DueDate, c.Description, c.Amount,
        db.Allocations.Where(a => a.ChargeId == c.Id).Sum(a => a.Amount)));

    public async Task ApproveBudget(Building building, int year, int fromMonth, decimal annualAmount, decimal reservePercent)
    {
        if (year < clock.Today.Year - 5 || year > clock.Today.Year + 1) throw new DomainException("O ano do orçamento não é válido.");
        if (fromMonth is < 1 or > 12) throw new DomainException("O mês de início não é válido.");
        if (decimal.Round(annualAmount, 2) != annualAmount || decimal.Round(reservePercent, 2) != reservePercent) throw new DomainException("Use no máximo duas casas decimais.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var units = await LockUnits(building.Id);
        if (await db.Budgets.AnyAsync(b => b.BuildingId == building.Id && b.Year == year && b.FromMonth >= fromMonth))
            throw new DomainException("Já existe um orçamento aprovado para esse mês ou para um mês posterior.");
        var start = new DateOnly(year, fromMonth, 1);
        var end = new DateOnly(year + 1, 1, 1);
        if (await db.Charges.AnyAsync(c => c.BudgetId != null && c.Period >= start && c.Period < end && db.Units.Any(u => u.Id == c.UnitId && u.BuildingId == building.Id)))
            throw new DomainException("Já foram emitidas quotas a partir desse mês. Escolha um mês posterior.");

        var budget = new Budget { BuildingId = building.Id, Year = year, FromMonth = fromMonth, AnnualAmount = annualAmount, ReservePercent = reservePercent };
        db.Add(budget);
        var permilage = units.ToDictionary(u => u.Id, u => u.Permilage);
        foreach (var share in Quotas.Share(annualAmount, reservePercent, units.Select(u => new UnitShare(u.Id, u.Permilage)).ToList()))
            db.Add(new BudgetShare { BudgetId = budget.Id, UnitId = share.UnitId, Permilage = permilage[share.UnitId], AnnualQuota = share.AnnualQuota, AnnualReserve = share.AnnualReserve });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public record IssueResult(int Issued, int WithoutOwner);

    /// <summary>Issues every month up to the current one that is still missing. Safe to run any number of times.</summary>
    public async Task<IssueResult> IssueQuotas(Building building)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var units = await LockUnits(building.Id);
        var unitIds = units.Select(u => u.Id).ToList();
        var budgets = await db.Budgets.Where(b => b.BuildingId == building.Id).ToListAsync();
        var shares = (await db.BudgetShares.Where(s => unitIds.Contains(s.UnitId)).ToListAsync()).ToLookup(s => s.BudgetId);
        var owners = (await db.Ownerships.Where(o => unitIds.Contains(o.UnitId)).ToListAsync()).ToLookup(o => o.UnitId);
        var existing = (await db.Charges.Where(c => c.BudgetId != null && unitIds.Contains(c.UnitId)).Select(c => new { c.UnitId, c.Kind, c.Period }).ToListAsync()).ToHashSet();
        int issued = 0, withoutOwner = 0;

        foreach (var budget in budgets)
        {
            var lastMonth = budgets.Where(b => b.Year == budget.Year && b.FromMonth > budget.FromMonth).Select(b => b.FromMonth - 1).DefaultIfEmpty(12).Min();
            for (var month = budget.FromMonth; month <= lastMonth; month++)
            {
                var period = new DateOnly(budget.Year, month, 1);
                if (period > clock.Today) break;
                foreach (var share in shares[budget.Id])
                {
                    if (existing.Contains(new { share.UnitId, Kind = ChargeKind.Quota, Period = period })) continue;
                    var owner = owners[share.UnitId].SingleOrDefault(o => o.From <= period && (o.To is null || o.To > period));
                    if (owner is null) { withoutOwner++; continue; }
                    Add(ChargeKind.Quota, share.AnnualQuota, "Quota");
                    Add(ChargeKind.Reserve, share.AnnualReserve, "Fundo de reserva");
                    issued++;

                    void Add(ChargeKind kind, decimal annual, string name)
                    {
                        var amount = Money.SplitIntoMonths(annual)[month - 1];
                        if (amount > 0) db.Add(new Charge
                        {
                            UnitId = share.UnitId, PersonId = owner.PersonId, BudgetId = budget.Id, Kind = kind, Period = period, Amount = amount,
                            DueDate = new DateOnly(budget.Year, month, building.DueDay), Description = $"{name} {period:MM/yyyy}",
                        });
                    }
                }
            }
        }
        await db.SaveChangesAsync();
        if (issued > 0) foreach (var unit in units) await ApplyCredit(unit.Id);
        await transaction.CommitAsync();
        return new IssueResult(issued, withoutOwner);
    }

    public async Task AddExtraCharge(Building building, string description, decimal amount, DateOnly dueDate)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new DomainException("Descreva a quota extra.");
        CheckAmount(amount);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var units = await LockUnits(building.Id);
        if (units.Sum(u => u.Permilage) != Quotas.TotalPermilage) throw new DomainException("As permilagens das frações têm de somar 1000.");
        var owners = await db.Ownerships.Where(o => o.To == null).ToDictionaryAsync(o => o.UnitId, o => o.PersonId);
        if (units.FirstOrDefault(u => !owners.ContainsKey(u.Id)) is { } missing) throw new DomainException($"A fração {missing.Label} não tem proprietário.");
        var parts = Money.Split(amount, units.Select(u => u.Permilage).ToArray());
        for (var i = 0; i < units.Count; i++)
            if (parts[i] > 0) db.Add(new Charge
            {
                UnitId = units[i].Id, PersonId = owners[units[i].Id], Kind = ChargeKind.Extra, Amount = parts[i], DueDate = dueDate,
                Period = new DateOnly(dueDate.Year, dueDate.Month, 1), Description = description.Trim(),
            });
        await db.SaveChangesAsync();
        foreach (var unit in units) await ApplyCredit(unit.Id);
        await transaction.CommitAsync();
    }

    /// <summary>Records a payment. Joins the caller's transaction when there is one.</summary>
    public async Task<Payment> AddPayment(Guid unitId, Guid? personId, DateOnly date, decimal amount, PaymentMethod method, string? note)
    {
        CheckAmount(amount);
        if (date > clock.Today) throw new DomainException("A data do pagamento não pode ser no futuro.");
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        await LockUnit(unitId);
        var owners = await db.Ownerships.Where(o => o.UnitId == unitId).ToListAsync();
        var payer = personId ?? owners.SingleOrDefault(o => o.To is null)?.PersonId ?? throw new DomainException("Esta fração não tem proprietário.");
        if (owners.All(o => o.PersonId != payer)) throw new DomainException("Esta pessoa nunca foi proprietária da fração.");

        var payment = new Payment { UnitId = unitId, PersonId = payer, Date = date, Amount = amount, Method = method, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), ReceiptNumber = await NextReceipt() };
        db.Add(payment);
        await db.SaveChangesAsync();
        await ApplyCredit(unitId);
        if (transaction is not null) await transaction.CommitAsync();
        return payment;
    }

    public async Task ReversePayment(Payment payment, string reason)
    {
        if (payment.ReversesPaymentId is not null) throw new DomainException("Este registo já é uma anulação.");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Indique o motivo da anulação.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockUnit(payment.UnitId);
        if (await db.Payments.AnyAsync(p => p.ReversesPaymentId == payment.Id)) throw new DomainException("Este pagamento já foi anulado.");
        var reversal = new Payment
        {
            UnitId = payment.UnitId, PersonId = payment.PersonId, Date = clock.Today, Amount = -payment.Amount, Method = payment.Method,
            Note = reason.Trim(), ReversesPaymentId = payment.Id, ReceiptNumber = await NextReceipt(),
        };
        db.Add(reversal);
        foreach (var a in await db.Allocations.Where(a => a.PaymentId == payment.Id).ToListAsync())
            db.Add(new Allocation { PaymentId = reversal.Id, ChargeId = a.ChargeId, Amount = -a.Amount });
        // The bank line becomes free to match again.
        foreach (var line in await db.BankTransactions.Where(t => t.PaymentId == payment.Id).ToListAsync()) line.PaymentId = null;
        await db.SaveChangesAsync();
        await ApplyCredit(payment.UnitId);
        await transaction.CommitAsync();
    }

    /// <summary>Uses money that is not yet linked to a charge, always for the same person and unit.</summary>
    private async Task ApplyCredit(Guid unitId)
    {
        var payments = await db.Payments
            .Where(p => p.UnitId == unitId && p.ReversesPaymentId == null && !db.Payments.Any(r => r.ReversesPaymentId == p.Id))
            .Select(p => new { p.Id, p.PersonId, p.Date, p.ReceiptNumber, Free = p.Amount - db.Allocations.Where(a => a.PaymentId == p.Id).Sum(a => a.Amount) })
            .Where(p => p.Free > 0).OrderBy(p => p.Date).ThenBy(p => p.ReceiptNumber).ToListAsync();
        if (payments.Count == 0) return;
        var open = (await Charges(db.Charges.Where(c => c.UnitId == unitId)).ToListAsync()).Where(c => c.Outstanding > 0)
            .ToDictionary(c => c.Id, c => (c.PersonId, c.Kind, Charge: new OpenCharge(c.Id, c.DueDate, c.Outstanding)));
        foreach (var payment in payments)
            // On the same day the quota comes before the reserve fund.
            foreach (var part in PaymentAllocator.OldestFirst(payment.Free, open.Values.Where(o => o.PersonId == payment.PersonId).OrderBy(o => o.Kind).Select(o => o.Charge)))
            {
                db.Add(new Allocation { PaymentId = payment.Id, ChargeId = part.ChargeId, Amount = part.Amount });
                var (person, kind, charge) = open[part.ChargeId];
                open[part.ChargeId] = (person, kind, charge with { Outstanding = charge.Outstanding - part.Amount });
            }
        await db.SaveChangesAsync();
    }

    public static void CheckAmount(decimal amount)
    {
        if (amount <= 0) throw new DomainException("O valor tem de ser superior a zero.");
        if (decimal.Round(amount, 2) != amount) throw new DomainException("O valor só pode ter duas casas decimais.");
        if (amount >= 1_000_000_000) throw new DomainException("O valor é demasiado alto.");
    }

    // Locks make two people working on the same unit wait for each other.
    private Task LockUnit(Guid unitId) => db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Units" WHERE "Id" = {unitId} FOR UPDATE""");

    private async Task<List<Unit>> LockUnits(Guid buildingId)
    {
        await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Units" WHERE "BuildingId" = {buildingId} ORDER BY "Id" FOR UPDATE""");
        return await db.Units.Where(u => u.BuildingId == buildingId).OrderBy(u => u.Label).ToListAsync();
    }

    private async Task<int> NextReceipt() => (await db.Database.SqlQuery<int>(
        $"""UPDATE "Companies" SET "LastReceiptNumber" = "LastReceiptNumber" + 1 WHERE "Id" = {tenant.CompanyId} RETURNING "LastReceiptNumber" AS "Value" """).ToListAsync()).Single();
}
