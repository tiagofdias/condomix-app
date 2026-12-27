using System.Security.Claims;
using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Api.Finance;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;

namespace Condomix.Api.Compliance;

public static class ComplianceEndpoints
{
    public record RequestInput(DateOnly RequestedOn);
    public record PolicyInput(Coverage Coverage, string Insurer, string Number, decimal InsuredAmount, DateOnly Until, Guid? UnitId = null);

    public static void Map(RouteGroupBuilder building, RouteGroupBuilder staff)
    {
        building.MapGet("/statements", (Guid id, AppDb db, Statements statements) => statements.List(db.DebtStatements.Where(s => db.Units.Any(u => u.Id == s.UnitId && u.BuildingId == id))));
        staff.MapPost("/units/{id:guid}/statements", async (Guid id, RequestInput body, AppDb db, Statements statements) =>
        {
            if (!await db.Units.AnyAsync(u => u.Id == id)) return Results.NotFound();
            if (await db.Ownerships.SingleOrDefaultAsync(o => o.UnitId == id && o.To == null) is not { } owner) return Problem("Esta fração não tem proprietário.", "This unit has no owner.");
            return Results.Ok(new { (await statements.Request(id, owner.PersonId, body.RequestedOn)).Id });
        });
        staff.MapPost("/statements/{id:guid}/issue", async (Guid id, AppDb db, Statements statements) =>
        {
            if (await db.DebtStatements.SingleOrDefaultAsync(s => s.Id == id) is not { } statement) return Results.NotFound();
            await statements.Issue(statement);
            return Results.NoContent();
        });
        staff.MapGet("/statements/{id:guid}", async (Guid id, AppDb db) =>
            await db.DebtStatements.SingleOrDefaultAsync(s => s.Id == id && s.IssuedOn != null) is { } statement ? Results.Ok(Statements.View(statement)) : Results.NotFound());

        building.MapGet("/insurance", async (Guid id, AppDb db, LisbonClock clock) =>
        {
            var units = await db.Units.Where(u => u.BuildingId == id).OrderBy(u => u.Label).Select(u => new { u.Id, u.Label }).ToListAsync();
            var policies = await db.InsurancePolicies.Where(p => p.BuildingId == id).OrderBy(p => p.Until).ToListAsync();
            var valid = policies.Where(p => p.Until >= clock.Today).ToList();
            var whole = valid.Any(p => p.Coverage == Coverage.WholeBuilding);
            return new
            {
                policies = policies.Select(p => new { p.Id, p.Coverage, p.UnitId, unit = units.SingleOrDefault(u => u.Id == p.UnitId)?.Label, p.Insurer, p.Number, p.InsuredAmount, p.Until, daysLeft = p.Until.DayNumber - clock.Today.DayNumber }),
                commonPartsCovered = whole || valid.Any(p => p.Coverage == Coverage.CommonParts),
                uncoveredUnits = whole ? [] : units.Where(u => !valid.Any(p => p.UnitId == u.Id)).Select(u => u.Label).ToList(),
            };
        });
        building.MapPost("/insurance", async (Guid id, PolicyInput body, AppDb db) =>
        {
            if (string.IsNullOrWhiteSpace(body.Insurer) || string.IsNullOrWhiteSpace(body.Number)) return Problem("Preencha a seguradora e o número da apólice.", "Fill in the insurer and the policy number.");
            Ledger.CheckAmount(body.InsuredAmount);
            if (body.Coverage == Coverage.Unit && !await db.Units.AnyAsync(u => u.Id == body.UnitId && u.BuildingId == id)) return Problem("Escolha a fração.", "Choose the unit.");
            db.Add(new InsurancePolicy { BuildingId = id, Coverage = body.Coverage, UnitId = body.Coverage == Coverage.Unit ? body.UnitId : null, Insurer = body.Insurer.Trim(), Number = body.Number.Trim(), InsuredAmount = body.InsuredAmount, Until = body.Until });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        staff.MapPost("/insurance/{id:guid}/remove", async (Guid id, AppDb db) =>
        {
            if (await db.InsurancePolicies.SingleOrDefaultAsync(p => p.Id == id) is not { } policy) return Results.NotFound();
            db.Remove(policy);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    public static void MapOwner(RouteGroupBuilder mine)
    {
        mine.MapGet("/statements", (ClaimsPrincipal user, AppDb db, Statements statements) => { var person = user.PersonId(); return statements.List(db.DebtStatements.Where(s => s.PersonId == person)); });
        mine.MapPost("/units/{id:guid}/statement", async (Guid id, ClaimsPrincipal user, AppDb db, Statements statements, LisbonClock clock) =>
        {
            var person = user.PersonId();
            if (!await db.Ownerships.AnyAsync(o => o.UnitId == id && o.PersonId == person && o.To == null)) return Results.NotFound();
            await statements.Request(id, person, clock.Today);
            return Results.NoContent();
        });
        mine.MapGet("/statements/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDb db) =>
        {
            var person = user.PersonId();
            return await db.DebtStatements.SingleOrDefaultAsync(s => s.Id == id && s.PersonId == person && s.IssuedOn != null) is { } statement ? Results.Ok(Statements.View(statement)) : Results.NotFound();
        });
    }
}
