using System.Security.Claims;
using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Api.Documents;
using Condomix.Api.Finance;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;
using static Condomix.Domain.Language;

namespace Condomix.Api.Upkeep;

/// <summary>Incidents, regular maintenance and announcements of a building.</summary>
public static class UpkeepEndpoints
{
    private const int OpenIncidentsPerPerson = 20, WarningDays = 30;

    public record AnswerInput(IncidentStatus Status, string? Text = null);
    public record NoteInput(string Text);
    public record TaskInput(string Title, int EveryMonths, DateOnly NextOn, bool Stopped = false, Guid? SupplierId = null);
    public record AnnouncementInput(string Title, string Text, DateOnly? Until = null, bool Email = false);

    public static void Map(RouteGroupBuilder building)
    {
        building.MapGet("/alerts", async (Guid id, AppDb db, LisbonClock clock) =>
        {
            var soon = clock.Today.AddDays(WarningDays);
            return new { newIncidents = await db.Incidents.CountAsync(i => i.BuildingId == id && i.Status == IncidentStatus.New), dueMaintenance = await db.MaintenanceTasks.CountAsync(t => t.BuildingId == id && !t.Stopped && t.NextOn <= soon) };
        });

        building.MapGet("/incidents", (Guid id, AppDb db) => Incidents(db, db.Incidents.Where(i => i.BuildingId == id)));
        building.MapPost("/incidents", async (Guid id, HttpRequest request, AppDb db, LisbonClock clock) =>
        {
            var form = await DocumentEndpoints.ReadForm(request);
            return await Report(db, clock, id, null, form);
        });
        building.MapPost("/incidents/{incident:guid}/answer", async (Guid id, Guid incident, AnswerInput body, AppDb db, LisbonClock clock) =>
        {
            if (await db.Incidents.SingleOrDefaultAsync(i => i.Id == incident && i.BuildingId == id) is not { } found) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(body.Text) && body.Status == found.Status) return Problem("Escreva uma resposta ou mude o estado.", "Write an answer or change the status.");
            if (body.Status != found.Status) (found.Status, found.SolvedOn) = (body.Status, body.Status == IncidentStatus.Solved ? clock.Today : null);
            if (!string.IsNullOrWhiteSpace(body.Text)) db.Add(new IncidentNote { IncidentId = incident, Date = clock.Today, Text = body.Text.Trim(), FromStaff = true });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        building.MapGet("/maintenance", async (Guid id, AppDb db, LisbonClock clock) =>
        {
            var tasks = await (from t in db.MaintenanceTasks where t.BuildingId == id orderby t.Stopped, t.NextOn
                               select new { t, supplier = db.Suppliers.Where(s => s.Id == t.SupplierId).Select(s => s.Name).FirstOrDefault() }).ToListAsync();
            var ids = tasks.Select(x => x.t.Id).ToList();
            var records = (await db.MaintenanceRecords.Where(x => ids.Contains(x.MaintenanceTaskId)).OrderByDescending(x => x.DoneOn).ToListAsync()).ToLookup(x => x.MaintenanceTaskId);
            return tasks.Select(x => new
            {
                x.t.Id, x.t.Title, x.t.SupplierId, x.supplier, x.t.EveryMonths, x.t.NextOn, x.t.Stopped, daysLeft = x.t.NextOn.DayNumber - clock.Today.DayNumber,
                records = records[x.t.Id].Select(d => new { d.Id, d.DoneOn, d.Note, d.DocumentId }),
            });
        });
        building.MapPost("/maintenance", (Guid id, TaskInput body, AppDb db) => SaveTask(db, new MaintenanceTask { BuildingId = id }, body, true));
        building.MapPut("/maintenance/{task:guid}", async (Guid id, Guid task, TaskInput body, AppDb db) =>
            await db.MaintenanceTasks.SingleOrDefaultAsync(t => t.Id == task && t.BuildingId == id) is { } found ? await SaveTask(db, found, body, false) : Results.NotFound());
        building.MapPost("/maintenance/{task:guid}/done", async (Guid id, Guid task, HttpRequest request, AppDb db, LisbonClock clock) =>
        {
            if (await db.MaintenanceTasks.SingleOrDefaultAsync(t => t.Id == task && t.BuildingId == id) is not { } found) return Results.NotFound();
            var form = await DocumentEndpoints.ReadForm(request);
            var date = DocumentEndpoints.ReadDate(form);
            if (date > clock.Today) return Problem("A data não pode ser no futuro.", "The date cannot be in the future.");
            var record = new MaintenanceRecord { MaintenanceTaskId = task, DoneOn = date, Note = form["note"].ToString().Trim() is { Length: > 0 } note ? note : null };
            if (form.Files["file"] is { Length: > 0 } file) record.DocumentId = (await DocumentEndpoints.Add(db, id, file, $"{found.Title}, {date:dd/MM/yyyy}", DocumentCategory.Other, date, false)).Id;
            db.Add(record);
            // An older record that is added late does not move the next date back.
            if (date.AddMonths(found.EveryMonths) is var next && !await db.MaintenanceRecords.AnyAsync(x => x.MaintenanceTaskId == task && x.DoneOn > date)) found.NextOn = next;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        building.MapGet("/announcements", (Guid id, AppDb db) => Announcements(db, db.Announcements.Where(a => a.BuildingId == id)));
        building.MapPost("/announcements", async (Guid id, AnnouncementInput body, ClaimsPrincipal user, AppDb db, LisbonClock clock, CompanyMail mail) =>
        {
            if (string.IsNullOrWhiteSpace(body.Title) || string.IsNullOrWhiteSpace(body.Text)) return Problem("Escreva o título e o texto do aviso.", "Write the title and the text of the announcement.");
            if (body.Until < clock.Today) return Problem("A data final não pode ser no passado.", "The end date cannot be in the past.");
            db.Add(new Announcement { BuildingId = id, Title = body.Title.Trim(), Text = body.Text.Trim(), PublishedOn = clock.Today, Until = body.Until });
            if (!body.Email) { await db.SaveChangesAsync(); return Results.Ok(new { emailed = 0, failed = Array.Empty<string>() }); }
            var building = await db.Buildings.SingleAsync(b => b.Id == id);
            var people = (await db.People.Where(p => p.Email != null && db.Ownerships.Any(o => o.PersonId == p.Id && o.To == null && db.Units.Any(u => u.Id == o.UnitId && u.BuildingId == id)))
                .Select(p => new Recipient(p.Email!, p.Name)).ToListAsync()).DistinctBy(p => p.Email.ToLowerInvariant()).ToList();
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.SaveChangesAsync();
            // Over the daily limit nothing is sent, and nothing is published either.
            var failed = await mail.Send(people, $"{building.Name}: {body.Title.Trim()}", $"{body.Text.Trim()}\n\n{building.Name}\n{mail.Link("/")}", user.UserId());
            await transaction.CommitAsync();
            return Results.Ok(new { emailed = people.Count - failed.Count, failed = failed.Select(p => p.Name) });
        });
        building.MapPost("/announcements/{announcement:guid}/remove", async (Guid id, Guid announcement, AppDb db) =>
        {
            if (await db.Announcements.SingleOrDefaultAsync(a => a.Id == announcement && a.BuildingId == id) is not { } found) return Results.NotFound();
            db.Remove(found);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    public static void MapOwner(RouteGroupBuilder mine)
    {
        mine.MapGet("/announcements", (ClaimsPrincipal user, AppDb db, LisbonClock clock) =>
        {
            var (buildings, today) = (Buildings(db, user), clock.Today);
            return Announcements(db, db.Announcements.Where(a => (a.Until == null || a.Until >= today) && buildings.Any(b => b.Id == a.BuildingId)));
        });
        mine.MapGet("/buildings", async (ClaimsPrincipal user, AppDb db) => await Buildings(db, user).OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync());
        // Each owner follows their own incidents. Those of a neighbour may be private.
        mine.MapGet("/incidents", (ClaimsPrincipal user, AppDb db) => { var person = user.PersonId(); return Incidents(db, db.Incidents.Where(i => i.PersonId == person)); });
        mine.MapPost("/incidents", async (HttpRequest request, ClaimsPrincipal user, AppDb db, LisbonClock clock) =>
        {
            var person = user.PersonId();
            var form = await DocumentEndpoints.ReadForm(request);
            if (!Guid.TryParse(form["building"], out var building) || !await Buildings(db, user).AnyAsync(b => b.Id == building && !b.Archived)) return Results.NotFound();
            // Photos take space in the free database, so one account cannot send them without end.
            if (await db.Incidents.CountAsync(i => i.PersonId == person && i.Status != IncidentStatus.Solved) >= OpenIncidentsPerPerson) return Problem("Já tem muitas ocorrências por resolver. Espere pela resposta da administração.", "You already have many open issues. Wait for the management to answer.");
            return await Report(db, clock, building, person, form);
        });
        mine.MapPost("/incidents/{incident:guid}/notes", async (Guid incident, NoteInput body, ClaimsPrincipal user, AppDb db, LisbonClock clock) =>
        {
            var person = user.PersonId();
            if (await db.Incidents.SingleOrDefaultAsync(i => i.Id == incident && i.PersonId == person) is not { } found) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(body.Text)) return Problem("Escreva a mensagem.", "Write the message.");
            if (found.Status == IncidentStatus.Solved) return Problem("Esta ocorrência está resolvida. Comunique uma nova.", "This issue is solved. Report a new one.");
            db.Add(new IncidentNote { IncidentId = incident, Date = clock.Today, Text = body.Text.Trim() });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    private static IQueryable<Building> Buildings(AppDb db, ClaimsPrincipal user)
    {
        var person = user.PersonId();
        return db.Buildings.Where(b => db.Units.Any(u => u.BuildingId == b.Id && db.Ownerships.Any(o => o.UnitId == u.Id && o.PersonId == person && o.To == null)));
    }

    private static async Task<IResult> Report(AppDb db, LisbonClock clock, Guid building, Guid? person, IFormCollection form)
    {
        var (title, description) = (form["title"].ToString().Trim(), form["description"].ToString().Trim());
        if (title.Length == 0) return Problem("Escreva o que se passa.", "Write what the problem is.");
        var incident = new Incident { BuildingId = building, PersonId = person, Title = title, Description = description, ReportedOn = clock.Today };
        if (form.Files["file"] is { Length: > 0 } file) incident.DocumentId = (await DocumentEndpoints.Add(db, building, file, Say($"Ocorrência: {title}", $"Issue: {title}"), DocumentCategory.Other, clock.Today, false)).Id;
        db.Add(incident);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> SaveTask(AppDb db, MaintenanceTask task, TaskInput body, bool isNew)
    {
        if (string.IsNullOrWhiteSpace(body.Title)) return Problem("Escreva o que é preciso fazer.", "Write what needs to be done.");
        if (body.EveryMonths is < 1 or > 240) return Problem("Escreva de quantos em quantos meses se repete, entre 1 e 240.", "Write how many months it takes to repeat, between 1 and 240.");
        if (body.SupplierId is { } supplier && !await db.Suppliers.AnyAsync(s => s.Id == supplier)) return Problem("Escolha o fornecedor.", "Choose the supplier.");
        (task.Title, task.EveryMonths, task.NextOn, task.Stopped, task.SupplierId) = (body.Title.Trim(), body.EveryMonths, body.NextOn, body.Stopped, body.SupplierId);
        if (isNew) db.Add(task);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<object> Incidents(AppDb db, IQueryable<Incident> incidents)
    {
        var list = await (from i in incidents join b in db.Buildings on i.BuildingId equals b.Id
                          select new { i, building = b.Name, person = db.People.Where(p => p.Id == i.PersonId).Select(p => p.Name).FirstOrDefault() }).ToListAsync();
        var ids = list.Select(x => x.i.Id).ToList();
        var notes = (await db.IncidentNotes.Where(n => ids.Contains(n.IncidentId)).OrderBy(n => n.Id).ToListAsync()).ToLookup(n => n.IncidentId);
        return list.OrderBy(x => x.i.Status).ThenByDescending(x => x.i.ReportedOn).ThenByDescending(x => x.i.Id).Select(x => new
        {
            x.i.Id, x.building, x.person, x.i.Title, x.i.Description, x.i.Status, x.i.ReportedOn, x.i.SolvedOn, x.i.DocumentId,
            notes = notes[x.i.Id].Select(n => new { n.Id, n.Date, n.Text, n.FromStaff }),
        });
    }

    private static async Task<object> Announcements(AppDb db, IQueryable<Announcement> announcements) => await (from a in announcements join b in db.Buildings on a.BuildingId equals b.Id
        orderby a.PublishedOn descending, a.Id descending select new { a.Id, building = b.Name, a.Title, a.Text, a.PublishedOn, a.Until }).ToListAsync();
}
