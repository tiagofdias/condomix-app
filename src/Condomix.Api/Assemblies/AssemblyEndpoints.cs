using System.Security.Claims;
using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Api.Finance;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;

namespace Condomix.Api.Assemblies;

public static class AssemblyEndpoints
{
    public record ItemInput(string Title, Majority Majority);
    public record AssemblyInput(DateOnly Date, TimeOnly Time, string Place, SecondCall SecondCall, List<ItemInput> Items, string? OnlineLink = null);
    public record SendInput(DateOnly SentOn);
    public record EmailInput(List<Guid> People);
    public record ConfirmedInput(Guid PersonId, DateOnly On);
    public record PresenceInput(Guid UnitId, Presence Presence, string? Representative = null);
    public record AttendanceInput(bool SecondCall, List<PresenceInput> Units);
    public record VoteInput(Guid UnitId, VoteChoice Choice);
    public record ItemResultInput(string Notes, List<VoteInput> Votes);
    public record CloseInput(string Chair);
    public record InformedInput(Guid PersonId, DateOnly On);
    public record AnswerInput(Guid ItemId, Guid PersonId, VoteChoice Choice);

    public static void Map(RouteGroupBuilder building, RouteGroupBuilder staff)
    {
        building.MapGet("/assemblies", async (Guid id, AppDb db) => await db.Assemblies.Where(a => a.BuildingId == id).OrderByDescending(a => a.Date)
            .Select(a => new { a.Id, a.Date, a.Time, a.Place, a.NoticeSentOn, a.ClosedOn }).ToListAsync());
        building.MapPost("/assemblies", async (Guid id, AssemblyInput body, AppDb db) =>
        {
            var assembly = new Assembly { BuildingId = id };
            db.Add(assembly);
            Apply(assembly, body, db);
            await db.SaveChangesAsync();
            return Results.Ok(new { assembly.Id });
        });

        var one = staff.MapGroup("/assemblies/{id:guid}");
        one.AddEndpointFilter(async (context, next) =>
        {
            var id = Guid.Parse((string)context.HttpContext.GetRouteValue("id")!);
            return await context.HttpContext.RequestServices.GetRequiredService<AppDb>().Assemblies.AnyAsync(a => a.Id == id) ? await next(context) : Results.NotFound();
        });
        one.MapGet("/", async (Guid id, AppDb db, LisbonClock clock) => await View(db, await db.Assemblies.SingleAsync(a => a.Id == id), clock.Today));
        one.MapPut("/", async (Guid id, AssemblyInput body, AppDb db) =>
        {
            var assembly = await db.Assemblies.SingleAsync(a => a.Id == id);
            if (assembly.NoticeSentOn is not null) throw new DomainException("A convocatória já foi enviada. Para a mudar, anule esta assembleia e marque outra.", "The notice has already been sent. To change it, cancel this meeting and schedule another.");
            db.RemoveRange(await db.AgendaItems.Where(i => i.AssemblyId == id).ToListAsync());
            Apply(assembly, body, db);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        one.MapPost("/send", async (Guid id, SendInput body, AppDb db, LisbonClock clock) =>
        {
            var assembly = await db.Assemblies.SingleAsync(a => a.Id == id);
            if (assembly.NoticeSentOn is not null) throw new DomainException("A convocatória já foi enviada.", "The notice has already been sent.");
            if (body.SentOn > clock.Today) throw new DomainException("A data de envio não pode ser no futuro.", "The sending date cannot be in the future.");
            if (body.SentOn >= assembly.Date) throw new DomainException("A convocatória tem de ser enviada antes da assembleia.", "The notice must be sent before the meeting.");
            assembly.NoticeSentOn = body.SentOn;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        // The staff say who asked for email in an earlier meeting: only the minutes can prove it. The last choice comes ready.
        one.MapGet("/email", async (Guid id, AppDb db) =>
        {
            var building = await db.Assemblies.Where(a => a.Id == id).Select(a => a.BuildingId).SingleAsync();
            return await Owners(db, building).OrderBy(p => p.Name).Select(p => new
            {
                p.Id, p.Name, p.Email,
                before = db.NoticeDeliveries.Any(d => d.PersonId == p.Id && db.Assemblies.Any(a => a.Id == d.AssemblyId && a.BuildingId == building)),
                delivery = db.NoticeDeliveries.Where(d => d.PersonId == p.Id && d.AssemblyId == id).Select(d => new { d.SentOn, d.ConfirmedOn }).FirstOrDefault(),
            }).ToListAsync();
        });
        one.MapPost("/email", async (Guid id, EmailInput body, ClaimsPrincipal user, AppDb db, LisbonClock clock, CompanyMail mail) =>
        {
            var assembly = await Open(db, id);
            if (assembly.Date <= clock.Today) throw new DomainException("A convocatória tem de ser enviada antes da assembleia.", "The notice must be sent before the meeting.");
            var building = await db.Buildings.SingleAsync(b => b.Id == assembly.BuildingId);
            var people = await Owners(db, building.Id).Where(p => body.People.Contains(p.Id) && p.Email != null && !db.NoticeDeliveries.Any(d => d.AssemblyId == id && d.PersonId == p.Id)).ToListAsync();
            if (people.Count == 0) throw new DomainException("Escolha quem recebe a convocatória por e-mail.", "Choose who receives the notice by email.");
            var items = await db.AgendaItems.Where(i => i.AssemblyId == id).OrderBy(i => i.Position).ToListAsync();
            var company = await db.Companies.Select(c => c.Name).SingleAsync();
            var failed = await mail.Send([.. people.Select(p => new Recipient(p.Email!, p.Name))], $"Convocatória: assembleia de {assembly.Date:dd/MM/yyyy}, {building.Name}", NoticeText(assembly, building, items, company, mail.Link("/assembleias")), user.UserId());
            var sent = people.Where(p => !failed.Contains(new Recipient(p.Email!, p.Name))).ToList();
            if (sent.Count == 0) throw new DomainException("Não foi possível enviar os e-mails. Tente novamente mais tarde.", "Could not send the emails. Try again later.");
            db.AddRange(sent.Select(p => new NoticeDelivery { AssemblyId = id, PersonId = p.Id, SentOn = clock.Today }));
            assembly.NoticeSentOn ??= clock.Today;
            await db.SaveChangesAsync();
            return Results.Ok(new { failed = failed.Select(p => p.Name) });
        });
        one.MapPost("/confirmed", async (Guid id, ConfirmedInput body, AppDb db, LisbonClock clock) =>
        {
            if (await db.NoticeDeliveries.SingleOrDefaultAsync(d => d.AssemblyId == id && d.PersonId == body.PersonId) is not { } delivery) return Results.NotFound();
            if (body.On > clock.Today || body.On < delivery.SentOn) throw new DomainException("A data tem de ser entre o dia do envio e hoje.", "The date must be between the day it was sent and today.");
            delivery.ConfirmedOn = body.On;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        // Before the minutes are closed, a meeting can still be called off.
        one.MapPost("/remove", async (Guid id, AppDb db) =>
        {
            var assembly = await Open(db, id);
            var items = await db.AgendaItems.Where(i => i.AssemblyId == id).ToListAsync();
            var ids = items.Select(i => i.Id).ToList();
            db.RemoveRange(await db.Votes.Where(v => ids.Contains(v.AgendaItemId)).ToListAsync());
            db.RemoveRange(await db.Attendances.Where(a => a.AssemblyId == id).ToListAsync());
            db.RemoveRange(await db.NoticeDeliveries.Where(d => d.AssemblyId == id).ToListAsync());
            db.RemoveRange(items);
            db.Remove(assembly);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        one.MapPut("/attendance", async (Guid id, AttendanceInput body, AppDb db, LisbonClock clock) =>
        {
            var assembly = await Open(db, id);
            if (assembly.NoticeSentOn is null) throw new DomainException("Registe primeiro o envio da convocatória.", "First record that the notice was sent.");
            assembly.HeldOnSecondCall = body.SecondCall;
            if (assembly.HeldOn > clock.Today) throw new DomainException("A assembleia ainda não aconteceu.", "The meeting has not taken place yet.");
            var units = await db.Units.Where(u => u.BuildingId == assembly.BuildingId).ToListAsync();
            if (units.Sum(u => u.Permilage) != 1000) throw new DomainException("As permilagens das frações têm de somar 1000.", "The shares of the units must add up to 1000.");
            var ids = units.Select(u => u.Id).ToList();
            var owners = await db.Ownerships.Where(o => ids.Contains(o.UnitId) && o.From <= assembly.HeldOn && (o.To == null || o.To > assembly.HeldOn)).ToDictionaryAsync(o => o.UnitId, o => o.PersonId);
            var old = await db.Attendances.Where(a => a.AssemblyId == id).ToListAsync();
            db.RemoveRange(old.Where(a => !owners.ContainsKey(a.UnitId)));
            var given = body.Units.GroupBy(u => u.UnitId).ToDictionary(g => g.Key, g => g.Last());
            foreach (var unit in units.Where(u => owners.ContainsKey(u.Id)))
            {
                var row = old.SingleOrDefault(a => a.UnitId == unit.Id);
                if (row is null) db.Add(row = new Attendance { AssemblyId = id, UnitId = unit.Id });
                var input = given.GetValueOrDefault(unit.Id);
                (row.PersonId, row.Permilage, row.Presence) = (owners[unit.Id], unit.Permilage, input?.Presence ?? Presence.Absent);
                row.Representative = row.Presence == Presence.Represented ? input?.Representative?.Trim() : null;
                if (row.Presence == Presence.Represented && string.IsNullOrEmpty(row.Representative)) throw new DomainException($"Escreva quem representa a fração {unit.Label}.", $"Write who represents unit {unit.Label}.");
            }
            var here = given.Values.Where(u => u.Presence != Presence.Absent && owners.ContainsKey(u.UnitId)).Select(u => u.UnitId).ToList();
            if (here.Count == 0) throw new DomainException("Indique quem esteve presente.", "Choose who was present.");
            db.RemoveRange(await db.Votes.Where(v => db.AgendaItems.Any(i => i.Id == v.AgendaItemId && i.AssemblyId == id) && !here.Contains(v.UnitId)).ToListAsync());
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        one.MapPut("/items/{itemId:guid}", async (Guid id, Guid itemId, ItemResultInput body, AppDb db) =>
        {
            await Open(db, id);
            if (await db.AgendaItems.SingleOrDefaultAsync(i => i.Id == itemId && i.AssemblyId == id) is not { } item) return Results.NotFound();
            var here = await db.Attendances.Where(a => a.AssemblyId == id && a.Presence != Presence.Absent).Select(a => a.UnitId).ToListAsync();
            if (here.Count == 0) throw new DomainException("Registe primeiro as presenças.", "Record the attendance first.");
            if (body.Votes.Any(v => !here.Contains(v.UnitId)) || body.Votes.DistinctBy(v => v.UnitId).Count() != body.Votes.Count) throw new DomainException("Só votam as frações presentes ou representadas, uma vez cada.", "Only units that are present or represented can vote, once each.");
            if (item.Majority != Majority.None && body.Votes.Count != here.Count) throw new DomainException("Falta o voto de uma ou mais frações.", "One or more units have not voted.");
            item.Notes = body.Notes.Trim();
            var old = await db.Votes.Where(v => v.AgendaItemId == itemId).ToListAsync();
            foreach (var vote in item.Majority == Majority.None ? [] : body.Votes)
                if (old.SingleOrDefault(v => v.UnitId == vote.UnitId) is { } row) row.Choice = vote.Choice;
                else db.Add(new Vote { AgendaItemId = itemId, UnitId = vote.UnitId, Choice = vote.Choice });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        one.MapPost("/close", async (Guid id, CloseInput body, AppDb db, LisbonClock clock) =>
        {
            var assembly = await Open(db, id);
            if (string.IsNullOrWhiteSpace(body.Chair)) throw new DomainException("Escreva quem presidiu à assembleia.", "Write who chaired the meeting.");
            var here = await db.Attendances.CountAsync(a => a.AssemblyId == id && a.Presence != Presence.Absent);
            if (here == 0) throw new DomainException("Registe primeiro as presenças.", "Record the attendance first.");
            var unvoted = await db.AgendaItems.Where(i => i.AssemblyId == id && i.Majority != Majority.None && db.Votes.Count(v => v.AgendaItemId == i.Id) != here).OrderBy(i => i.Position).FirstOrDefaultAsync();
            if (unvoted is not null) throw new DomainException($"Falta registar a votação do ponto {unvoted.Position}.", $"The vote on item {unvoted.Position} is missing.");
            (assembly.Chair, assembly.ClosedOn) = (body.Chair.Trim(), clock.Today);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        one.MapPost("/informed", async (Guid id, InformedInput body, AppDb db, LisbonClock clock) =>
        {
            var assembly = await Closed(db, id);
            if (body.On > clock.Today || body.On < assembly.HeldOn) throw new DomainException("A data tem de ser entre o dia da assembleia e hoje.", "The date must be between the day of the meeting and today.");
            var rows = await db.Attendances.Where(a => a.AssemblyId == id && a.PersonId == body.PersonId && a.Presence == Presence.Absent).ToListAsync();
            if (rows.Count == 0) return Results.NotFound();
            foreach (var row in rows) row.InformedOn = body.On;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        one.MapPost("/answers", async (Guid id, AnswerInput body, AppDb db, LisbonClock clock) =>
        {
            await Closed(db, id);
            if (!await db.AgendaItems.AnyAsync(i => i.Id == body.ItemId && i.AssemblyId == id && i.Majority == Majority.Unanimous)) return Results.NotFound();
            if (body.Choice == VoteChoice.Abstain) throw new DomainException("A resposta é a favor ou contra.", "The answer is for or against.");
            var rows = await db.Attendances.Where(a => a.AssemblyId == id && a.PersonId == body.PersonId && a.Presence == Presence.Absent).ToListAsync();
            if (rows.Count == 0) return Results.NotFound();
            if (rows.Any(r => r.InformedOn is null)) throw new DomainException("Registe primeiro quando esta pessoa recebeu a ata.", "First record when this person received the minutes.");
            if (rows.Any(r => r.InformedOn!.Value.AddDays(Meetings.AbsentAnswerDays) < clock.Today)) throw new DomainException("O prazo de 90 dias para responder já terminou.", "The 90 days to answer are over.");
            var units = rows.Select(r => r.UnitId).ToList();
            if (await db.Votes.AnyAsync(v => v.AgendaItemId == body.ItemId && units.Contains(v.UnitId))) throw new DomainException("Esta resposta já foi registada.", "This answer has already been recorded.");
            db.AddRange(units.Select(u => new Vote { AgendaItemId = body.ItemId, UnitId = u, Choice = body.Choice }));
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    /// <summary>Owners see the meetings of buildings where they own a unit now, once the notice was sent.</summary>
    public static void MapOwner(RouteGroupBuilder mine)
    {
        mine.MapGet("/assemblies", async (ClaimsPrincipal user, AppDb db) => await Mine(db, user.PersonId()).OrderByDescending(a => a.Date)
            .Select(a => new { a.Id, a.Date, a.Time, a.Place, a.NoticeSentOn, a.ClosedOn, building = db.Buildings.Where(b => b.Id == a.BuildingId).Select(b => b.Name).First() }).ToListAsync());
        mine.MapGet("/assemblies/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDb db, LisbonClock clock) =>
            await Mine(db, user.PersonId()).SingleOrDefaultAsync(a => a.Id == id) is { } assembly ? Results.Ok(await View(db, assembly, clock.Today, forOwner: true)) : Results.NotFound());
    }

    private static IQueryable<Person> Owners(AppDb db, Guid building) => db.People.Where(p => db.Ownerships.Any(o => o.PersonId == p.Id && o.To == null && db.Units.Any(u => u.Id == o.UnitId && u.BuildingId == building)));

    /// <summary>The same notice that the staff print, in plain text.</summary>
    private static string NoticeText(Assembly a, Building b, List<AgendaItem> items, string company, string link)
    {
        var portuguese = System.Globalization.CultureInfo.GetCultureInfo("pt-PT");
        string Long(DateOnly date) => date.ToString("d 'de' MMMM 'de' yyyy", portuguese);
        var second = a.SecondCall == SecondCall.WeekLater ? $"no dia {Long(a.Date.AddDays(7))}, à mesma hora e no mesmo local" : "30 minutos depois, no mesmo local";
        return $"Convocatória\n{b.Name}, {b.Address}, {b.PostalCode} {b.City}, NIF {b.Nif}\n\n"
            + $"Nos termos do artigo 1432.º do Código Civil, convocam-se os condóminos para a assembleia que se realiza no dia {Long(a.Date)}, às {a.Time:HH\\:mm}, no seguinte local: {a.Place}.\n\nOrdem de trabalhos:\n"
            + string.Concat(items.Select(i => $"{i.Position}. {i.Title}{(i.Majority == Majority.Unanimous ? " (exige a aprovação por unanimidade)" : "")}\n"))
            + (a.OnlineLink is null ? "" : $"\nTambém pode participar por videochamada: {a.OnlineLink}\n")
            + $"\nSe não comparecerem condóminos suficientes, a assembleia realiza-se em segunda convocatória {second}. Nesse caso decide por maioria dos votos dos presentes, desde que representem pelo menos um quarto do valor total do prédio.\n\n"
            + $"Responda a este e-mail a dizer que recebeu a convocatória. A lei pede essa confirmação.\n\nSe tem conta no Condomix, encontra em {link} a convocatória e uma procuração para quem o representar.\n\nPela administração, {company}";
    }

    private static IQueryable<Assembly> Mine(AppDb db, Guid person) => db.Assemblies.Where(a => a.NoticeSentOn != null
        && db.Units.Any(u => u.BuildingId == a.BuildingId && db.Ownerships.Any(o => o.UnitId == u.Id && o.PersonId == person && o.To == null)));

    private static void Apply(Assembly assembly, AssemblyInput body, AppDb db)
    {
        if (string.IsNullOrWhiteSpace(body.Place)) throw new DomainException("Escreva o local da assembleia.", "Write the place of the meeting.");
        if (body.Items.Count == 0 || body.Items.Any(i => string.IsNullOrWhiteSpace(i.Title))) throw new DomainException("Escreva todos os pontos da ordem de trabalhos.", "Write every item on the agenda.");
        if (!string.IsNullOrWhiteSpace(body.OnlineLink) && !(Uri.TryCreate(body.OnlineLink.Trim(), UriKind.Absolute, out var link) && link.Scheme == "https")) throw new DomainException("O link da videochamada tem de começar por https://.", "The video call link must start with https://.");
        (assembly.Date, assembly.Time, assembly.Place, assembly.SecondCall) = (body.Date, body.Time, body.Place.Trim(), body.SecondCall);
        assembly.OnlineLink = string.IsNullOrWhiteSpace(body.OnlineLink) ? null : body.OnlineLink.Trim();
        db.AddRange(body.Items.Select((item, i) => new AgendaItem { AssemblyId = assembly.Id, Position = i + 1, Title = item.Title.Trim(), Majority = item.Majority }));
    }

    private static async Task<Assembly> Open(AppDb db, Guid id)
    {
        var assembly = await db.Assemblies.SingleAsync(a => a.Id == id);
        return assembly.ClosedOn is null ? assembly : throw new DomainException("A ata já está fechada.", "The minutes are already closed.");
    }

    private static async Task<Assembly> Closed(AppDb db, Guid id)
    {
        var assembly = await db.Assemblies.SingleAsync(a => a.Id == id);
        return assembly.ClosedOn is not null ? assembly : throw new DomainException("Feche primeiro a ata.", "Close the minutes first.");
    }

    private static async Task<object> View(AppDb db, Assembly a, DateOnly today, bool forOwner = false)
    {
        // Owners only get the names and votes once they are part of the minutes.
        var show = !forOwner || a.ClosedOn is not null;
        var building = await db.Buildings.SingleAsync(b => b.Id == a.BuildingId);
        var items = await db.AgendaItems.Where(i => i.AssemblyId == a.Id).OrderBy(i => i.Position).ToListAsync();
        var ids = items.Select(i => i.Id).ToList();
        var votes = show ? await db.Votes.Where(v => ids.Contains(v.AgendaItemId)).ToListAsync() : [];
        var units = await (from x in db.Attendances join u in db.Units on x.UnitId equals u.Id join p in db.People on x.PersonId equals p.Id
                           where x.AssemblyId == a.Id && show orderby u.Label select new { x, u.Label, p.Name }).ToListAsync();
        return new
        {
            a.Id, a.BuildingId, a.Date, a.Time, a.Place, a.OnlineLink, a.SecondCall, a.NoticeSentOn, a.HeldOnSecondCall, a.HeldOn, a.Chair, a.ClosedOn,
            building = new { building.Name, building.Address, building.PostalCode, building.City, building.Nif },
            company = await db.Companies.Select(c => c.Name).SingleAsync(),
            lastDayToSend = Meetings.LastDayToSend(a.Date),
            lateNotice = a.NoticeSentOn > Meetings.LastDayToSend(a.Date),
            lastDayToInform = a.HeldOn.AddDays(Meetings.InformAbsentDays),
            attendance = units.Select(u => new
            {
                u.x.UnitId, unit = u.Label, u.x.PersonId, person = u.Name, u.x.Permilage, votes = new Ballot(u.x.PersonId, u.x.Permilage, true, null).Votes, u.x.Presence, u.x.Representative, u.x.InformedOn,
                answerUntil = u.x.InformedOn?.AddDays(Meetings.AbsentAnswerDays),
            }),
            items = items.Select(i =>
            {
                var cast = votes.Where(v => v.AgendaItemId == i.Id).ToDictionary(v => v.UnitId, v => v.Choice);
                var ballots = units.Select(u => new Ballot(u.x.PersonId, u.x.Permilage, u.x.Presence != Presence.Absent, cast.TryGetValue(u.x.UnitId, out var choice) ? choice : null, u.x.InformedOn)).ToList();
                var done = i.Majority == Majority.None ? ballots.Count > 0 : cast.Count > 0;
                return new
                {
                    i.Id, i.Position, i.Title, i.Majority, notes = show ? i.Notes : "",
                    outcome = done ? Meetings.Decide(i.Majority, a.HeldOnSecondCall, ballots, today) : (Outcome?)null,
                    inFavour = Total(VoteChoice.For), against = Total(VoteChoice.Against), abstained = Total(VoteChoice.Abstain),
                    votes = cast.Select(v => new { unitId = v.Key, choice = v.Value }),
                };
                int Total(VoteChoice choice) => ballots.Where(b => b.Present && b.Choice == choice).Sum(b => b.Votes);
            }),
        };
    }
}
