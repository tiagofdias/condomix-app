using System.Net;
using System.Text.RegularExpressions;
using Condomix.Api.Data;
using Condomix.Api.Finance;
using Condomix.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Condomix.Api.Auth;

public record Recipient(string Email, string Name);

/// <summary>Sends through Brevo's web address, because the free host blocks the usual email ports. Without a key nothing is sent, and people share the links themselves.</summary>
public partial class Mailer(IConfiguration config, IHttpClientFactory clients, ILogger<Mailer> log)
{
    private readonly string key = config["Email:Key"] ?? "", from = config["Email:From"] ?? "";
    // Never taken from the request: a false host name would send people's links to someone else.
    private readonly string address = (config["AppUrl"] is { Length: > 0 } url ? url : config["RENDER_EXTERNAL_URL"] ?? "").TrimEnd('/');

    public bool Enabled => key != "" && from != "" && address != "";
    public string Link(string path) => address + path;

    public async Task<bool> Send(Recipient to, string sender, string subject, string text, Recipient? replyTo = null)
    {
        if (!Enabled) return false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, config["Email:Url"] ?? "https://api.brevo.com/v3/smtp/email");
            request.Headers.Add("api-key", key);
            var html = Links().Replace(WebUtility.HtmlEncode(text), """<a href="$0">$0</a>""").Replace("\n", "<br>\n");
            var message = new Dictionary<string, object> { ["sender"] = new { name = sender, email = from }, ["to"] = new[] { new { email = to.Email, name = to.Name } }, ["subject"] = subject, ["textContent"] = text, ["htmlContent"] = html };
            if (replyTo is not null) message["replyTo"] = new { email = replyTo.Email, name = replyTo.Name };
            request.Content = JsonContent.Create(message);
            using var client = clients.CreateClient("email");
            using var response = await client.SendAsync(request);
            if (response.IsSuccessStatusCode) return true;
            log.LogError("The email service answered {Status}: {Answer}", (int)response.StatusCode, await response.Content.ReadAsStringAsync());
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { log.LogError(error, "The email service did not answer."); }
        return false;
    }

    [GeneratedRegex(@"https?://[^\s<]+")]
    private static partial Regex Links();
}

/// <summary>Email in the name of one company. Anyone can register a company, so each one has a daily limit.</summary>
public class CompanyMail(Mailer mailer, AppDb db, LisbonClock clock)
{
    public const int DailyLimit = 100;
    public bool Enabled => mailer.Enabled;
    public string Link(string path) => mailer.Link(path);

    /// <summary>Returns the people it could not reach. Each one gets a separate message, so nobody sees the other addresses.</summary>
    public async Task<List<Recipient>> Send(IReadOnlyCollection<Recipient> to, string subject, string text, Guid? replyTo = null)
    {
        if (!Enabled) throw new DomainException("O envio de e-mails não está ligado.", "Email is not turned on.");
        if (to.Count == 0) return [];
        var today = clock.Today;
        var allowed = await db.Companies.Where(c => (c.EmailsOn == today ? c.EmailsSent : 0) + to.Count <= DailyLimit)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.EmailsSent, c => (c.EmailsOn == today ? c.EmailsSent : 0) + to.Count).SetProperty(c => c.EmailsOn, today));
        if (allowed == 0) throw new DomainException($"Só pode enviar {DailyLimit} e-mails por dia. Tente amanhã.", $"You can only send {DailyLimit} emails a day. Try again tomorrow.");
        var sender = await db.Companies.Select(c => c.Name).SingleAsync();
        var answer = await db.Users.Where(u => u.Id == replyTo).Select(u => new Recipient(u.Email!, u.FullName)).SingleOrDefaultAsync();
        var failed = new System.Collections.Concurrent.ConcurrentBag<Recipient>();
        await Parallel.ForEachAsync(to, new ParallelOptions { MaxDegreeOfParallelism = 5 }, async (person, _) => { if (!await mailer.Send(person, sender, subject, text, answer)) failed.Add(person); });
        return [.. failed];
    }
}

/// <summary>Links to choose a new password. They last less than invites, because the account already has data in it.</summary>
public class PasswordLinks(IDataProtectionProvider protection, ILogger<DataProtectorTokenProvider<AppUser>> log)
    : DataProtectorTokenProvider<AppUser>(protection, Microsoft.Extensions.Options.Options.Create(new DataProtectionTokenProviderOptions { Name = Provider, TokenLifespan = TimeSpan.FromHours(24) }), log)
{
    public const string Provider = "PasswordLink", Purpose = "new-password";
    public static async Task<string> Create(UserManager<AppUser> users, AppUser user) =>
        $"/nova-palavra-passe?id={user.Id}&codigo={Uri.EscapeDataString(await users.GenerateUserTokenAsync(user, Provider, Purpose))}";
}
