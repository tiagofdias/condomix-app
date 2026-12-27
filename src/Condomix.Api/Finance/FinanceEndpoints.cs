using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;

namespace Condomix.Api.Finance;

public static class FinanceEndpoints
{
    public record BudgetInput(int Year, int FromMonth, decimal AnnualAmount, decimal ReservePercent);
    public record ExtraInput(string Description, decimal Amount, DateOnly DueDate);
    public record PaymentInput(Guid UnitId, DateOnly Date, decimal Amount, PaymentMethod Method, Guid? PersonId = null, string? Note = null);
    public record ReverseInput(string Reason);
    public record ExpenseInput(DateOnly Date, string Supplier, string Category, string Description, decimal Amount, bool PaidFromReserve);
    public record StatementInput(string Csv);
    public record MatchInput(Guid UnitId, Guid? PersonId = null);

    public static void MapFinance(this IEndpointRouteBuilder app)
    {
        var building = app.MapGroup("/buildings/{id:guid}").RequireAuthorization(Access.Staff).AddEndpointFilter(async (context, next) =>
        {
            var id = Guid.Parse((string)context.HttpContext.GetRouteValue("id")!);
            var db = context.HttpContext.RequestServices.GetRequiredService<AppDb>();
            if (await db.Buildings.SingleOrDefaultAsync(b => b.Id == id) is not { } found) return Results.NotFound();
            if (found.Archived && !HttpMethods.IsGet(context.HttpContext.Request.Method)) return Problem("Este condomínio está arquivado. Reponha-o para continuar.");
            return await next(context);
        });

        building.MapGet("/budgets", async (Guid id, AppDb db) => await db.Budgets.Where(b => b.BuildingId == id).OrderByDescending(b => b.Year).ThenByDescending(b => b.FromMonth).ToListAsync());
        building.MapPost("/budgets", async (Guid id, BudgetInput body, AppDb db, Ledger ledger) =>
        {
            await ledger.ApproveBudget(await db.Buildings.SingleAsync(b => b.Id == id), body.Year, body.FromMonth, body.AnnualAmount, body.ReservePercent);
            return Results.NoContent();
        });
        building.MapPost("/issue-quotas", async (Guid id, AppDb db, Ledger ledger) => await ledger.IssueQuotas(await db.Buildings.SingleAsync(b => b.Id == id)));
        building.MapPost("/extra-charges", async (Guid id, ExtraInput body, AppDb db, Ledger ledger) =>
        {
            await ledger.AddExtraCharge(await db.Buildings.SingleAsync(b => b.Id == id), body.Description, body.Amount, body.DueDate);
            return Results.NoContent();
        });
        building.MapGet("/map/{year:int}", (Guid id, int year, AccountViews views) => views.Map(id, year));
        building.MapGet("/debts", (Guid id, AccountViews views) => views.Debts(id));
        building.MapGet("/accounts/{year:int}", (Guid id, int year, AccountViews views) => views.Year(id, year));

        building.MapGet("/expenses", async (Guid id, AppDb db) => await db.Expenses.Where(x => x.BuildingId == id).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.Date, x.Supplier, x.Category, x.Description, x.Amount, x.PaidFromReserve, isReversal = x.ReversesExpenseId != null, cancelled = db.Expenses.Any(r => r.ReversesExpenseId == x.Id) }).ToListAsync());
        building.MapPost("/expenses", async (Guid id, ExpenseInput body, AppDb db) =>
        {
            Ledger.CheckAmount(body.Amount);
            if (string.IsNullOrWhiteSpace(body.Description)) return Problem("Descreva a despesa.");
            db.Add(new Expense { BuildingId = id, Date = body.Date, Supplier = body.Supplier.Trim(), Category = body.Category.Trim(), Description = body.Description.Trim(), Amount = body.Amount, PaidFromReserve = body.PaidFromReserve });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        building.MapGet("/bank", (Guid id, AppDb db, Ledger ledger) => BankLines(id, db, ledger));
        building.MapPost("/bank", async (Guid id, StatementInput body, AppDb db) =>
        {
            var lines = BankStatement.Parse(body.Csv);
            var credits = lines.Where(l => l.Amount > 0).ToList();
            var known = (await db.BankTransactions.Where(t => t.BuildingId == id).Select(t => new { t.Date, t.Description, t.Amount, t.Occurrence }).ToListAsync()).ToHashSet();
            var added = 0;
            foreach (var group in credits.GroupBy(l => l))
                for (var i = 0; i < group.Count(); i++)
                {
                    var (date, description, amount) = group.Key;
                    if (known.Contains(new { Date = date, Description = description, Amount = amount, Occurrence = i })) continue;
                    db.Add(new BankTransaction { BuildingId = id, Date = date, Description = description, Amount = amount, Occurrence = i });
                    added++;
                }
            await db.SaveChangesAsync();
            return Results.Ok(new { added, repeated = credits.Count - added, debits = lines.Count(l => l.Amount < 0) });
        });

        var bank = app.MapGroup("/bank-transactions/{id:guid}").RequireAuthorization(Access.Staff);
        bank.MapPost("/match", async (Guid id, MatchInput body, AppDb db, Ledger ledger) =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "BankTransactions" WHERE "Id" = {id} FOR UPDATE""");
            if (await db.BankTransactions.SingleOrDefaultAsync(t => t.Id == id) is not { } line) return Results.NotFound();
            if (line.PaymentId is not null) return Problem("Este movimento já foi associado a um pagamento.");
            if (!await db.Units.AnyAsync(u => u.Id == body.UnitId && u.BuildingId == line.BuildingId)) return Problem("A fração não pertence a este condomínio.");
            var payment = await ledger.AddPayment(body.UnitId, body.PersonId, line.Date, line.Amount, PaymentMethod.Transfer, line.Description);
            (line.PaymentId, line.Ignored) = (payment.Id, false);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.NoContent();
        });
        bank.MapPost("/ignore", async (Guid id, AppDb db) =>
        {
            if (await db.BankTransactions.SingleOrDefaultAsync(t => t.Id == id && t.PaymentId == null) is not { } line) return Results.NotFound();
            line.Ignored = true;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        var staff = app.MapGroup("").RequireAuthorization(Access.Staff);
        staff.MapGet("/units/{id:guid}/accounts", (Guid id, AccountViews views) => views.Accounts(id, null));
        staff.MapPost("/payments", async (PaymentInput body, AppDb db, Ledger ledger) =>
        {
            if (!await db.Units.AnyAsync(u => u.Id == body.UnitId)) return Results.NotFound();
            var payment = await ledger.AddPayment(body.UnitId, body.PersonId, body.Date, body.Amount, body.Method, body.Note);
            return Results.Ok(new { payment.Id, payment.ReceiptNumber });
        });
        staff.MapPost("/payments/{id:guid}/reverse", async (Guid id, ReverseInput body, AppDb db, Ledger ledger) =>
        {
            if (await db.Payments.SingleOrDefaultAsync(p => p.Id == id) is not { } payment) return Results.NotFound();
            await ledger.ReversePayment(payment, body.Reason);
            return Results.NoContent();
        });
        staff.MapPost("/expenses/{id:guid}/reverse", async (Guid id, AppDb db, LisbonClock clock) =>
        {
            if (await db.Expenses.SingleOrDefaultAsync(x => x.Id == id) is not { } expense) return Results.NotFound();
            if (expense.ReversesExpenseId is not null || await db.Expenses.AnyAsync(x => x.ReversesExpenseId == id)) return Problem("Esta despesa já foi anulada.");
            db.Add(new Expense
            {
                BuildingId = expense.BuildingId, Date = clock.Today, Supplier = expense.Supplier, Category = expense.Category, Amount = -expense.Amount,
                Description = $"Anulação: {expense.Description}", PaidFromReserve = expense.PaidFromReserve, ReversesExpenseId = id,
            });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // The owner page. Everything is limited to the person linked to the account.
        var mine = app.MapGroup("/my").RequireAuthorization(Access.Owner);
        mine.MapGet("/accounts", (ClaimsPrincipal user, AccountViews views) => views.Accounts(null, user.PersonId()));
        mine.MapGet("/buildings/{id:guid}/accounts/{year:int}", async (Guid id, int year, ClaimsPrincipal user, AppDb db, AccountViews views) =>
        {
            var person = user.PersonId();
            var owns = await db.Ownerships.AnyAsync(o => o.PersonId == person && o.To == null && db.Units.Any(u => u.Id == o.UnitId && u.BuildingId == id));
            return owns ? Results.Ok(await views.Year(id, year)) : Results.NotFound();
        });
    }

    /// <summary>Called on a schedule by GitHub Actions, because the free host sleeps and cannot run its own timer.</summary>
    public static void MapJobs(this IEndpointRouteBuilder app) => app.MapPost("/jobs/issue-quotas", async (HttpRequest request, IConfiguration config, IServiceScopeFactory scopes, AppDb outer) =>
    {
        var key = config["Jobs:Key"];
        if (string.IsNullOrEmpty(key) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(request.Headers["X-Job-Key"].ToString())))
            return Results.NotFound();
        var issued = 0;
        foreach (var company in await outer.Users.Select(u => u.CompanyId).Distinct().ToListAsync())
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<Tenant>().CompanyId = company;
            var (db, ledger) = (scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider.GetRequiredService<Ledger>());
            foreach (var building in await db.Buildings.Where(b => !b.Archived).ToListAsync()) issued += (await ledger.IssueQuotas(building)).Issued;
        }
        return Results.Ok(new { issued });
    }).AllowAnonymous().RequireRateLimiting("auth");

    private static async Task<object> BankLines(Guid buildingId, AppDb db, Ledger ledger)
    {
        var lines = await db.BankTransactions.Where(t => t.BuildingId == buildingId && t.PaymentId == null && !t.Ignored).OrderBy(t => t.Date).ThenBy(t => t.Description).ThenBy(t => t.Occurrence).ToListAsync();
        var units = await db.Units.Where(u => u.BuildingId == buildingId).ToListAsync();
        var ids = units.Select(u => u.Id).ToList();
        var owed = (await ledger.Charges(db.Charges.Where(c => ids.Contains(c.UnitId))).ToListAsync()).Where(c => c.Outstanding > 0)
            .GroupBy(c => c.UnitId).ToDictionary(g => g.Key, g => g.Sum(c => c.Outstanding));
        return lines.Select(line =>
        {
            var text = new string(line.Description.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            var byReference = units.Where(u => text.Contains(u.PaymentReference)).ToList();
            var byAmount = units.Where(u => owed.GetValueOrDefault(u.Id) == line.Amount).ToList();
            var (unit, reason) = byReference.Count == 1 ? (byReference[0], "reference") : byAmount.Count == 1 ? (byAmount[0], "amount") : (null, null);
            return new { line.Id, line.Date, line.Description, line.Amount, suggestedUnitId = unit?.Id, reason };
        }).ToList();
    }
}
