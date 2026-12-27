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
        // A cancelled charge and the record that cancels it count as settled, so nothing is owed for either.
        c.ReversesChargeId != null || db.Charges.Any(r => r.ReversesChargeId == c.Id) ? c.Amount : db.Allocations.Where(a => a.ChargeId == c.Id).Sum(a => a.Amount)));

    public async Task ApproveBudget(Building building, int year, int fromMonth, decimal annualAmount, decimal reservePercent)
    {
        if (year < clock.Today.Year - 5 || year > clock.Today.Year + 1) throw new DomainException("O ano do orçamento não é válido.", "The year of the budget is not valid.");
        if (fromMonth is < 1 or > 12) throw new DomainException("O mês de início não é válido.", "The starting month is not valid.");
        if (decimal.Round(annualAmount, 2) != annualAmount || decimal.Round(reservePercent, 2) != reservePercent) throw new DomainException("Use no máximo duas casas decimais.", "Use two decimal places at most.");
        await RequireOpenYear(building.Id, new DateOnly(year, fromMonth, 1));
        await using var transaction = await db.Database.BeginTransactionAsync();
        var units = await LockUnits(building.Id);
        if (await db.Budgets.AnyAsync(b => b.BuildingId == building.Id && b.Year == year && b.FromMonth >= fromMonth))
            throw new DomainException("Já existe um orçamento aprovado para esse mês ou para um mês posterior.", "There is already an approved budget for that month or a later one.");
        var start = new DateOnly(year, fromMonth, 1);
        var end = new DateOnly(year + 1, 1, 1);
        if (await db.Charges.AnyAsync(c => c.BudgetId != null && c.Period >= start && c.Period < end && db.Units.Any(u => u.Id == c.UnitId && u.BuildingId == building.Id)))
            throw new DomainException("Já foram emitidas quotas a partir desse mês. Escolha um mês posterior.", "Fees have already been issued from that month on. Choose a later month.");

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
        var budgets = await db.Budgets.Where(b => b.BuildingId == building.Id && !db.ClosedYears.Any(c => c.BuildingId == b.BuildingId && c.Year >= b.Year)).ToListAsync();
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
        if (string.IsNullOrWhiteSpace(description)) throw new DomainException("Descreva a quota extra.", "Describe the extra fee.");
        CheckAmount(amount);
        await RequireOpenYear(building.Id, dueDate);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var units = await LockUnits(building.Id);
        if (units.Sum(u => u.Permilage) != Quotas.TotalPermilage) throw new DomainException("As permilagens das frações têm de somar 1000.", "The shares of the units must add up to 1000.");
        var owners = await db.Ownerships.Where(o => o.To == null).ToDictionaryAsync(o => o.UnitId, o => o.PersonId);
        if (units.FirstOrDefault(u => !owners.ContainsKey(u.Id)) is { } missing) throw new DomainException($"A fração {missing.Label} não tem proprietário.", $"Unit {missing.Label} has no owner.");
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

    /// <summary>Legal interest until today on each late debt, by unit and person. Interest and penalties do not earn interest.</summary>
    public async Task<Dictionary<(Guid Unit, Guid Person), decimal>> Interest(Guid buildingId)
    {
        var today = clock.Today;
        var charges = db.Charges.Where(c => c.DueDate < today && db.Units.Any(u => u.Id == c.UnitId && u.BuildingId == buildingId));
        var late = (await Charges(charges.Where(c => c.Kind != ChargeKind.Interest && c.Kind != ChargeKind.Penalty)).ToListAsync()).Where(c => c.Outstanding > 0);
        var charged = (await db.Charges.Where(c => c.Kind == ChargeKind.Interest && c.ReversesChargeId == null && !db.Charges.Any(r => r.ReversesChargeId == c.Id) && db.Units.Any(u => u.Id == c.UnitId && u.BuildingId == buildingId))
            .ToListAsync()).GroupBy(c => (c.UnitId, c.PersonId)).ToDictionary(g => g.Key, g => g.Max(c => c.Period));
        return late.GroupBy(c => (c.UnitId, c.PersonId)).ToDictionary(g => g.Key, g => decimal.Round(
            g.Sum(c => DebtRules.Interest(c.Outstanding, c.DueDate, charged.TryGetValue(g.Key, out var until) ? until : null, today)), 2, MidpointRounding.AwayFromZero));
    }

    public async Task ChargeInterest(Guid buildingId, Guid unitId, Guid personId)
    {
        await RequireOpenYear(buildingId, clock.Today);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockUnit(unitId);
        if ((await Interest(buildingId)).GetValueOrDefault((unitId, personId)) is not (> 0 and var amount)) throw new DomainException("Não há juros por lançar.", "There is no interest to charge.");
        AddLate(ChargeKind.Interest, unitId, personId, amount, clock.Today, $"Juros de mora até {clock.Today:dd/MM/yyyy}");
        await db.SaveChangesAsync();
        await ApplyCredit(unitId);
        await transaction.CommitAsync();
    }

    public async Task ChargePenalty(Guid buildingId, Guid unitId, Guid personId, decimal amount, DateOnly dueDate, string reason)
    {
        CheckAmount(amount);
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Indique a assembleia ou o artigo do regulamento que aprovou a multa.", "Write which meeting or which article of the rules approved the penalty.");
        if (dueDate < clock.Today) throw new DomainException("A data limite não pode ser no passado.", "The due date cannot be in the past.");
        await RequireOpenYear(buildingId, clock.Today);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockUnit(unitId);
        if (!await db.Ownerships.AnyAsync(o => o.UnitId == unitId && o.PersonId == personId)) throw new DomainException("Esta pessoa nunca foi proprietária da fração.", "This person has never owned the unit.");
        AddLate(ChargeKind.Penalty, unitId, personId, amount, dueDate, $"Multa: {reason.Trim()}");
        await db.SaveChangesAsync();
        await ApplyCredit(unitId);
        await transaction.CommitAsync();
    }

    private void AddLate(ChargeKind kind, Guid unitId, Guid personId, decimal amount, DateOnly dueDate, string description) =>
        db.Add(new Charge { UnitId = unitId, PersonId = personId, Kind = kind, Period = clock.Today, DueDate = dueDate, Amount = amount, Description = description });

    /// <summary>Cancels interest or a penalty. Money already paid for it goes to the other debts, or stays as credit.</summary>
    public async Task ReverseLateCharge(Charge charge, string reason)
    {
        if (charge.Kind is not (ChargeKind.Interest or ChargeKind.Penalty) || charge.ReversesChargeId is not null) throw new DomainException("Só pode anular juros e multas.", "You can only reverse interest and penalties.");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Indique o motivo da anulação.", "Write the reason for the reversal.");
        await RequireOpenYear(await db.Units.Where(u => u.Id == charge.UnitId).Select(u => u.BuildingId).SingleAsync(), clock.Today);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockUnit(charge.UnitId);
        if (await db.Charges.AnyAsync(c => c.ReversesChargeId == charge.Id)) throw new DomainException("Este valor já foi anulado.", "This amount has already been reversed.");
        foreach (var paid in await db.Allocations.Where(a => a.ChargeId == charge.Id).GroupBy(a => a.PaymentId).Select(g => new { g.Key, Amount = g.Sum(a => a.Amount) }).Where(p => p.Amount != 0).ToListAsync())
            db.Add(new Allocation { PaymentId = paid.Key, ChargeId = charge.Id, Amount = -paid.Amount });
        db.Add(new Charge
        {
            UnitId = charge.UnitId, PersonId = charge.PersonId, Kind = charge.Kind, Period = clock.Today, DueDate = clock.Today,
            Amount = -charge.Amount, Description = $"Anulação de {charge.Description}: {reason.Trim()}", ReversesChargeId = charge.Id,
        });
        await db.SaveChangesAsync();
        await ApplyCredit(charge.UnitId);
        await transaction.CommitAsync();
    }

    /// <summary>Records a payment. Joins the caller's transaction when there is one.</summary>
    public async Task<Payment> AddPayment(Guid unitId, Guid? personId, DateOnly date, decimal amount, PaymentMethod method, string? note)
    {
        CheckAmount(amount);
        if (date > clock.Today) throw new DomainException("A data do pagamento não pode ser no futuro.", "The payment date cannot be in the future.");
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        await LockUnit(unitId);
        await RequireOpenYear(await db.Units.Where(u => u.Id == unitId).Select(u => u.BuildingId).SingleAsync(), date);
        var owners = await db.Ownerships.Where(o => o.UnitId == unitId).ToListAsync();
        var payer = personId ?? owners.SingleOrDefault(o => o.To is null)?.PersonId ?? throw new DomainException("Esta fração não tem proprietário.", "This unit has no owner.");
        if (owners.All(o => o.PersonId != payer)) throw new DomainException("Esta pessoa nunca foi proprietária da fração.", "This person has never owned the unit.");

        var payment = new Payment { UnitId = unitId, PersonId = payer, Date = date, Amount = amount, Method = method, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(), ReceiptNumber = await NextReceipt() };
        db.Add(payment);
        await db.SaveChangesAsync();
        await ApplyCredit(unitId);
        if (transaction is not null) await transaction.CommitAsync();
        return payment;
    }

    public async Task ReversePayment(Payment payment, string reason)
    {
        if (payment.ReversesPaymentId is not null) throw new DomainException("Este registo já é uma anulação.", "This record is already a reversal.");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Indique o motivo da anulação.", "Write the reason for the reversal.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await LockUnit(payment.UnitId);
        if (await db.Payments.AnyAsync(p => p.ReversesPaymentId == payment.Id)) throw new DomainException("Este pagamento já foi anulado.", "This payment has already been reversed.");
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

    public async Task<Expense> AddExpense(Expense expense, MoneyAccount? paidFrom)
    {
        CheckAmount(expense.Amount);
        if (string.IsNullOrWhiteSpace(expense.Description)) throw new DomainException("Descreva a despesa.", "Describe the expense.");
        if (!ChartOfAccounts.IsExpense(expense.Account)) throw new DomainException("Escolha o tipo de despesa.", "Choose the type of expense.");
        if (!await db.Suppliers.AnyAsync(s => s.Id == expense.SupplierId)) throw new DomainException("Escolha o fornecedor.", "Choose the supplier.");
        if (expense.InvoiceNumber is { } number && await db.Expenses.AnyAsync(x => x.SupplierId == expense.SupplierId && x.InvoiceNumber == number && x.ReversesExpenseId == null && !db.Expenses.Any(r => r.ReversesExpenseId == x.Id)))
            throw new DomainException($"A fatura {number} deste fornecedor já foi registada.", $"Invoice {number} from this supplier is already recorded.");
        await RequireOpenYear(expense.BuildingId, expense.Date);
        await using var transaction = await db.Database.BeginTransactionAsync();
        db.Add(expense);
        await db.SaveChangesAsync();
        if (paidFrom is { } account) await PayExpense(expense.Id, expense.Date, expense.Amount, account);
        await transaction.CommitAsync();
        return expense;
    }

    /// <summary>Records money paid to a supplier. Joins the caller's transaction when there is one.</summary>
    public async Task PayExpense(Guid expenseId, DateOnly date, decimal amount, MoneyAccount account)
    {
        CheckAmount(amount);
        if (date > clock.Today) throw new DomainException("A data do pagamento não pode ser no futuro.", "The payment date cannot be in the future.");
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        var expense = await LockExpense(expenseId);
        await RequireOpenYear(expense.BuildingId, date);
        var unpaid = expense.Amount - await db.ExpensePayments.Where(p => p.ExpenseId == expenseId).SumAsync(p => p.Amount);
        if (expense.ReversesExpenseId is not null || await db.Expenses.AnyAsync(x => x.ReversesExpenseId == expenseId)) throw new DomainException("Esta despesa foi anulada.", "This expense was reversed.");
        if (amount > unpaid) throw new DomainException($"Só faltam pagar {unpaid.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-PT"))} € desta despesa.", $"Only €{unpaid.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} of this expense is left to pay.");
        db.Add(new ExpensePayment { ExpenseId = expenseId, Date = date, Amount = amount, Account = account });
        await db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
    }

    /// <summary>Cancels an expense and every payment made for it.</summary>
    public async Task ReverseExpense(Guid id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var expense = await LockExpense(id);
        if (expense.ReversesExpenseId is not null || await db.Expenses.AnyAsync(x => x.ReversesExpenseId == id)) throw new DomainException("Esta despesa já foi anulada.", "This expense has already been reversed.");
        foreach (var paid in await db.ExpensePayments.Where(p => p.ExpenseId == id).ToListAsync())
            db.Add(new ExpensePayment { ExpenseId = id, Date = clock.Today, Amount = -paid.Amount, Account = paid.Account, ReversesExpensePaymentId = paid.Id });
        db.Add(new Expense
        {
            BuildingId = expense.BuildingId, SupplierId = expense.SupplierId, Date = clock.Today, DueDate = clock.Today, InvoiceNumber = expense.InvoiceNumber, Account = expense.Account,
            Amount = -expense.Amount, Description = $"Anulação: {expense.Description}", PaidFromReserve = expense.PaidFromReserve, ReversesExpenseId = id,
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task AddManualEntry(Guid buildingId, DateOnly date, string description, IReadOnlyList<JournalLine> lines, Guid? reverses = null)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new DomainException("Descreva o lançamento.", "Describe the entry.");
        if (date > clock.Today) throw new DomainException("A data não pode ser no futuro.", "The date cannot be in the future.");
        Books.CheckManual(lines);
        await RequireOpenYear(buildingId, date);
        var entry = new ManualEntry { BuildingId = buildingId, Date = date, Description = description.Trim(), ReversesManualEntryId = reverses };
        db.Add(entry);
        db.AddRange(lines.Select(l => new ManualLine { ManualEntryId = entry.Id, Account = l.Account, Debit = l.Debit, Credit = l.Credit }));
        await db.SaveChangesAsync();
    }

    public async Task ReverseManualEntry(ManualEntry entry)
    {
        if (entry.ReversesManualEntryId is not null || await db.ManualEntries.AnyAsync(m => m.ReversesManualEntryId == entry.Id)) throw new DomainException("Este lançamento já foi anulado.", "This entry has already been reversed.");
        var lines = await db.ManualLines.Where(l => l.ManualEntryId == entry.Id).ToListAsync();
        await AddManualEntry(entry.BuildingId, clock.Today, $"Anulação: {entry.Description}", lines.Select(l => new JournalLine(l.Account, l.Credit, l.Debit)).ToList(), entry.Id);
    }

    public async Task CloseYear(Guid buildingId, int year)
    {
        if (year >= clock.Today.Year) throw new DomainException("Só pode fechar um ano que já terminou.", "You can only close a year that is over.");
        if (await db.ClosedYears.AnyAsync(c => c.BuildingId == buildingId && c.Year == year)) throw new DomainException("Este ano já está fechado.", "This year is already closed.");
        db.Add(new ClosedYear { BuildingId = buildingId, Year = year });
        await db.SaveChangesAsync();
    }

    private async Task RequireOpenYear(Guid buildingId, DateOnly date)
    {
        // Closing a year freezes the ones before it too, because their balances carry over.
        if (await db.ClosedYears.AnyAsync(c => c.BuildingId == buildingId && c.Year >= date.Year)) throw new DomainException($"As contas de {date.Year} estão fechadas. Use uma data posterior.", $"The accounts for {date.Year} are closed. Use a later date.");
    }

    private async Task<Expense> LockExpense(Guid id)
    {
        await db.Database.ExecuteSqlAsync($"""SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 0))""");
        return await db.Expenses.SingleAsync(x => x.Id == id);
    }

    public static void CheckAmount(decimal amount)
    {
        if (amount <= 0) throw new DomainException("O valor tem de ser superior a zero.", "The amount must be greater than zero.");
        if (decimal.Round(amount, 2) != amount) throw new DomainException("O valor só pode ter duas casas decimais.", "The amount can only have two decimal places.");
        if (amount >= 1_000_000_000) throw new DomainException("O valor é demasiado alto.", "The amount is too high.");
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
