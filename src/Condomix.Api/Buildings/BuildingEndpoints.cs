using System.Security.Cryptography;
using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;
using static Condomix.Domain.Language;

namespace Condomix.Api.Buildings;

public static class BuildingEndpoints
{
    public record BuildingInput(string Name, string Address, string PostalCode, string City, string Nif, string Iban, int DueDay);
    public record UnitInput(string Label, UnitType Type, decimal Permilage);
    public record PersonInput(string Name, string? Nif = null, string? Email = null, string? Phone = null);
    public record OwnerInput(Guid PersonId, DateOnly From);

    public static void MapBuildings(this IEndpointRouteBuilder app)
    {
        var buildings = app.MapGroup("/buildings").RequireAuthorization(Access.Staff);
        buildings.MapGet("/", async (AppDb db) => await db.Buildings.OrderBy(b => b.Name).Select(b => new
        {
            b.Id, b.Name, b.Address, b.City, b.Archived,
            hasRecords = db.Budgets.Any(x => x.BuildingId == b.Id) || db.Documents.Any(x => x.BuildingId == b.Id) || db.Works.Any(x => x.BuildingId == b.Id) || db.LegalCases.Any(x => x.BuildingId == b.Id) || db.Incidents.Any(x => x.BuildingId == b.Id) || db.MaintenanceTasks.Any(x => x.BuildingId == b.Id) || db.Expenses.Any(x => x.BuildingId == b.Id) || db.BankTransactions.Any(x => x.BuildingId == b.Id) || db.ManualEntries.Any(x => x.BuildingId == b.Id) || db.Assemblies.Any(x => x.BuildingId == b.Id)
                || db.Units.Any(u => u.BuildingId == b.Id && (db.Charges.Any(c => c.UnitId == u.Id) || db.Payments.Any(p => p.UnitId == u.Id) || db.DebtStatements.Any(s => s.UnitId == u.Id))),
            units = db.Units.Count(u => u.BuildingId == b.Id),
            permilage = db.Units.Where(u => u.BuildingId == b.Id).Sum(u => u.Permilage),
        }).ToListAsync());
        buildings.MapGet("/{id:guid}", async (Guid id, AppDb db) =>
            await db.Buildings.SingleOrDefaultAsync(b => b.Id == id) is { } building ? Results.Ok(building) : Results.NotFound());
        buildings.MapPost("/", async (BuildingInput body, AppDb db) =>
        {
            if (Check(body) is { } error) return Problem(error);
            var building = new Building();
            Apply(body, building);
            db.Add(building);
            await db.SaveChangesAsync();
            return Results.Created($"/api/buildings/{building.Id}", building);
        });
        buildings.MapPut("/{id:guid}", async (Guid id, BuildingInput body, AppDb db) =>
        {
            if (await db.Buildings.SingleOrDefaultAsync(b => b.Id == id) is not { } building) return Results.NotFound();
            if (Check(body) is { } error) return Problem(error);
            Apply(body, building);
            await db.SaveChangesAsync();
            return Results.Ok(building);
        });

        // Deletes a building that was never used. With money records it is only archived, because those are kept.
        buildings.MapPost("/{id:guid}/remove", async (Guid id, AppDb db) =>
        {
            if (await db.Buildings.SingleOrDefaultAsync(b => b.Id == id) is not { } building) return Results.NotFound();
            var units = await db.Units.Where(u => u.BuildingId == id).ToListAsync();
            var ids = units.Select(u => u.Id).ToList();
            var used = await db.Budgets.AnyAsync(x => x.BuildingId == id) || await db.Documents.AnyAsync(x => x.BuildingId == id) || await db.Works.AnyAsync(x => x.BuildingId == id) || await db.LegalCases.AnyAsync(x => x.BuildingId == id) || await db.Incidents.AnyAsync(x => x.BuildingId == id) || await db.MaintenanceTasks.AnyAsync(x => x.BuildingId == id) || await db.Expenses.AnyAsync(x => x.BuildingId == id) || await db.BankTransactions.AnyAsync(x => x.BuildingId == id) || await db.ManualEntries.AnyAsync(x => x.BuildingId == id) || await db.Assemblies.AnyAsync(x => x.BuildingId == id)
                || await db.Charges.AnyAsync(c => ids.Contains(c.UnitId)) || await db.Payments.AnyAsync(p => ids.Contains(p.UnitId)) || await db.DebtStatements.AnyAsync(s => ids.Contains(s.UnitId));
            if (used) building.Archived = true;
            else
            {
                db.RemoveRange(await db.Announcements.Where(x => x.BuildingId == id).ToListAsync());
                db.RemoveRange(await db.InsurancePolicies.Where(x => x.BuildingId == id).ToListAsync());
                db.RemoveRange(await db.Ownerships.Where(o => ids.Contains(o.UnitId)).ToListAsync());
                db.RemoveRange(units);
                db.Remove(building);
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { archived = used });
        });
        buildings.MapPost("/{id:guid}/restore", async (Guid id, AppDb db) =>
        {
            if (await db.Buildings.SingleOrDefaultAsync(b => b.Id == id) is not { } building) return Results.NotFound();
            building.Archived = false;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        buildings.MapGet("/{id:guid}/units", async (Guid id, AppDb db) => await db.Units.Where(u => u.BuildingId == id).OrderBy(u => u.Label).Select(u => new
        {
            u.Id, u.Label, u.Type, u.Permilage, u.PaymentReference,
            owner = db.Ownerships.Where(o => o.UnitId == u.Id && o.To == null)
                .Join(db.People, o => o.PersonId, p => p.Id, (o, p) => new { p.Id, p.Name, o.From }).FirstOrDefault(),
        }).ToListAsync());
        buildings.MapPost("/{id:guid}/units", async (Guid id, UnitInput body, AppDb db) =>
        {
            if (!await db.Buildings.AnyAsync(b => b.Id == id)) return Results.NotFound();
            if (await CheckUnit(db, id, null, body) is { } error) return Problem(error);
            var unit = new Unit { BuildingId = id, Label = body.Label.Trim(), Type = body.Type, Permilage = body.Permilage, PaymentReference = NewReference() };
            db.Add(unit);
            await db.SaveChangesAsync();
            return Results.Created($"/api/units/{unit.Id}", unit);
        });

        var units = app.MapGroup("/units").RequireAuthorization(Access.Staff);
        units.MapPut("/{id:guid}", async (Guid id, UnitInput body, AppDb db) =>
        {
            if (await db.Units.SingleOrDefaultAsync(u => u.Id == id) is not { } unit) return Results.NotFound();
            if (await CheckUnit(db, unit.BuildingId, id, body) is { } error) return Problem(error);
            (unit.Label, unit.Type, unit.Permilage) = (body.Label.Trim(), body.Type, body.Permilage);
            await db.SaveChangesAsync();
            return Results.Ok(unit);
        });
        units.MapPost("/{id:guid}/owner", async (Guid id, OwnerInput body, AppDb db) =>
        {
            if (!await db.Units.AnyAsync(u => u.Id == id) || !await db.People.AnyAsync(p => p.Id == body.PersonId)) return Results.NotFound();
            var current = await db.Ownerships.SingleOrDefaultAsync(o => o.UnitId == id && o.To == null);
            if (current is not null)
            {
                if (current.PersonId == body.PersonId) return Problem("Esta pessoa já é proprietária da fração.", "This person already owns the unit.");
                if (body.From <= current.From) return Problem($"A data tem de ser posterior a {current.From:dd/MM/yyyy}, quando o proprietário atual comprou.", $"The date must be after {current.From:dd/MM/yyyy}, when the current owner bought it.");
                if (await db.Charges.AnyAsync(c => c.UnitId == id && c.Period >= body.From && c.PersonId == current.PersonId))
                    return Problem("Já existem quotas emitidas ao proprietário atual depois dessa data.", "Fees have already been issued to the current owner after that date.");
                current.To = body.From;
            }
            // Two steps, so the database never sees two current owners.
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.SaveChangesAsync();
            db.Add(new Ownership { UnitId = id, PersonId = body.PersonId, From = body.From });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.NoContent();
        });

        var people = app.MapGroup("/people").RequireAuthorization(Access.Staff);
        people.MapGet("/", async (AppDb db) => await db.People.OrderBy(p => p.Name).Select(p => new
        {
            p.Id, p.Name, p.Nif, p.Email, p.Phone,
            units = db.Ownerships.Where(o => o.PersonId == p.Id && o.To == null)
                .Join(db.Units, o => o.UnitId, u => u.Id, (o, u) => u)
                .Join(db.Buildings, u => u.BuildingId, b => b.Id, (u, b) => b.Name + ", " + u.Label).ToList(),
            hasAccount = db.Users.Any(u => u.PersonId == p.Id && u.PasswordHash != null),
        }).ToListAsync());
        people.MapPost("/", async (PersonInput body, AppDb db) => await SavePerson(new Person(), body, db));
        people.MapPut("/{id:guid}", async (Guid id, PersonInput body, AppDb db) =>
            await db.People.SingleOrDefaultAsync(p => p.Id == id) is { } person ? await SavePerson(person, body, db) : Results.NotFound());
        people.MapPost("/{id:guid}/invite", async (Guid id, AppDb db, UserManager<AppUser> users, CompanyMail mail) =>
        {
            if (await db.People.SingleOrDefaultAsync(p => p.Id == id) is not { } person) return Results.NotFound();
            if (person.Email is null) return Problem("Adicione primeiro o e-mail desta pessoa.", "Add this person's email first.");
            return await Invite(new AppUser { FullName = person.Name, Email = person.Email, Role = UserRole.Owner, PersonId = person.Id, CompanyId = person.CompanyId }, users, db, mail);
        });
        people.MapPost("/{id:guid}/password-link", async (Guid id, Tenant tenant, AppDb db, UserManager<AppUser> users) =>
            await db.Users.SingleOrDefaultAsync(u => u.PersonId == id && u.CompanyId == tenant.CompanyId && u.PasswordHash != null) is { } user
                ? Results.Ok(new { path = await PasswordLinks.Create(users, user) }) : Results.NotFound());
    }

    private static async Task<IResult> SavePerson(Person person, PersonInput body, AppDb db)
    {
        if (string.IsNullOrWhiteSpace(body.Name)) return Problem("Preencha o nome.", "Fill in the name.");
        if (!string.IsNullOrWhiteSpace(body.Nif) && !Identifiers.IsValidNif(body.Nif.Trim())) return Problem("O NIF não é válido.", "The tax number (NIF) is not valid.");
        (person.Name, person.Nif, person.Email, person.Phone) = (body.Name.Trim(), Clean(body.Nif), Clean(body.Email), Clean(body.Phone));
        if (db.Entry(person).State == EntityState.Detached) db.Add(person);
        await db.SaveChangesAsync();
        return Results.Ok(person);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? Check(BuildingInput b) =>
        string.IsNullOrWhiteSpace(b.Name) ? Say("Preencha o nome do condomínio.", "Fill in the name of the building.")
        : !Identifiers.IsValidNif(b.Nif) ? Say("O NIF do condomínio não é válido.", "The tax number (NIF) of the building is not valid.")
        : !Identifiers.IsValidIban(b.Iban) ? Say("O IBAN não é válido.", "The IBAN is not valid.")
        : b.DueDay is < 1 or > 28 ? Say("O dia de vencimento tem de estar entre 1 e 28.", "The due day must be between 1 and 28.") : null;

    private static void Apply(BuildingInput from, Building to) =>
        (to.Name, to.Address, to.PostalCode, to.City, to.Nif, to.Iban, to.DueDay) =
        (from.Name.Trim(), from.Address.Trim(), from.PostalCode.Trim(), from.City.Trim(), from.Nif, Identifiers.NormalizeIban(from.Iban), from.DueDay);

    private static async Task<string?> CheckUnit(AppDb db, Guid buildingId, Guid? unitId, UnitInput body)
    {
        if (string.IsNullOrWhiteSpace(body.Label)) return Say("Preencha a identificação da fração.", "Fill in the name of the unit.");
        if (body.Permilage <= 0 || decimal.Round(body.Permilage, 3) != body.Permilage) return Say("A permilagem tem de ser superior a zero, com até 3 casas decimais.", "The share must be greater than zero, with up to 3 decimal places.");
        var others = await db.Units.Where(u => u.BuildingId == buildingId && u.Id != unitId).Select(u => new { u.Label, u.Permilage }).ToListAsync();
        if (others.Any(u => u.Label == body.Label.Trim())) return Say("Já existe uma fração com esta identificação.", "There is already a unit with this name.");
        var free = Quotas.TotalPermilage - others.Sum(u => u.Permilage);
        return body.Permilage > free ? Say($"Só restam {free:0.###} de permilagem neste condomínio.", $"Only {free:0.###} of the 1000 shares are left in this building.") : null;
    }

    /// <summary>Short and without look-alike characters, because people copy it by hand.</summary>
    public static string NewReference() => "CDX" + RandomNumberGenerator.GetString("ABCDEFGHJKMNPQRSTUVWXYZ23456789", 6);
}
