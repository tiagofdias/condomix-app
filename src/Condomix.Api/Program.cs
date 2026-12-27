using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Condomix.Api.Auth;
using Condomix.Api.Buildings;
using Condomix.Api.Data;
using Condomix.Api.Finance;
using Condomix.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

// Vercel's Neon integration gives the address in this form. The other one it gives, DATABASE_URL, goes through a pooler.
if (builder.Configuration["DATABASE_URL_UNPOOLED"] is { Length: > 0 } url && string.IsNullOrEmpty(builder.Configuration.GetConnectionString("Database")))
{
    var address = new Uri(url);
    var login = address.UserInfo.Split(':', 2).Select(Uri.UnescapeDataString).ToArray();
    builder.Configuration["ConnectionStrings:Database"] = new NpgsqlConnectionStringBuilder
    {
        Host = address.Host, Port = address.Port > 0 ? address.Port : 5432, Database = Uri.UnescapeDataString(address.AbsolutePath.Trim('/')),
        Username = login[0], Password = login[1], SslMode = SslMode.VerifyFull,
    }.ToString();
}
// A transaction pooler mixes sessions, and with them the companies.
if (builder.Configuration.GetConnectionString("Database")?.Contains("-pooler.") == true)
    throw new InvalidOperationException("Use the direct database address, without \"-pooler\".");

services.AddSingleton(TimeProvider.System);
services.AddSingleton<LisbonClock>();
services.AddScoped<Tenant>();
services.AddScoped<TenantConnectionInterceptor>();
services.AddDbContext<AppDb>((provider, options) => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Database"))
    .AddInterceptors(provider.GetRequiredService<TenantConnectionInterceptor>()));
services.AddScoped<Ledger>();
services.AddScoped<AccountViews>();
services.AddScoped<Accounting>();
services.AddScoped<Condomix.Api.Compliance.Statements>();
services.AddScoped<SampleData>();
services.AddSingleton<Demo>();
services.AddMemoryCache();
services.AddHttpClient("email", c => c.Timeout = TimeSpan.FromSeconds(15));
services.AddSingleton<Mailer>();
services.AddScoped<CompanyMail>();
services.AddDataProtection().SetApplicationName("Condomix").PersistKeysToDbContext<AppDb>();

services.AddIdentityCore<AppUser>(options =>
    {
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        options.User.RequireUniqueEmail = true;
        // Length protects better than forced symbols.
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = options.Password.RequireLowercase = options.Password.RequireUppercase = options.Password.RequireNonAlphanumeric = false;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AppDb>().AddSignInManager().AddDefaultTokenProviders()
    .AddTokenProvider<PasswordLinks>(PasswordLinks.Provider)
    .AddClaimsPrincipalFactory<ClaimsFactory>().AddErrorDescriber<AccountErrors>();
services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromDays(7));
if (builder.Configuration["Passkeys:Domain"] is { Length: > 0 } domain)
    services.Configure<IdentityPasskeyOptions>(o => o.ServerDomain = domain);

services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "condomix";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
});
services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(Access.Admin, p => p.RequireRole(nameof(UserRole.Admin)))
    .AddPolicy(Access.Staff, p => p.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Staff)))
    .AddPolicy(Access.Owner, p => p.RequireRole(nameof(UserRole.Owner)).RequireClaim(Access.PersonClaim));
services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "",
        _ => new() { PermitLimit = builder.Configuration.GetValue("RateLimit:AuthPerMinute", 20), Window = TimeSpan.FromMinutes(1) }));
});
services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    // A missing field is a mistake in the request, not a null that breaks something later.
    o.SerializerOptions.RespectNullableAnnotations = o.SerializerOptions.RespectRequiredConstructorParameters = true;
});
services.AddProblemDetails();
services.AddHealthChecks();

var app = builder.Build();

// Only behind a host that sets these headers itself, such as Render. The last address is the one the host added.
if (app.Configuration.GetValue<bool>("TrustProxy"))
{
    var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
    app.UseForwardedHeaders(forwarded);
}
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler(); app.UseHsts(); }
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    await next();
});
// Other sites must not send changes with someone's session. Browsers always say where a request comes from.
app.Use(async (context, next) =>
{
    var from = context.Request.Headers["Sec-Fetch-Site"].ToString();
    var changes = !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method);
    if (changes && from is not ("" or "same-origin")) { context.Response.StatusCode = StatusCodes.Status403Forbidden; return; }
    await next();
});
// The web app says which language it is in. A plain download link can only say it in its address.
app.Use(async (context, next) =>
{
    Language.Set(context.Request.Query["lang"].ToString() is { Length: > 0 } asked ? asked : context.Request.Headers.AcceptLanguage.ToString());
    await next();
});
// A host that pauses the app between visits leaves dead database connections behind.
var lastRequest = Environment.TickCount64;
app.Use(async (context, next) =>
{
    if (Environment.TickCount64 - Interlocked.Exchange(ref lastRequest, Environment.TickCount64) > 60_000) NpgsqlConnection.ClearAllPools();
    await next();
});
var demo = app.Services.GetRequiredService<Demo>();
if (demo.Enabled) app.Use(next => context => demo.Guard(context, next));
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
    {
        var tenant = context.RequestServices.GetRequiredService<Tenant>();
        tenant.CompanyId = Guid.Parse(context.User.FindFirst(Access.CompanyClaim)!.Value);
        tenant.UserId = context.User.UserId();
    }
    try { await next(); }
    // Business rules answer with a message people can act on.
    catch (DomainException error) when (!context.Response.HasStarted) { await Results.Problem(error.Message, statusCode: 400).ExecuteAsync(context); }
});
app.UseAuthorization();

var api = app.MapGroup("/api");
api.MapAuth();
api.MapBuildings();
api.MapFinance();
api.MapJobs();
demo.Map(api);
api.MapFallback(() => Results.NotFound()).AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapFallbackToFile("index.html").AllowAnonymous();

if (args.Contains("migrate") || app.Configuration.GetValue<bool>("MigrateOnStart")) await Migrate(app.Services);
if (demo.Enabled) await demo.EraseYesterday();
Language.Set(args.Contains("en") ? "en" : null);
if (args.Contains("sample")) await using (var scope = app.Services.CreateAsyncScope()) await scope.ServiceProvider.GetRequiredService<SampleData>().Create();
if (args.Contains("migrate") || args.Contains("sample")) return;
// For an administrator who forgot the password and has nobody else to ask.
if (args is ["password-link", var forgotten])
{
    await using var scope = app.Services.CreateAsyncScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
    var user = await users.FindByEmailAsync(forgotten);
    Console.WriteLine(user?.PasswordHash is null ? "No account with this email." : "Open the address of the app followed by: " + await PasswordLinks.Create(users, user));
    return;
}
app.Run();

static async Task Migrate(IServiceProvider services)
{
    var options = new DbContextOptionsBuilder<AppDb>()
        // No interceptor: migrations run as the database owner, not as the restricted role.
        .UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString("Database"))
        .UseApplicationServiceProvider(services).Options;
    await using var db = new AppDb(options, new Tenant());
    await db.Database.MigrateAsync();
}

public partial class Program;
