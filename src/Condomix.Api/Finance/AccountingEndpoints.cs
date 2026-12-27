using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;

namespace Condomix.Api.Finance;

public static class AccountingEndpoints
{
    public record SupplierInput(string Name, string? Nif = null, string? Iban = null, string? Email = null, string? Phone = null);
    public record ExpenseInput(Guid SupplierId, DateOnly Date, string Account, string Description, decimal Amount, bool PaidFromReserve, DateOnly? DueDate = null, string? InvoiceNumber = null, MoneyAccount? PaidFrom = null);
    public record PayInput(DateOnly Date, decimal Amount, MoneyAccount Account);
    public record LineInput(string Account, decimal Debit, decimal Credit);
    public record EntryInput(DateOnly Date, string Description, List<LineInput> Lines);

    public static void Map(RouteGroupBuilder building, RouteGroupBuilder staff)
    {
        building.MapGet("/expenses", async (Guid id, AppDb db) => await db.Expenses.Where(x => x.BuildingId == id).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Select(x => new
        {
            x.Id, x.Date, x.DueDate, x.InvoiceNumber, x.Account, x.Description, x.Amount, x.PaidFromReserve,
            supplier = db.Suppliers.Where(s => s.Id == x.SupplierId).Select(s => s.Name).First(),
            paid = db.ExpensePayments.Where(p => p.ExpenseId == x.Id).Sum(p => p.Amount),
            isReversal = x.ReversesExpenseId != null, cancelled = db.Expenses.Any(r => r.ReversesExpenseId == x.Id),
        }).ToListAsync());
        building.MapPost("/expenses", async (Guid id, ExpenseInput body, Ledger ledger) =>
        {
            var expense = await ledger.AddExpense(new Expense
            {
                BuildingId = id, SupplierId = body.SupplierId, Date = body.Date, DueDate = body.DueDate ?? body.Date, InvoiceNumber = Clean(body.InvoiceNumber),
                Account = body.Account, Description = body.Description.Trim(), Amount = body.Amount, PaidFromReserve = body.PaidFromReserve,
            }, body.PaidFrom);
            return Results.Ok(new { expense.Id });
        });
        staff.MapPost("/expenses/{id:guid}/pay", async (Guid id, PayInput body, AppDb db, Ledger ledger) =>
        {
            if (!await db.Expenses.AnyAsync(x => x.Id == id)) return Results.NotFound();
            await ledger.PayExpense(id, body.Date, body.Amount, body.Account);
            return Results.NoContent();
        });
        staff.MapPost("/expenses/{id:guid}/reverse", async (Guid id, AppDb db, Ledger ledger) =>
        {
            if (!await db.Expenses.AnyAsync(x => x.Id == id)) return Results.NotFound();
            await ledger.ReverseExpense(id);
            return Results.NoContent();
        });

        staff.MapGet("/suppliers", async (AppDb db) => await db.Suppliers.OrderBy(s => s.Name).Select(s => new
        {
            s.Id, s.Name, s.Nif, s.Iban, s.Email, s.Phone,
            owed = db.Expenses.Where(x => x.SupplierId == s.Id).Sum(x => x.Amount) - db.ExpensePayments.Where(p => db.Expenses.Any(x => x.Id == p.ExpenseId && x.SupplierId == s.Id)).Sum(p => p.Amount),
        }).ToListAsync());
        staff.MapPost("/suppliers", async (SupplierInput body, AppDb db) => await SaveSupplier(new Supplier(), body, db));
        staff.MapPut("/suppliers/{id:guid}", async (Guid id, SupplierInput body, AppDb db) =>
            await db.Suppliers.SingleOrDefaultAsync(s => s.Id == id) is { } supplier ? await SaveSupplier(supplier, body, db) : Results.NotFound());

        staff.MapGet("/chart-of-accounts", () => ChartOfAccounts.All);
        building.MapGet("/balances/{year:int}", async (Guid id, int year, Accounting accounting) => Books.TrialBalance(await accounting.Journal(id, year), year));
        building.MapGet("/journal/{year:int}", async (Guid id, int year, Accounting accounting, AppDb db) =>
        {
            var reversed = (await db.ManualEntries.Where(m => m.BuildingId == id && m.ReversesManualEntryId != null).ToListAsync()).SelectMany(m => new[] { m.Id, m.ReversesManualEntryId!.Value }).ToHashSet();
            return (await accounting.Journal(id, year)).Where(e => e.Date.Year == year)
                .Select((e, i) => new { number = i + 1, e.Date, e.Kind, e.SourceId, e.Description, e.Lines, canReverse = e.Kind == "manual" && !reversed.Contains(e.SourceId) });
        });
        building.MapGet("/report/{year:int}", (Guid id, int year, Accounting accounting) => accounting.Report(id, year));
        building.MapPost("/entries", async (Guid id, EntryInput body, Ledger ledger) =>
        {
            await ledger.AddManualEntry(id, body.Date, body.Description, body.Lines.Select(l => new JournalLine(l.Account, l.Debit, l.Credit)).ToList());
            return Results.NoContent();
        });
        staff.MapPost("/entries/{id:guid}/reverse", async (Guid id, AppDb db, Ledger ledger) =>
        {
            if (await db.ManualEntries.SingleOrDefaultAsync(m => m.Id == id) is not { } entry) return Results.NotFound();
            await ledger.ReverseManualEntry(entry);
            return Results.NoContent();
        });

        building.MapPost("/years/{year:int}/close", async (Guid id, int year, Ledger ledger) => { await ledger.CloseYear(id, year); return Results.NoContent(); });
        // Reopening undoes something the assembly approved, so staff cannot do it.
        building.MapPost("/years/{year:int}/reopen", async (Guid id, int year, AppDb db) =>
        {
            if (await db.ClosedYears.AnyAsync(c => c.BuildingId == id && c.Year > year)) return Problem("Reabra primeiro o ano mais recente.", "Reopen the most recent year first.");
            if (await db.ClosedYears.SingleOrDefaultAsync(c => c.BuildingId == id && c.Year == year) is not { } closed) return Results.NotFound();
            db.Remove(closed);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization(Access.Admin);
    }

    private static async Task<IResult> SaveSupplier(Supplier supplier, SupplierInput body, AppDb db)
    {
        if (string.IsNullOrWhiteSpace(body.Name)) return Problem("Preencha o nome.", "Fill in the name.");
        if (Clean(body.Nif) is { } nif && !Identifiers.IsValidNif(nif)) return Problem("O NIF não é válido.", "The tax number (NIF) is not valid.");
        if (Clean(body.Iban) is { } iban && !Identifiers.IsValidIban(iban)) return Problem("O IBAN não é válido.", "The IBAN is not valid.");
        (supplier.Name, supplier.Nif, supplier.Iban, supplier.Email, supplier.Phone) =
            (body.Name.Trim(), Clean(body.Nif), Clean(body.Iban) is { } text ? Identifiers.NormalizeIban(text) : null, Clean(body.Email), Clean(body.Phone));
        if (db.Entry(supplier).State == EntityState.Detached) db.Add(supplier);
        await db.SaveChangesAsync();
        return Results.Ok(supplier);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
