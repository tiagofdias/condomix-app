using System.Security.Claims;
using Condomix.Api.Auth;
using Condomix.Api.Data;
using Condomix.Domain;
using Microsoft.EntityFrameworkCore;
using static Condomix.Api.Auth.AuthEndpoints;

namespace Condomix.Api.Documents;

public static class DocumentEndpoints
{
    // The free database holds 500 MB, so one file cannot take a large part of it.
    private const int MaxSize = 10 * 1024 * 1024;
    private static readonly HashSet<string> Extensions = [".pdf", ".jpg", ".jpeg", ".png", ".doc", ".docx", ".xls", ".xlsx", ".odt", ".ods", ".txt", ".csv"];

    public record DocumentInput(string Title, DocumentCategory Category, DateOnly Date, bool SharedWithOwners);

    public static void Map(RouteGroupBuilder building)
    {
        building.MapGet("/documents", (Guid id, AppDb db) => List(db, db.Documents.Where(d => d.BuildingId == id)));
        building.MapPost("/documents", async (Guid id, HttpRequest request, AppDb db) =>
        {
            var form = await ReadForm(request);
            if (form.Files["file"] is not { } file) return Problem("Escolha um ficheiro.", "Choose a file.");
            if (!Enum.TryParse<DocumentCategory>(form["category"], out var category) || !Enum.IsDefined(category)) return Problem("Escolha o tipo de documento.", "Choose the type of document.");
            var document = await Add(db, id, file, form["title"].ToString(), category, ReadDate(form), form["shared"].Count > 0);
            await db.SaveChangesAsync();
            return Results.Ok(new { document.Id });
        });
        building.MapPut("/documents/{document:guid}", async (Guid id, Guid document, DocumentInput body, AppDb db) =>
        {
            if (await db.Documents.SingleOrDefaultAsync(d => d.Id == document && d.BuildingId == id) is not { } found) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(body.Title)) return Problem("Escreva o título do documento.", "Write the title of the document.");
            (found.Title, found.Category, found.Date, found.SharedWithOwners) = (body.Title.Trim(), body.Category, body.Date, body.SharedWithOwners);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        building.MapPost("/documents/{document:guid}/remove", async (Guid id, Guid document, AppDb db) =>
        {
            if (await db.Documents.SingleOrDefaultAsync(d => d.Id == document && d.BuildingId == id) is not { } found) return Results.NotFound();
            if (await db.Quotes.AnyAsync(q => q.DocumentId == document)) return Problem("Este documento pertence a um orçamento. Apague primeiro o orçamento.", "This document belongs to a quote. Delete the quote first.");
            if (await db.Incidents.AnyAsync(i => i.DocumentId == document) || await db.MaintenanceRecords.AnyAsync(x => x.DocumentId == document)) return Problem("Este documento pertence a uma ocorrência ou a uma manutenção e não pode ser apagado.", "This document belongs to an issue or to maintenance and cannot be deleted.");
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.DocumentFiles.Where(f => f.DocumentId == document).ExecuteDeleteAsync();
            db.Remove(found);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Results.NoContent();
        });
        building.MapGet("/documents/{document:guid}/file", (Guid id, Guid document, AppDb db) => Download(db, db.Documents.Where(d => d.Id == document && d.BuildingId == id)));
    }

    public static void MapOwner(RouteGroupBuilder mine)
    {
        mine.MapGet("/documents", (ClaimsPrincipal user, AppDb db) => List(db, Shared(db, user)));
        mine.MapGet("/documents/{document:guid}/file", (Guid document, ClaimsPrincipal user, AppDb db) => Download(db, Shared(db, user).Where(d => d.Id == document)));
    }

    /// <summary>What the staff chose to share, in the buildings where the person owns a unit today.</summary>
    private static IQueryable<Document> Shared(AppDb db, ClaimsPrincipal user)
    {
        var person = user.PersonId();
        return db.Documents.Where(d => d.SharedWithOwners && db.Units.Any(u => u.BuildingId == d.BuildingId && db.Ownerships.Any(o => o.UnitId == u.Id && o.PersonId == person && o.To == null)));
    }

    private static async Task<object> List(AppDb db, IQueryable<Document> documents) => await (from d in documents join b in db.Buildings on d.BuildingId equals b.Id
        orderby d.Date descending, d.Title select new { d.Id, building = b.Name, d.Title, d.Category, d.Date, d.SharedWithOwners, d.FileName, d.Size }).ToListAsync();

    private static async Task<IResult> Download(AppDb db, IQueryable<Document> documents) =>
        await (from d in documents join f in db.DocumentFiles on d.Id equals f.DocumentId select new { d.FileName, f.Content }).SingleOrDefaultAsync() is { } file
            // Always a download with a neutral type: a file from outside never opens as a page of this site.
            ? Results.File(file.Content, "application/octet-stream", file.FileName) : Results.NotFound();

    public static async Task<IFormCollection> ReadForm(HttpRequest request) =>
        request.HasFormContentType ? await request.ReadFormAsync() : throw new DomainException("Verifique os dados do formulário.", "Check the details in the form.");

    public static DateOnly ReadDate(IFormCollection form) =>
        DateOnly.TryParseExact(form["date"], "yyyy-MM-dd", out var date) ? date : throw new DomainException("Escreva a data.", "Write the date.");

    /// <summary>Prepares the document and its file. The caller saves, so both are kept or none is.</summary>
    public static async Task<Document> Add(AppDb db, Guid buildingId, IFormFile file, string title, DocumentCategory category, DateOnly date, bool shared)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new DomainException("Escreva o título do documento.", "Write the title of the document.");
        if (file.Length == 0) throw new DomainException("O ficheiro está vazio.", "The file is empty.");
        if (file.Length > MaxSize) throw new DomainException("O ficheiro é demasiado grande. O máximo é 10 MB.", "The file is too large. The limit is 10 MB.");
        var name = Path.GetFileName(file.FileName.Replace('\\', '/'));
        if (!Extensions.Contains(Path.GetExtension(name).ToLowerInvariant())) throw new DomainException("Este tipo de ficheiro não é aceite. Use PDF, imagem, Word, Excel ou texto.", "This type of file is not accepted. Use PDF, image, Word, Excel or text.");
        using var content = new MemoryStream();
        await file.CopyToAsync(content);
        var document = new Document { BuildingId = buildingId, Title = title.Trim(), Category = category, Date = date, SharedWithOwners = shared, FileName = name, Size = (int)file.Length };
        db.Add(document);
        db.Add(new DocumentFile { DocumentId = document.Id, Content = content.ToArray() });
        return document;
    }
}
