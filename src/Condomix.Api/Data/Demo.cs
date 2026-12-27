using System.Security.Claims;
using Condomix.Api.Auth;
using Condomix.Api.Finance;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Condomix.Domain.Language;

namespace Condomix.Api.Data;

/// <summary>A public demo: each visitor gets a company of their own with invented data, and everything is erased each night.</summary>
public class Demo(IConfiguration config, LisbonClock clock)
{
    private const string Mark = "condomix demo ";
    private const int CompaniesPerDay = 500, MaxUpload = 1024 * 1024;
    private readonly SemaphoreSlim one = new(1);
    private DateOnly ready;

    public bool Enabled { get; } = config.GetValue<bool>("Demo");

    public record Start(string Key, bool AsOwner);

    /// <summary>The other account of the same visitor: the management for the owner, and the owner for the management.</summary>
    public string? OtherAccount(string email) => !Enabled ? null
        : email.StartsWith(SampleData.Admin + ".") ? SampleData.Owner + email[SampleData.Admin.Length..]
        : email.StartsWith(SampleData.Owner + ".") ? SampleData.Admin + email[SampleData.Owner.Length..] : null;

    /// <summary>The host has no timer, so the first visit of the day erases the day before.</summary>
    public async Task EraseYesterday()
    {
        if (ready == clock.Today) return;
        await one.WaitAsync();
        try
        {
            var today = clock.Today;
            if (ready == today) return;
            // As the owner of the tables: the app's own role cannot erase records.
            await using var connection = new NpgsqlConnection(config.GetConnectionString("Database"));
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            // Another copy of the app may be doing the same.
            await Run("SELECT pg_advisory_xact_lock(20261227)");
            var mark = await Run("SELECT obj_description('public'::regnamespace, 'pg_namespace')") as string;
            if (mark?.StartsWith(Mark) != true && await Run("""SELECT 1 FROM "AspNetUsers" LIMIT 1""") is not null)
                throw new InvalidOperationException("This database already has accounts and is not a demo. Turning the demo on would erase them.");
            if (mark != $"{Mark}{today:yyyy-MM-dd}")
            {
                await Run("""
                    DO $$ BEGIN
                        EXECUTE (SELECT 'TRUNCATE ' || string_agg(format('%I.%I', schemaname, tablename), ', ') FROM pg_tables
                                 WHERE schemaname = 'public' AND tablename NOT IN ('DataProtectionKeys', '__EFMigrationsHistory'));
                    END $$
                    """);
                await Run($"COMMENT ON SCHEMA public IS '{Mark}{today:yyyy-MM-dd}'");
            }
            await transaction.CommitAsync();
            ready = today;

            async Task<object?> Run(string sql)
            {
                await using var command = new NpgsqlCommand(sql, connection, transaction);
                return await command.ExecuteScalarAsync() is var value and not DBNull ? value : null;
            }
        }
        finally { one.Release(); }
    }

    public async Task Guard(HttpContext context, RequestDelegate next)
    {
        // Search engines should not send people to a demo by accident.
        context.Response.Headers["X-Robots-Tag"] = "noindex";
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            await EraseYesterday();
            if (context.Request.ContentLength > MaxUpload)
            {
                await AuthEndpoints.Problem("Na demonstração, os ficheiros só podem ter até 1 MB.", "In the demo, files can only have up to 1 MB.", 413).ExecuteAsync(context);
                return;
            }
        }
        await next(context);
    }

    public void Map(RouteGroupBuilder api)
    {
        api.MapGet("/demo", () => Enabled).AllowAnonymous();
        if (!Enabled) return;
        // Takes seconds, so the page asks for it while the visitor is still reading.
        api.MapPost("/demo/prepare", async (AppDb db, SampleData sample) =>
        {
            if (await db.Users.Select(u => u.CompanyId).Distinct().CountAsync() >= CompaniesPerDay)
                return AuthEndpoints.Problem("A demonstração já recebeu demasiadas visitas hoje. Volte amanhã.", "The demo has had too many visits today. Come back tomorrow.", 503);
            var key = Guid.NewGuid().ToString("N")[..12];
            await sample.Create(key);
            return Results.Ok(new { key });
        }).AllowAnonymous().RequireRateLimiting("auth");
        api.MapPost("/demo", async (Start body, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            // The key opens only the invented accounts of one copy. A copy from another day is gone.
            if (await users.FindByEmailAsync(SampleData.Email(body.AsOwner ? SampleData.Owner : SampleData.Admin, body.Key)) is not { } user) return Results.NotFound();
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.NoContent();
        }).AllowAnonymous().RequireRateLimiting("auth");
        api.MapPost("/demo/switch", async (ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var me = await users.GetUserAsync(principal);
            if (me is null || OtherAccount(me.Email!) is not { } email || await users.FindByEmailAsync(email) is not { } other || other.CompanyId != me.CompanyId) return Results.NotFound();
            await signIn.SignInAsync(other, isPersistent: true);
            return Results.NoContent();
        });
    }
}
