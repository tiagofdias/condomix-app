using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Api.Finance;
using Condomix.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;
using static Condomix.Domain.Language;

namespace Condomix.Api.Buildings;

/// <summary>A person's rights over their data: a copy of it, and erasing what the building does not have to keep.</summary>
public static class PrivacyEndpoints
{
    // People read this file, so accents stay as they are. It is only ever downloaded, never shown in a page.
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static void Map(IEndpointRouteBuilder staff)
    {
        staff.MapGet("/people/{id:guid}/data", (Guid id, AppDb db) => Export(id, db));
        staff.MapPost("/people/{id:guid}/erase", async (Guid id, AppDb db, Ledger ledger, UserManager<AppUser> users) =>
        {
            if (await db.People.SingleOrDefaultAsync(p => p.Id == id) is not { } person) return Results.NotFound();
            if (await db.Ownerships.AnyAsync(o => o.PersonId == id && o.To == null)) return Problem("Esta pessoa ainda é proprietária de uma fração.", "This person still owns a unit.");
            if ((await ledger.Charges(db.Charges.Where(c => c.PersonId == id)).ToListAsync()).Any(c => c.Outstanding > 0)) return Problem("Esta pessoa ainda tem valores por pagar.", "This person still has amounts to pay.");
            if (await db.LegalCases.AnyAsync(c => c.PersonId == id && c.ClosedOn == null)) return Problem("Esta pessoa tem um processo em curso.", "This person has an open legal case.");
            if (await db.DebtStatements.AnyAsync(s => s.PersonId == id && s.IssuedOn == null)) return Problem("Esta pessoa tem um pedido de declaração por responder.", "This person has a statement request waiting for an answer.");

            // The administrator has to keep the building's records (Civil Code, art. 1436), and they need the name and tax number.
            var kept = await db.Ownerships.AnyAsync(x => x.PersonId == id) || await db.Charges.AnyAsync(x => x.PersonId == id) || await db.Payments.AnyAsync(x => x.PersonId == id)
                || await db.Attendances.AnyAsync(x => x.PersonId == id) || await db.NoticeDeliveries.AnyAsync(x => x.PersonId == id) || await db.DebtStatements.AnyAsync(x => x.PersonId == id) || await db.LegalCases.AnyAsync(x => x.PersonId == id) || await db.Incidents.AnyAsync(x => x.PersonId == id);
            await using var transaction = await db.Database.BeginTransactionAsync();
            if (await db.Users.SingleOrDefaultAsync(u => u.PersonId == id) is { } account && await users.DeleteAsync(account) is { Succeeded: false }) return Problem("Não foi possível apagar a conta desta pessoa.", "Could not delete this person's account.");
            if (kept) person.Email = person.Phone = null;
            else db.Remove(person);
            await db.SaveChangesAsync();
            // The change log has the old values too, including the ones this change has just written.
            await db.Database.ExecuteSqlAsync($"SELECT erase_person_log({id})");
            await transaction.CommitAsync();
            return Results.Ok(new { kept });
        });
    }

    public static void MapOwner(IEndpointRouteBuilder mine) => mine.MapGet("/data", (ClaimsPrincipal user, AppDb db) => Export(user.PersonId(), db));

    /// <summary>The same file for the owner and for the staff, so the staff can hand it over as it is.</summary>
    private static async Task<IResult> Export(Guid id, AppDb db)
    {
        if (await db.People.SingleOrDefaultAsync(p => p.Id == id) is not { } person) return Results.NotFound();
        var units = await (from u in db.Units join b in db.Buildings on u.BuildingId equals b.Id select new { u.Id, Name = b.Name + ", " + u.Label }).ToDictionaryAsync(u => u.Id, u => u.Name);
        var buildings = await db.Buildings.ToDictionaryAsync(b => b.Id, b => b.Name);
        var ownerships = await db.Ownerships.Where(o => o.PersonId == id).OrderBy(o => o.From).ToListAsync();
        var charges = await db.Charges.Where(c => c.PersonId == id).OrderBy(c => c.DueDate).ToListAsync();
        var payments = await db.Payments.Where(p => p.PersonId == id).OrderBy(p => p.ReceiptNumber).ToListAsync();
        var meetings = await (from a in db.Attendances where a.PersonId == id join m in db.Assemblies on a.AssemblyId equals m.Id orderby m.Date select new { Attendance = a, Meeting = m }).ToListAsync();
        var votes = await (from a in db.Attendances where a.PersonId == id join i in db.AgendaItems on a.AssemblyId equals i.AssemblyId
                           join v in db.Votes on new { Item = i.Id, a.UnitId } equals new { Item = v.AgendaItemId, v.UnitId } orderby i.Position select new { a.Id, i.Title, v.Choice }).ToListAsync();
        var notices = await (from d in db.NoticeDeliveries where d.PersonId == id join m in db.Assemblies on d.AssemblyId equals m.Id orderby m.Date select new { d.SentOn, d.ConfirmedOn, m.BuildingId, m.Date }).ToListAsync();
        var statements = await db.DebtStatements.Where(s => s.PersonId == id).OrderBy(s => s.RequestedOn).ToListAsync();
        var cases = await db.LegalCases.Where(c => c.PersonId == id && !c.Confidential).OrderBy(c => c.StartedOn).ToListAsync();
        var incidents = await db.Incidents.Where(i => i.PersonId == id).OrderBy(i => i.ReportedOn).ToListAsync();
        var reported = incidents.Select(i => i.Id).ToList();
        var notes = await db.IncidentNotes.Where(n => reported.Contains(n.IncidentId)).OrderBy(n => n.Date).ThenBy(n => n.Id).ToListAsync();

        var data = new
        {
            nome = person.Name, nif = person.Nif, email = person.Email, telefone = person.Phone,
            conta = await db.Users.Where(u => u.PersonId == id).Select(u => u.Email).SingleOrDefaultAsync(),
            frações = ownerships.Select(o => new { fração = units[o.UnitId], desde = o.From, até = o.To }),
            valoresCobrados = charges.Select(c => new { fração = units[c.UnitId], descrição = c.Description, vencimento = c.DueDate, valor = c.Amount }),
            pagamentos = payments.Select(p => new { fração = units[p.UnitId], recibo = p.ReceiptNumber, data = p.Date, valor = p.Amount, nota = p.Note }),
            assembleias = meetings.Select(m => new
            {
                condomínio = buildings[m.Meeting.BuildingId], data = m.Meeting.HeldOn, fração = units[m.Attendance.UnitId],
                presença = m.Attendance.Presence switch { Presence.Present => Say("Presente", "Present"), Presence.Represented => Say("Representado", "Represented"), _ => Say("Ausente", "Absent") },
                representante = m.Attendance.Representative,
                votos = votes.Where(v => v.Id == m.Attendance.Id).Select(v => new { ponto = v.Title, voto = v.Choice switch { VoteChoice.For => Say("A favor", "For"), VoteChoice.Against => Say("Contra", "Against"), _ => Say("Abstenção", "Abstained") } }),
            }),
            convocatóriasPorEmail = notices.Select(n => new { condomínio = buildings[n.BuildingId], assembleia = n.Date, enviadaEm = n.SentOn, confirmadaEm = n.ConfirmedOn }),
            declaraçõesDeDívidas = statements.Select(s => new { fração = units[s.UnitId], pedidaEm = s.RequestedOn, emitidaEm = s.IssuedOn }),
            processos = cases.Select(c => new { condomínio = buildings[c.BuildingId], assunto = c.Title, número = c.Number, início = c.StartedOn, fim = c.ClosedOn }),
            ocorrências = incidents.Select(i => new
            {
                condomínio = buildings[i.BuildingId], data = i.ReportedOn, assunto = i.Title, descrição = i.Description,
                mensagens = notes.Where(n => n.IncidentId == i.Id).Select(n => new { data = n.Date, de = n.FromStaff ? Say("Administração", "Management") : person.Name, texto = n.Text }),
            }),
        };
        var file = JsonSerializer.SerializeToNode(data, Readable)!;
        return Results.File(JsonSerializer.SerializeToUtf8Bytes(English ? Translate(file) : file, Readable), "application/json", Say("dados-pessoais.json", "personal-data.json"));
    }

    private static readonly Dictionary<string, string> EnglishNames = new()
    {
        ["nome"] = "name", ["telefone"] = "phone", ["conta"] = "account", ["frações"] = "units", ["fração"] = "unit",
        ["desde"] = "from", ["até"] = "until", ["valoresCobrados"] = "charges", ["descrição"] = "description", ["vencimento"] = "dueDate",
        ["valor"] = "amount", ["pagamentos"] = "payments", ["recibo"] = "receipt", ["data"] = "date", ["nota"] = "note",
        ["assembleias"] = "meetings", ["condomínio"] = "building", ["presença"] = "attendance", ["representante"] = "representative", ["votos"] = "votes",
        ["ponto"] = "item", ["voto"] = "vote", ["convocatóriasPorEmail"] = "noticesByEmail", ["assembleia"] = "meeting", ["enviadaEm"] = "sentOn",
        ["confirmadaEm"] = "confirmedOn", ["declaraçõesDeDívidas"] = "debtStatements", ["pedidaEm"] = "requestedOn", ["emitidaEm"] = "issuedOn", ["processos"] = "legalCases",
        ["assunto"] = "subject", ["número"] = "number", ["início"] = "start", ["fim"] = "end", ["ocorrências"] = "issues",
        ["mensagens"] = "messages", ["de"] = "from", ["texto"] = "text",
    };

    private static JsonNode? Translate(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(EnglishNames.GetValueOrDefault(p.Key, p.Key), Translate(p.Value)))),
        JsonArray list => new JsonArray([.. list.Select(Translate)]),
        _ => node?.DeepClone(),
    };
}
