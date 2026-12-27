using System.Security.Claims;
using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Api.Finance;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;

namespace Condomix.Api.Compliance;

public static class CaseEndpoints
{
    public record CaseInput(CaseKind Kind, string Title, DateOnly StartedOn, bool Confidential, string? Number = null, string? Court = null, DateOnly? ClosedOn = null, Guid? UnitId = null, Guid? PersonId = null);
    public record EventInput(DateOnly Date, string Text);
    public record InformedInput(DateOnly On);

    public static void Map(RouteGroupBuilder building)
    {
        building.MapGet("/cases", (Guid id, AppDb db) => List(db, db.LegalCases.Where(c => c.BuildingId == id)));
        building.MapPost("/cases", (Guid id, CaseInput body, AppDb db, LisbonClock clock) => Save(db, clock, new LegalCase { BuildingId = id }, body, true));
        building.MapPut("/cases/{item:guid}", async (Guid id, Guid item, CaseInput body, AppDb db, LisbonClock clock) =>
            await Find(db, id, item) is { } found ? await Save(db, clock, found, body, false) : Results.NotFound());
        building.MapPost("/cases/{item:guid}/events", async (Guid id, Guid item, EventInput body, AppDb db, LisbonClock clock) =>
        {
            if (await Find(db, id, item) is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(body.Text)) return Problem("Escreva o que aconteceu.", "Write what happened.");
            if (body.Date > clock.Today) return Problem("A data não pode ser no futuro.", "The date cannot be in the future.");
            db.Add(new CaseEvent { LegalCaseId = item, Date = body.Date, Text = body.Text.Trim() });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        building.MapPost("/cases/{item:guid}/informed", async (Guid id, Guid item, InformedInput body, AppDb db, LisbonClock clock) =>
        {
            if (await Find(db, id, item) is not { } found) return Results.NotFound();
            if (body.On > clock.Today || body.On < found.StartedOn) return Problem("A data do aviso tem de ficar entre o início do processo e hoje.", "The date must be between the start of the case and today.");
            found.InformedOn = body.On;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    public static void MapOwner(RouteGroupBuilder mine) => mine.MapGet("/cases", (ClaimsPrincipal user, AppDb db) =>
    {
        var person = user.PersonId();
        return List(db, db.LegalCases.Where(c => !c.Confidential && db.Units.Any(u => u.BuildingId == c.BuildingId && db.Ownerships.Any(o => o.UnitId == u.Id && o.PersonId == person && o.To == null))));
    });

    private static Task<LegalCase?> Find(AppDb db, Guid building, Guid item) => db.LegalCases.SingleOrDefaultAsync(c => c.Id == item && c.BuildingId == building);

    private static async Task<IResult> Save(AppDb db, LisbonClock clock, LegalCase item, CaseInput body, bool isNew)
    {
        if (string.IsNullOrWhiteSpace(body.Title)) return Problem("Escreva o assunto do processo.", "Write the subject of the case.");
        if (body.StartedOn > clock.Today || body.ClosedOn > clock.Today) return Problem("A data não pode ser no futuro.", "The date cannot be in the future.");
        if (body.ClosedOn < body.StartedOn) return Problem("O processo não pode acabar antes de começar.", "The case cannot end before it starts.");
        if (body.UnitId is null != body.PersonId is null) return Problem("Escolha a fração e o devedor.", "Choose the unit and the debtor.");
        if (body.UnitId is { } unit && !await db.Ownerships.AnyAsync(o => o.UnitId == unit && o.PersonId == body.PersonId && db.Units.Any(u => u.Id == unit && u.BuildingId == item.BuildingId))) return Problem("Escolha a fração e o devedor.", "Choose the unit and the debtor.");
        (item.Kind, item.Title, item.Number, item.Court, item.StartedOn, item.ClosedOn, item.Confidential, item.UnitId, item.PersonId) =
            (body.Kind, body.Title.Trim(), Clean(body.Number), Clean(body.Court), body.StartedOn, body.ClosedOn, body.Confidential, body.UnitId, body.PersonId);
        if (isNew) db.Add(item);
        await db.SaveChangesAsync();
        return Results.NoContent();

        static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static async Task<object> List(AppDb db, IQueryable<LegalCase> cases)
    {
        var list = await (from c in cases join b in db.Buildings on c.BuildingId equals b.Id orderby c.ClosedOn != null, c.StartedOn descending select new { c, b.Name }).ToListAsync();
        var ids = list.Select(x => x.c.Id).ToList();
        var events = (await db.CaseEvents.Where(e => ids.Contains(e.LegalCaseId)).OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToListAsync()).ToLookup(e => e.LegalCaseId);
        return list.Select(x => new
        {
            x.c.Id, building = x.Name, x.c.Kind, x.c.Title, x.c.Number, x.c.Court, x.c.StartedOn, x.c.ClosedOn, x.c.Confidential, x.c.InformedOn, x.c.UnitId, x.c.PersonId,
            // The first notice is due at once, the next ones every six months while the process is open.
            nextNotice = x.c.Confidential || (x.c.ClosedOn is not null && x.c.InformedOn >= x.c.ClosedOn) ? (DateOnly?)null
                : x.c.InformedOn is not { } informed ? x.c.StartedOn : x.c.ClosedOn is { } closed ? closed : informed.AddMonths(DebtRules.CaseNoticeMonths),
            events = events[x.c.Id].Select(e => new { e.Id, e.Date, e.Text }),
        });
    }
}
