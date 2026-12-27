using System.Globalization;
using Condomix.Api.Data;
using Condomix.Api.Finance;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;
using static Condomix.Domain.Language;

namespace Condomix.Api.Documents;

public static class WorkEndpoints
{
    public record WorkInput(string Title, WorkKind Kind, bool FewerQuotesAllowed);

    public static void Map(RouteGroupBuilder building)
    {
        building.MapGet("/works", async (Guid id, AppDb db) =>
        {
            var works = await db.Works.Where(w => w.BuildingId == id).OrderByDescending(w => w.Id).ToListAsync();
            var quotes = await (from q in db.Quotes join w in db.Works on q.WorkId equals w.Id join s in db.Suppliers on q.SupplierId equals s.Id where w.BuildingId == id
                                orderby q.Amount select new { q.Id, q.WorkId, supplier = s.Name, q.Date, q.Amount, q.Note, q.DocumentId, q.Chosen }).ToListAsync();
            return works.Select(w =>
            {
                var own = quotes.Where(q => q.WorkId == w.Id).ToList();
                return new { w.Id, w.Title, w.Kind, w.FewerQuotesAllowed, quotes = own, missingQuotes = Missing(w, own.Count) };
            });
        });
        building.MapPost("/works", async (Guid id, WorkInput body, AppDb db) =>
        {
            if (string.IsNullOrWhiteSpace(body.Title)) return Problem("Escreva que obra é.", "Write what the works are.");
            db.Add(new Work { BuildingId = id, Title = body.Title.Trim(), Kind = body.Kind, FewerQuotesAllowed = body.FewerQuotesAllowed });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        var work = building.MapGroup("/works/{work:guid}");
        work.MapPut("", async (Guid id, Guid work, WorkInput body, AppDb db) =>
        {
            if (await Find(db, id, work) is not { } found) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(body.Title)) return Problem("Escreva que obra é.", "Write what the works are.");
            (found.Title, found.Kind, found.FewerQuotesAllowed) = (body.Title.Trim(), body.Kind, body.FewerQuotesAllowed);
            var quotes = await db.Quotes.Where(q => q.WorkId == work).ToListAsync();
            if (quotes.Any(q => q.Chosen) && Missing(found, quotes.Count) > 0) return Problem("Já há um orçamento escolhido e esta obra passaria a precisar de três.", "A quote has already been chosen, and these works would now need three.");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        work.MapPost("/remove", async (Guid id, Guid work, AppDb db) =>
        {
            if (await Find(db, id, work) is not { } found) return Results.NotFound();
            var quotes = await db.Quotes.Where(q => q.WorkId == work).ToListAsync();
            if (quotes.Any(q => q.Chosen)) return Problem("Esta obra já tem um orçamento escolhido e não pode ser apagada.", "These works already have a chosen quote and cannot be deleted.");
            db.RemoveRange(quotes);
            db.Remove(found);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        work.MapPost("/quotes", async (Guid id, Guid work, HttpRequest request, AppDb db) =>
        {
            if (await Find(db, id, work) is not { } found) return Results.NotFound();
            var form = await DocumentEndpoints.ReadForm(request);
            if (!Guid.TryParse(form["supplier"], out var supplierId) || await db.Suppliers.SingleOrDefaultAsync(s => s.Id == supplierId) is not { } supplier) return Problem("Escolha o fornecedor.", "Choose the supplier.");
            if (!decimal.TryParse(form["amount"], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)) return Problem("Escreva o valor.", "Write the amount.");
            Ledger.CheckAmount(amount);
            if (await db.Quotes.AnyAsync(q => q.WorkId == work && q.SupplierId == supplierId)) return Problem("Esta empresa já tem um orçamento para esta obra. Os orçamentos têm de ser de empresas diferentes.", "This company already has a quote for these works. The quotes must come from different companies.");
            var date = DocumentEndpoints.ReadDate(form);
            var quote = new Quote { WorkId = work, SupplierId = supplierId, Date = date, Amount = amount, Note = form["note"].ToString().Trim() is { Length: > 0 } note ? note : null };
            if (form.Files["file"] is { Length: > 0 } file)
                quote.DocumentId = (await DocumentEndpoints.Add(db, id, file, Say($"Orçamento de {supplier.Name}: {found.Title}", $"Quote from {supplier.Name}: {found.Title}"), DocumentCategory.Quote, date, false)).Id;
            db.Add(quote);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        work.MapPost("/quotes/{quote:guid}/choose", async (Guid id, Guid work, Guid quote, AppDb db) =>
        {
            if (await Find(db, id, work) is not { } found) return Results.NotFound();
            var quotes = await db.Quotes.Where(q => q.WorkId == work).ToListAsync();
            if (quotes.SingleOrDefault(q => q.Id == quote) is not { } chosen) return Results.NotFound();
            if (Missing(found, quotes.Count) is > 0 and var missing) return Problem(missing == 1 ? "Falta 1 orçamento de outra empresa." : $"Faltam {missing} orçamentos de outras empresas.",
                missing == 1 ? "1 more quote from another company is needed." : $"{missing} more quotes from other companies are needed.");
            // The database allows one chosen quote, so the old choice is taken back first.
            await using var transaction = await db.Database.BeginTransactionAsync();
            foreach (var other in quotes) other.Chosen = false;
            await db.SaveChangesAsync();
            chosen.Chosen = true;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.NoContent();
        });
        work.MapPost("/quotes/{quote:guid}/remove", async (Guid id, Guid work, Guid quote, AppDb db) =>
        {
            if (await Find(db, id, work) is not { } found) return Results.NotFound();
            var quotes = await db.Quotes.Where(q => q.WorkId == work).ToListAsync();
            if (quotes.SingleOrDefault(q => q.Id == quote) is not { } gone) return Results.NotFound();
            if (gone.Chosen) return Problem("Este orçamento foi o escolhido e não pode ser apagado.", "This quote was chosen and cannot be deleted.");
            if (quotes.Any(q => q.Chosen) && Missing(found, quotes.Count - 1) > 0) return Problem("A obra já tem um orçamento escolhido e precisa de manter três.", "The works already have a chosen quote and must keep three.");
            db.Remove(gone);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    private static Task<Work?> Find(AppDb db, Guid building, Guid work) => db.Works.SingleOrDefaultAsync(w => w.Id == work && w.BuildingId == building);

    private static int Missing(Work work, int quotes) => work.Kind == WorkKind.Ordinary || work.FewerQuotesAllowed ? 0 : Math.Max(0, DebtRules.QuotesNeeded - quotes);
}
