using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using ButlerDidIt.Ai;
using ButlerDidIt.Ai.Generation;
using ButlerDidIt.Api.Ai;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Billing;
using ButlerDidIt.Api.Content;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Escape;
using ButlerDidIt.Api.Parlor;
using ButlerDidIt.Api.Games;
using ButlerDidIt.Api.Hubs;
using ButlerDidIt.Api.Insights;
using ButlerDidIt.Api.Kit;
using ButlerDidIt.Api.Legal;
using ButlerDidIt.Api.Media;
using ButlerDidIt.Api.Monitoring;
using ButlerDidIt.Ai.Media;
using ButlerDidIt.Api.Narration;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Api.Scale;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

// `--migrate` is our own flag (see "startup tasks" below). Take it out before ASP.NET reads the
// arguments as settings, which would otherwise treat the next argument as its value.
var migrateOnly = args.Contains("--migrate");
var builder = WebApplication.CreateBuilder(args.Where(a => a != "--migrate").ToArray());
var config = builder.Configuration;

// ---------------------------------------------------------------- options
builder.Services.Configure<ContentOptions>(config.GetSection("Content"));
builder.Services.Configure<AuthOptions>(config.GetSection("Auth"));
builder.Services.Configure<EmailOptions>(config.GetSection("Email"));
builder.Services.Configure<AppOptions>(config.GetSection("App"));
builder.Services.Configure<AiOptions>(config.GetSection("Ai"));
builder.Services.Configure<MediaOptions>(config.GetSection("Media"));
builder.Services.Configure<RetentionOptions>(config.GetSection("Retention"));
builder.Services.Configure<ScaleOptions>(config.GetSection("Scale"));
builder.Services.Configure<ButlerDidIt.Api.Plans.PlansOptions>(config.GetSection("Plans"));
builder.Services.Configure<BillingOptions>(config.GetSection("Billing"));
builder.Services.Configure<LegalOptions>(config.GetSection("Legal"));
builder.Services.Configure<AlertOptions>(config.GetSection("Alerts"));
builder.Services.Configure<TurnstileOptions>(config.GetSection("Turnstile"));
var scale = config.GetSection("Scale").Get<ScaleOptions>() ?? new ScaleOptions();

// ---------------------------------------------------------------- database
var connectionString = config.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Default to your PostgreSQL connection string.");
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));

// Locks shared by every server (Postgres advisory locks). They only do something with
// Scale:MultiInstance on; one server uses in-process locks, exactly as before.
builder.Services.AddSingleton(_ => new ClusterLock(scale.MultiInstance ? NpgsqlDataSource.Create(connectionString) : null));

// ---------------------------------------------------------------- authentication
// Two ways to prove who you are:
//   * Hosts sign in with email/password and get a cookie (ASP.NET Core Identity).
//   * Guests get a seat token when they join a party (SeatTokenHandler).
builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();
builder.Services.AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, SeatTokenHandler>(SeatTokens.Scheme, null);

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "butler.auth";
    o.Cookie.HttpOnly = true; // JavaScript can't read it, so XSS can't steal it
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.SlidingExpiration = true;
    // This is an API: answer 401/403 instead of redirecting to a login page.
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});

builder.Services
    .AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.Lockout.MaxFailedAccessAttempts = 8;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    // Password-reset and email-confirmation tokens. They're signed with the Data
    // Protection keys and include the user's security stamp, so a reset link stops
    // working once it has been used (using it changes the stamp).
    .AddDefaultTokenProviders();
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = AccountTokens.Lifespan);
// Each signed-in browser re-checks its session against the account this often (it's 30 minutes by
// default), so "Sign out everywhere else" and a password change end other sessions within a minute.
builder.Services.Configure<SecurityStampValidatorOptions>(o =>
    o.ValidationInterval = TimeSpan.FromSeconds(config.GetValue("Auth:SessionCheckSeconds", 60)));
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
// The sign-up form's check that a person is filling it in (#103): Cloudflare Turnstile once its keys are set, else none.
builder.Services.AddHttpClient();
builder.Services.AddSingleton<IHumanCheck>(sp => sp.GetRequiredService<IOptions<TurnstileOptions>>().Value.Configured
    ? ActivatorUtilities.CreateInstance<TurnstileCheck>(sp)
    : new NoHumanCheck());

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.Host, p => p.AddAuthenticationSchemes(IdentityConstants.ApplicationScheme).RequireAuthenticatedUser())
    .AddPolicy(AuthPolicies.Seat, p => p.AddAuthenticationSchemes(SeatTokens.Scheme).RequireAuthenticatedUser())
    .AddPolicy(AuthPolicies.PartyMember, p => p
        .AddAuthenticationSchemes(IdentityConstants.ApplicationScheme, SeatTokens.Scheme)
        .RequireAuthenticatedUser());

// Keys that encrypt the auth cookie (and the AI API keys). If they only lived in memory,
// every redeploy would log every host out. In Docker, point KeysPath at a mounted volume.
// With several servers, every server must use the same keys, so keep them in the database
// (DataProtection:Store=Database); see DataProtectionKeyImport for moving existing keys there.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("ButlerDidIt");
if (string.Equals(config["DataProtection:Store"], "Database", StringComparison.OrdinalIgnoreCase))
{
    dataProtection.PersistKeysToDbContext<AppDbContext>();
}
else if (config["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// ---------------------------------------------------------------- rate limiting
// Joins per minute per address: enough for a whole party on one Wi-Fi, too few to guess party codes.
// Configurable (RateLimits:JoinPerMinute) so the end-to-end tests, which seat dozens of guests from
// one machine within a minute, can raise it. Real servers keep the default.
var joinsPerMinute = builder.Configuration.GetValue("RateLimits:JoinPerMinute", 20);
// Sign-ups per hour per address. Registering can send a confirmation email, so without a limit an
// open server could be used to spam inboxes. Ten an hour is plenty for a household of hosts.
var registrationsPerHour = builder.Configuration.GetValue("RateLimits:RegisterPerHour", 10);
// Checkouts, billing pages and "check my payment" per five minutes per address: each one calls Stripe, so a stuck
// button can't run up thousands. Configurable for the billing tests, which buy a lot from one address.
var billingPerFiveMinutes = builder.Configuration.GetValue("RateLimits:BillingPerFiveMinutes", 30);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(PartyEndpoints.JoinRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = joinsPerMinute, Window = TimeSpan.FromMinutes(1) }));
    // Looking at who was already playing doesn't count as joining: a whole party looks, and then joins.
    o.AddPolicy(PartyEndpoints.LookRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = joinsPerMinute * 3, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy(AuthEndpoints.EmailRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) }));
    o.AddPolicy(AuthEndpoints.RegisterRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = registrationsPerHour, Window = TimeSpan.FromHours(1) }));
    o.AddPolicy(BillingEndpoints.RateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = billingPerFiveMinutes, Window = TimeSpan.FromMinutes(5) }));
});

// ---------------------------------------------------------------- JSON
// Reuse the game's JSON rules everywhere (camelCase, enums as strings) so the
// browser sees the same shapes over HTTP and over SignalR.
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
});

// ---------------------------------------------------------------- game services
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ContentCatalog>();
builder.Services.AddSingleton<PartyLocks>();
// Each kind of game plugs in as a module; the platform finds it by the party's GameKind.
builder.Services.AddSingleton<IGameModule, MysteryModule>();
builder.Services.AddSingleton<EscapeCatalog>();
builder.Services.AddSingleton<IGameModule, EscapeModule>();
builder.Services.AddScoped<EscapeService>();
builder.Services.AddScoped<EscapeGameMaster>();
builder.Services.AddScoped<INarrator>(sp => sp.GetRequiredService<EscapeGameMaster>());
builder.Services.AddSingleton<ParlorCatalog>();
builder.Services.AddSingleton<IGameModule, ParlorModule>();
builder.Services.AddScoped<ParlorService>();
builder.Services.AddScoped<ParlorButler>();
builder.Services.AddScoped<INarrator>(sp => sp.GetRequiredService<ParlorButler>());
builder.Services.AddScoped<LineRecorder>();
builder.Services.AddSingleton<NarrationQueue>();
builder.Services.AddSingleton<IPartySavedHandler, NarrationTrigger>();
builder.Services.AddHostedService<NarrationWorker>();
builder.Services.AddSingleton<GameModules>();
builder.Services.AddSingleton<SeatPresence>();
builder.Services.AddSingleton<People>();
builder.Services.AddSingleton<PresenceWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<PresenceWorker>());
builder.Services.AddScoped<PartyRuntime>();
builder.Services.AddScoped<PartyService>();
builder.Services.AddScoped<PartyDealer>();
builder.Services.AddHostedService<PartyTicker>();
builder.Services.AddSingleton<RetentionWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<RetentionWorker>());
// Monitoring (#103): OpenTelemetry when OTEL_EXPORTER_OTLP_ENDPOINT is set, and the admin's alerts.
builder.AddTelemetry();
builder.Services.AddSingleton<AlertWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AlertWorker>());

// ---------------------------------------------------------------- AI (see docs/ai-setup.md)
// Every AI call goes through AiGateway, which picks the provider for the role
// (Claude, ChatGPT, Gemini or Ollama), enforces the budget and logs usage.
builder.Services.AddSingleton<AiKeyProtector>();
builder.Services.AddSingleton<IChatClientFactory>(sp =>
    new ChatClientFactory(allowFake: sp.GetRequiredService<IOptions<AiOptions>>().Value.AllowFakeProvider));
builder.Services.AddScoped<IAiSettingsSource, DbAiSettingsSource>();
builder.Services.AddSingleton<IAiUsageSink, DbAiUsageSink>();
builder.Services.AddScoped<IAiBudget, DbAiBudget>();
builder.Services.AddScoped<AiGateway>();
builder.Services.AddScoped<MysteryGenerator>();
builder.Services.AddScoped<EscapeRoomGenerator>();
builder.Services.AddScoped<ParlorDeckWriter>();
builder.Services.AddScoped<VersionRemixer>();
builder.Services.AddScoped<AiGameService>();
builder.Services.AddSingleton<VerdictQueue>();
builder.Services.AddSingleton<JobEvents>();
// Spectator mode (#112): telling screens who's watching, and keeping cheers to a trickle.
builder.Services.AddSingleton<Audience>();
builder.Services.AddSingleton<CheerLimiter>();
builder.Services.AddHostedService<VerdictWorker>();
builder.Services.AddSingleton<GenerationWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<GenerationWorker>());

// ---------------------------------------------------------------- media (voices, pictures, selfies, printables)
builder.Services.AddSingleton<IMediaClientFactory>(sp =>
    new MediaClientFactory(allowFake: sp.GetRequiredService<IOptions<AiOptions>>().Value.AllowFakeProvider));
builder.Services.AddScoped<MediaGateway>();
// Local folder by default; S3-compatible storage (Media:Storage=S3) when several servers must share the files.
if (string.Equals(config["Media:Storage"], "S3", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddSingleton<IMediaStore, S3MediaStore>();
else
    builder.Services.AddSingleton<IMediaStore, LocalMediaStore>();
builder.Services.AddScoped<MediaService>();
builder.Services.AddSingleton<MediaWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MediaWorker>());

// ---------------------------------------------------------------- payments (#101, see "Payments with Stripe" in docs/deploy-coolify.md)
// Off unless a payment provider is set up. Hosts' access always comes from the provider's own word, read fresh.
builder.Services.AddSingleton<BillingSetup>();
builder.Services.AddSingleton<BillingCatalog>();
builder.Services.AddSingleton<BillingLocks>();
builder.Services.AddScoped<BillingService>();
// The terms, privacy and refund pages (#103), which name the services the site uses (payments among them).
builder.Services.AddSingleton<LegalPages>();

var signalR = builder.Services
    .AddSignalR(o =>
    {
        o.AddFilter<GameRuleHubFilter>();
        // The default is 32 KB, and a full drawing (Drawing.MaxPoints) is a little more. Everything else a phone sends is tiny.
        o.MaximumReceiveMessageSize = 64 * 1024;
        // A phone that hears nothing for 25 seconds (lib/hub.ts) hangs up and tries again. The default is 15, which is too close to that.
        o.KeepAliveInterval = TimeSpan.FromSeconds(10);
    })
    .AddJsonProtocol(o =>
    {
        o.PayloadSerializerOptions.PropertyNamingPolicy = GameJson.Options.PropertyNamingPolicy;
        o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
    });
// SignalR groups live inside one process. With several servers, Redis relays every message to
// all of them, so the TV on one server hears about a guest's move made on another.
if (scale.Redis is { Length: > 0 } redis)
{
    signalR.AddStackExchangeRedis(redis, o => o.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal("butler"));
}

builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();
builder.Services.AddProblemDetails();

// QuestPDF is free under its Community licence for individuals, open-source
// projects and companies under $1M revenue; this line records that choice.
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
// A character none of a kit's fonts has (an emoji typed into a handout, a name in another script) prints blank,
// rather than failing the whole kit. The fonts cover everything the game itself writes (see EscapeKitTests).
QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

var app = builder.Build();

// ---------------------------------------------------------------- startup tasks
// Apply database migrations and load content before accepting traffic.
//   * `dotnet ButlerDidIt.Api.dll --migrate` does only this and exits: a deploy step that runs
//     before the new servers start (set Database__MigrateOnStartup=false on the servers then).
//   * With several servers starting together, the startup lock makes them take turns, so two
//     never seed the same themes at once. The second finds nothing left to do.
if (migrateOnly || !app.Configuration.GetValue<bool>("SkipStartupTasks"))
{
    // Another server holds the lock for as long as its migrations and seeding take, which on a fresh
    // database (or a busy server) is longer than the 30 seconds a database command gets by default.
    await using (await app.Services.GetRequiredService<ClusterLock>().AcquireAsync("startup", CancellationToken.None, TimeSpan.FromMinutes(10)))
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (migrateOnly || app.Configuration.GetValue("Database:MigrateOnStartup", true)) await db.Database.MigrateAsync();
        await DataProtectionKeyImport.RunAsync(app.Configuration, db, app.Logger);
        var contentRoot = Path.Combine(app.Environment.ContentRootPath, app.Services.GetRequiredService<IOptions<ContentOptions>>().Value.Root);
        await app.Services.GetRequiredService<ContentCatalog>().SeedAsync(contentRoot);
        app.Logger.LogInformation("Loaded {Count} escape rooms", app.Services.GetRequiredService<EscapeCatalog>().Rooms.Count); // fails fast if one is broken
        app.Logger.LogInformation("Loaded {Count} parlor prompts", app.Services.GetRequiredService<ParlorCatalog>().Decks.All.Sum(d => d.Deck.Count)); // and so do these
        await AiConfigSeeder.SeedAsync(app.Services);
    }
    if (migrateOnly)
    {
        app.Logger.LogInformation("Database migrated and content loaded; exiting because of --migrate.");
        return;
    }
}

// ---------------------------------------------------------------- pipeline
// Game rule violations become 400s with a friendly message instead of 500s.
app.UseExceptionHandler(errorApp => errorApp.Run(async ctx =>
{
    var error = ctx.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, message) = error switch
    {
        GameRuleException e => (StatusCodes.Status400BadRequest, e.Message),
        AiException e => (StatusCodes.Status400BadRequest, e.Message),
        KeyNotFoundException e => (StatusCodes.Status404NotFound, e.Message),
        // A body that can't be read (a difficulty that doesn't exist, say): the client's mistake, not ours.
        BadHttpRequestException e => (e.StatusCode, "That request couldn't be read."),
        _ => (StatusCodes.Status500InternalServerError, "Something went wrong."),
    };
    ctx.Response.StatusCode = status;
    await Results.Problem(message, statusCode: status).ExecuteAsync(ctx);
}));

app.UseDefaultFiles();
app.UseStaticFiles(); // the built React app in wwwroot
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/healthz");
app.MapAuthEndpoints();
app.MapAdminHostEndpoints();
app.MapAdminHubEndpoints();
app.MapInviteEndpoints();
app.MapBillingEndpoints();
app.MapLegalEndpoints();
app.MapAccountEndpoints();
app.MapRecapEndpoints();
app.MapScenarioEditorEndpoints();
app.MapThemeEndpoints();
app.MapEscapeEndpoints(app.Configuration);
app.MapEscapeEditorEndpoints();
app.MapEscapeMediaEndpoints();
app.MapParlorEndpoints();
app.MapParlorDeckEndpoints();
app.MapParlorSeasonEndpoints();
app.MapMysteryMediaEndpoints();
app.MapInsightsEndpoints();
app.MapPartyEndpoints();
app.MapSpectatorEndpoints();
app.MapPeopleEndpoints();
app.MapMediaEndpoints();
app.MapAiEndpoints();
app.MapGenerationEndpoints();
app.MapMediaApi();
app.MapKitEndpoints();
app.MapEscapeKitEndpoints();
app.MapHub<PartyHub>("/hubs/party");

// Any other URL (/join/ABC123, /stage/ABC123…) is a page in the React app.
app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Exposed so integration tests can start the app with WebApplicationFactory.</summary>
public partial class Program;
