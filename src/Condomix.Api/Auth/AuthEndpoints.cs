using System.Security.Claims;
using Condomix.Api.Data;
using Condomix.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using static Condomix.Domain.Language;

namespace Condomix.Api.Auth;

public static class AuthEndpoints
{
    public record RegisterCompany(string CompanyName, string Nif, string FullName, string Email, string Password);
    public record Login(string Email, string Password);
    public record AcceptInvite(Guid UserId, string Token, string Password);
    public record Forgot(string Email);
    public record PasskeyCredential(string Credential, string? Name = null);
    public record InviteStaff(string FullName, string Email, UserRole Role);
    public record Me(Guid Id, string FullName, string Email, UserRole Role, string CompanyName, bool EmailEnabled, bool Demo);

    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var open = app.MapGroup("/auth").AllowAnonymous().RequireRateLimiting("auth");
        open.MapPost("/register", Register);
        open.MapPost("/login", async (Login body, SignInManager<AppUser> signIn) =>
        {
            var result = await signIn.PasswordSignInAsync(body.Email.Trim(), body.Password, isPersistent: true, lockoutOnFailure: true);
            return result.Succeeded ? Results.NoContent()
                : (result.IsLockedOut ? Problem("Demasiadas tentativas. Tente novamente dentro de 15 minutos.", "Too many attempts. Try again in 15 minutes.", 401)
                    : Problem("O e-mail ou a palavra-passe não estão corretos.", "The email or the password is not correct.", 401));
        });
        open.MapPost("/accept-invite", async (AcceptInvite body, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = await users.FindByIdAsync(body.UserId.ToString());
            // Invites are only for accounts that never had a password.
            if (user is null || user.PasswordHash is not null) return Problem("Este convite já não é válido. Peça um novo à administração.", "This invite is no longer valid. Ask the management for a new one.");
            var result = await users.ResetPasswordAsync(user, body.Token, body.Password);
            if (!result.Succeeded) return Problem(result);
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.NoContent();
        });
        open.MapPost("/forgot", async (Forgot body, UserManager<AppUser> users, Mailer mailer, IMemoryCache recent) =>
        {
            if (!mailer.Enabled) return Problem("O envio de e-mails não está ligado. Peça à administração um link para escolher uma palavra-passe nova.", "Email is not turned on. Ask the management for a link to choose a new password.");
            // The answer is always the same and does not wait for the email, so it never tells who has an account.
            if (await users.FindByEmailAsync(body.Email.Trim()) is { PasswordHash: not null } user && !recent.TryGetValue(("forgot", user.Id), out _))
            {
                recent.Set(("forgot", user.Id), true, TimeSpan.FromMinutes(5));
                var link = mailer.Link(await PasswordLinks.Create(users, user));
                _ = mailer.Send(new(user.Email!, user.FullName), "Condomix", Say("Escolher uma palavra-passe nova", "Choose a new password"),
                    Say($"Olá, {user.FullName}.\n\nPara escolher uma palavra-passe nova, abra este link:\n{link}\n\nO link funciona uma vez e expira ao fim de 24 horas. Se não o pediu, ignore este e-mail: a sua palavra-passe não muda.", $"Hello, {user.FullName}.\n\nTo choose a new password, open this link:\n{link}\n\nThe link works once and expires after 24 hours. If you did not ask for it, ignore this email: your password does not change."));
            }
            return Results.NoContent();
        });
        open.MapPost("/new-password", async (AcceptInvite body, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = await users.FindByIdAsync(body.UserId.ToString());
            if (user?.PasswordHash is null || !await users.VerifyUserTokenAsync(user, PasswordLinks.Provider, PasswordLinks.Purpose, body.Token)) return Problem("Este link já não é válido. Peça um novo.", "This link is no longer valid. Ask for a new one.");
            var result = await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), body.Password);
            if (!result.Succeeded) return Problem(result);
            // Too many wrong attempts are often why someone is here.
            await users.SetLockoutEndDateAsync(user, null);
            await users.ResetAccessFailedCountAsync(user);
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.NoContent();
        });
        open.MapPost("/passkey/options", async (SignInManager<AppUser> signIn) =>
            Results.Content(await signIn.MakePasskeyRequestOptionsAsync(null), "application/json"));
        open.MapPost("/passkey/login", async (PasskeyCredential body, SignInManager<AppUser> signIn) =>
        {
            var result = await signIn.PasskeySignInAsync(body.Credential);
            return result.Succeeded ? Results.NoContent() : Problem("Não foi possível entrar com esta chave de acesso.", "Could not sign in with this passkey.", 401);
        });

        var account = app.MapGroup("/account");
        account.MapPost("/logout", async (SignInManager<AppUser> signIn) => { await signIn.SignOutAsync(); return Results.NoContent(); });
        account.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> users, AppDb db, Mailer mailer, Demo demo) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();
            return Results.Ok(new Me(user.Id, user.FullName, user.Email!, user.Role, await db.Companies.Select(c => c.Name).SingleAsync(), mailer.Enabled, demo.OtherAccount(user.Email!) is not null));
        });
        account.MapGet("/passkeys", async (ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = (await users.GetUserAsync(principal))!;
            return (await users.GetPasskeysAsync(user)).Select(p => new { id = Convert.ToBase64String(p.CredentialId), p.Name, p.CreatedAt });
        });
        account.MapPost("/passkeys/options", async (ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = (await users.GetUserAsync(principal))!;
            var options = await signIn.MakePasskeyCreationOptionsAsync(new() { Id = user.Id.ToString(), Name = user.Email!, DisplayName = user.FullName });
            return Results.Content(options, "application/json");
        });
        account.MapPost("/passkeys", async (PasskeyCredential body, ClaimsPrincipal principal, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var attestation = await signIn.PerformPasskeyAttestationAsync(body.Credential);
            if (!attestation.Succeeded) return Problem("Não foi possível guardar a chave de acesso. Tente novamente.", "Could not save the passkey. Try again.");
            attestation.Passkey.Name = string.IsNullOrWhiteSpace(body.Name) ? Say("Chave de acesso", "Passkey") : body.Name.Trim();
            var result = await users.AddOrUpdatePasskeyAsync((await users.GetUserAsync(principal))!, attestation.Passkey);
            return result.Succeeded ? Results.NoContent() : Problem(result);
        });
        account.MapPost("/passkeys/remove", async (PasskeyCredential body, ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var result = await users.RemovePasskeyAsync((await users.GetUserAsync(principal))!, Convert.FromBase64String(body.Credential));
            return result.Succeeded ? Results.NoContent() : Problem(result);
        });

        var team = app.MapGroup("/team").RequireAuthorization(Access.Admin);
        team.MapGet("/", async (Tenant tenant, AppDb db) => await db.Users
            .Where(u => u.CompanyId == tenant.CompanyId && u.Role != UserRole.Owner).OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Email, u.Role, active = u.PasswordHash != null }).ToListAsync());
        team.MapPost("/", async (InviteStaff body, Tenant tenant, UserManager<AppUser> users, AppDb db, CompanyMail mail) =>
        {
            if (body.Role == UserRole.Owner) return Problem("Convide os condóminos a partir da ficha da pessoa.", "Invite owners from their entry in People.");
            return await Invite(new AppUser { FullName = body.FullName, Email = body.Email, Role = body.Role, CompanyId = tenant.CompanyId!.Value }, users, db, mail);
        });
        team.MapPost("/{id:guid}/password-link", async (Guid id, Tenant tenant, UserManager<AppUser> users, AppDb db) =>
            await db.Users.SingleOrDefaultAsync(u => u.Id == id && u.CompanyId == tenant.CompanyId && u.Role != UserRole.Owner && u.PasswordHash != null) is { } user
                ? Results.Ok(new { path = await PasswordLinks.Create(users, user) }) : Results.NotFound());
    }

    private static async Task<IResult> Register(RegisterCompany body, AppDb db, Tenant tenant, UserManager<AppUser> users, SignInManager<AppUser> signIn, Demo demo)
    {
        // People would put real details in it.
        if (demo.Enabled) return Problem("Na demonstração não se criam contas.", "The demo does not take new accounts.");
        if (string.IsNullOrWhiteSpace(body.CompanyName) || string.IsNullOrWhiteSpace(body.FullName)) return Problem("Preencha o nome da empresa e o seu nome.", "Fill in the company name and your name.");
        if (!Identifiers.IsValidNif(body.Nif)) return Problem("O NIF da empresa não é válido.", "The company's tax number (NIF) is not valid.");
        var company = new Company { Name = body.CompanyName.Trim(), Nif = body.Nif };
        tenant.CompanyId = company.Id;
        await using var transaction = await db.Database.BeginTransactionAsync();
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        var user = new AppUser { UserName = body.Email.Trim(), Email = body.Email.Trim(), FullName = body.FullName.Trim(), Role = UserRole.Admin, CompanyId = company.Id };
        var result = await users.CreateAsync(user, body.Password);
        if (!result.Succeeded) return Problem(result);
        await transaction.CommitAsync();
        await signIn.SignInAsync(user, isPersistent: true);
        return Results.NoContent();
    }

    /// <summary>Creates the account, or renews the link when it was never used. The link also goes by email when that is on.</summary>
    public static async Task<IResult> Invite(AppUser invited, UserManager<AppUser> users, AppDb db, CompanyMail mail)
    {
        invited.Email = invited.UserName = invited.Email?.Trim();
        invited.FullName = invited.FullName.Trim();
        if (string.IsNullOrEmpty(invited.Email) || invited.FullName == "") return Problem("Preencha o nome e o e-mail.", "Fill in the name and the email.");
        // A person keeps one account, even if the email on their record changes later.
        var user = invited.PersonId is { } person ? await db.Users.SingleOrDefaultAsync(u => u.PersonId == person) : null;
        user ??= await users.FindByEmailAsync(invited.Email);
        if (user is null)
        {
            var result = await users.CreateAsync(invited);
            if (!result.Succeeded) return Problem(result);
            user = invited;
        }
        else if (user.CompanyId != invited.CompanyId || user.PersonId != invited.PersonId || user.PasswordHash is not null)
            return Problem("Já existe uma conta com este e-mail.", "There is already an account with this email.");
        else if (user.Email != invited.Email)
        {
            user.Email = user.UserName = invited.Email;
            var result = await users.UpdateAsync(user);
            if (!result.Succeeded) return Problem(result);
        }
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var path = $"/convite?id={user.Id}&codigo={Uri.EscapeDataString(token)}";
        var emailed = false;
        if (mail.Enabled)
        {
            var company = await db.Companies.Select(c => c.Name).SingleAsync();
            // The invite is still good without the email, because the link is on the screen.
            try
            {
                emailed = (await mail.Send([new(user.Email!, user.FullName)], $"Convite de {company} / Invitation from {company}",
                    // The company does not know which language the person reads.
                    $"Olá, {user.FullName}.\n\n{company} convidou-o para o Condomix. Para escolher a sua palavra-passe e entrar, abra este link:\n{mail.Link(path)}\n\nO link funciona uma vez e expira ao fim de 7 dias.\n\nIn English: {company} has invited you to Condomix. To choose your password and sign in, open the link above. It works once and expires after 7 days.")).Count == 0;
            }
            catch (DomainException) { }
        }
        return Results.Ok(new { path, emailed });
    }

    /// <summary>For a text that is already in the right language.</summary>
    public static IResult Problem(string detail) => Results.Problem(detail, statusCode: 400);
    public static IResult Problem(string portuguese, string english, int status = 400) => Results.Problem(Say(portuguese, english), statusCode: status);
    private static IResult Problem(IdentityResult result) => Problem(string.Join(" ", result.Errors.Select(e => e.Description)));
}

public class AccountErrors : IdentityErrorDescriber
{
    public override IdentityError PasswordTooShort(int length) => New(nameof(PasswordTooShort), Say($"A palavra-passe precisa de, pelo menos, {length} caracteres.", $"The password needs at least {length} characters."));
    public override IdentityError DuplicateEmail(string email) => New(nameof(DuplicateEmail), Say("Já existe uma conta com este e-mail.", "There is already an account with this email."));
    public override IdentityError InvalidEmail(string? email) => New(nameof(InvalidEmail), Say("O e-mail não é válido.", "The email is not valid."));
    public override IdentityError InvalidToken() => New(nameof(InvalidToken), Say("Este convite já não é válido. Peça um novo à administração.", "This invite is no longer valid. Ask the management for a new one."));
    // The user name is the email, so its errors would only repeat the ones above.
    public override IdentityError DuplicateUserName(string userName) => New(nameof(DuplicateUserName), "");
    public override IdentityError InvalidUserName(string? userName) => New(nameof(InvalidUserName), "");
    public override IdentityError DefaultError() => New(nameof(DefaultError), Say("Não foi possível concluir. Tente novamente.", "Could not finish. Try again."));
    private static IdentityError New(string code, string text) => new() { Code = code, Description = text };
}
