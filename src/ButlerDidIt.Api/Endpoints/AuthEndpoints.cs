using System.Security.Claims;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Plans;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ButlerDidIt.Api.Endpoints;

/// <param name="Invite">The token from an invite link (<see cref="InviteEndpoints"/>). Needed while registration is closed.</param>
/// <param name="HumanToken">The answer of the sign-up page's Turnstile widget (#103), when the site uses one.</param>
public sealed record RegisterRequest(string Email, string Password, string DisplayName, string? Invite = null, string? HumanToken = null);
public sealed record LoginRequest(string Email, string Password);
/// <param name="Access">Which games this host may start, and the plan that gives them (#100).</param>
public sealed record MeResponse(string Id, string Email, string DisplayName, bool IsAdmin, bool EmailConfirmed, AccessView Access);
/// <param name="HumanCheckKey">The site key for the sign-up form's Turnstile widget (#103), or null when the check is off.</param>
public sealed record AuthOptionsView(bool AllowRegistration, bool EmailEnabled, bool RequireConfirmedEmail, string? HumanCheckKey = null);
public sealed record ForgotRequest(string Email);
public sealed record ResetRequest(string Email, string Token, string Password);
public sealed record ConfirmRequest(string UserId, string Token);

public sealed class AuthOptions
{
    /// <summary>
    /// Set Auth__AllowRegistration=false after creating your account to make the server invite-only:
    /// new hosts then need an invite link from the admin (Admin → Sign-ups). The admin can also switch
    /// it there, which overrides this setting (see <see cref="SignUps"/>).
    /// </summary>
    public bool AllowRegistration { get; set; } = true;

    /// <summary>
    /// When true (and email is set up), hosts must click the link in their welcome email
    /// before they can create parties or generate mysteries. Stops people signing up with
    /// someone else's address.
    /// </summary>
    public bool RequireConfirmedEmail { get; set; }

    /// <summary>
    /// How often a signed-in browser's session is checked against the account. A changed password,
    /// a changed email or "Sign out everywhere else" ends the other sessions within this time.
    /// </summary>
    public int SessionCheckSeconds { get; set; } = 60;
}

/// <summary>
/// Host accounts. We use ASP.NET Core Identity for password hashing and lockout,
/// but write our own small endpoints so the rules are easy to read: the first
/// account becomes the admin, and registration can be limited to invites.
/// </summary>
public static class AuthEndpoints
{
    /// <summary>Rate-limit policy for endpoints that send email, so the site can't be used to flood an inbox.</summary>
    public const string EmailRateLimit = "email";

    /// <summary>Rate-limit policy for sign-ups, which can also send email (the confirmation link).</summary>
    public const string RegisterRateLimit = "register";

    /// <summary>The same answer whether or not the account exists, so nobody can use the form to find out who has one.</summary>
    private const string ForgotReply = "If that email has a host account, a reset link is on its way. Check your inbox (and spam folder).";

    private const string BadResetLink = "This reset link is invalid or has expired. Ask for a new one.";

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        // What the sign-in page should offer: a "Forgot password?" link only makes sense with email,
        // and "Create an account" only while sign-ups are open. The first account (the admin) can
        // always sign up, so a brand-new server offers it even when registration is closed.
        group.MapGet("/options", async (Microsoft.Extensions.Options.IOptions<AuthOptions> options, IEmailSender email, UserManager<AppUser> users,
            AppDbContext db, IHumanCheck human, CancellationToken ct) =>
            new AuthOptionsView(await SignUps.OpenAsync(db, options.Value, ct) || !await users.Users.AnyAsync(ct), email.IsConfigured,
                options.Value.RequireConfirmedEmail && email.IsConfigured, human.SiteKey));

        group.MapPost("/register", async (
            RegisterRequest req,
            AppDbContext db,
            UserManager<AppUser> users,
            SignInManager<AppUser> signIn,
            Microsoft.Extensions.Options.IOptions<AuthOptions> options,
            IEmailSender email,
            Microsoft.Extensions.Options.IOptions<AppOptions> app,
            ILogger<AuthOptions> log,
            TimeProvider clock,
            Microsoft.Extensions.Options.IOptions<PlansOptions> plans,
            IHumanCheck human,
            HttpContext http,
            CancellationToken ct) =>
        {
            // First, before anything is looked up: a script gets nowhere, whatever else it sends (#103).
            if (!await human.VerifyAsync(req.HumanToken, http.Connection.RemoteIpAddress?.ToString(), ct))
                return Results.Problem("Please finish the check that you're a person, just above the button, then try again.", statusCode: StatusCodes.Status400BadRequest);

            var isFirstUser = !await users.Users.AnyAsync();
            InviteEntity? invite = null;
            if (!string.IsNullOrWhiteSpace(req.Invite))
            {
                // An invite works whether or not registration is open, but it has to be a usable one.
                (invite, var problem) = await InviteEndpoints.FindUsableAsync(db, req.Invite, clock.GetUtcNow(), ct);
                if (invite is null) return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
                if (invite.Email is not null && users.NormalizeEmail(invite.Email) != users.NormalizeEmail(req.Email.Trim()))
                    return Results.Problem($"This invite is for {invite.Email}. Sign up with that address, or ask for a new invite.", statusCode: StatusCodes.Status400BadRequest);
            }
            else if (!isFirstUser && !await SignUps.OpenAsync(db, options.Value, ct))
                return Results.Problem("New host accounts need an invite. Ask the admin of this site for a link.", statusCode: StatusCodes.Status403Forbidden);

            var displayName = req.DisplayName.Trim();
            if (displayName.Length is < 1 or > 60)
                return Results.Problem("Display name must be 1 to 60 characters.", statusCode: StatusCodes.Status400BadRequest);

            var user = new AppUser
            {
                UserName = req.Email.Trim(), Email = req.Email.Trim(), DisplayName = displayName, IsAdmin = isFirstUser, CreatedAt = clock.GetUtcNow(),
                // The sign-up form says that creating an account means agreeing to the terms and privacy policy.
                TermsAcceptedAt = clock.GetUtcNow(),
            };
            // One transaction: the invite is used up only if the account is created (a weak password or a
            // taken email leaves it unused), and two people can't both use one link (see ClaimAsync).
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (invite is not null && !await InviteEndpoints.ClaimAsync(db, invite.Id, user.Id, clock.GetUtcNow(), ct))
                return Results.Problem(InviteEndpoints.UsedMessage, statusCode: StatusCodes.Status400BadRequest);
            var result = await users.CreateAsync(user, req.Password);
            if (!result.Succeeded)
                return Results.Problem(string.Join(" ", result.Errors.Select(e => e.Description)), statusCode: StatusCodes.Status400BadRequest);
            // A free trial, or free access for good if the invite says so, of the games it names: every game for whoever
            // signed up without one. The admin needs neither.
            if (!isFirstUser)
            {
                db.AccessGrants.Add(invite is { FreeAccess: true }
                    ? Access.FreeAccess(user.Id, clock.GetUtcNow(), "From an invite", invite.Games)
                    : Access.Trial(user.Id, clock.GetUtcNow(), plans.Value.TrialDays, invite?.Games ?? GameAccess.All));
                await db.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);

            await SendConfirmationAsync(user, users, email, app, log, ct);
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Ok(await ToMeAsync(user, http));
        }).RequireRateLimiting(RegisterRateLimit);

        group.MapPost("/login", async (LoginRequest req, SignInManager<AppUser> signIn, UserManager<AppUser> users, HttpContext http) =>
        {
            var result = await signIn.PasswordSignInAsync(req.Email.Trim(), req.Password, isPersistent: true, lockoutOnFailure: true);
            if (!result.Succeeded)
            {
                var message = result.IsLockedOut ? "Too many attempts. Try again in a few minutes." : "Wrong email or password.";
                return Results.Problem(message, statusCode: StatusCodes.Status401Unauthorized);
            }
            var user = await users.FindByNameAsync(req.Email.Trim());
            return Results.Ok(await ToMeAsync(user!, http));
        });

        group.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        // ---- Forgotten password: email a one-time link.
        group.MapPost("/forgot", async (ForgotRequest req, UserManager<AppUser> users, IEmailSender email,
            Microsoft.Extensions.Options.IOptions<AppOptions> app, ILogger<AuthOptions> log, CancellationToken ct) =>
        {
            if (!email.IsConfigured)
                return Results.Problem("This server can't send email yet. Ask the admin for a reset link.", statusCode: StatusCodes.Status400BadRequest);

            var user = await users.FindByEmailAsync(req.Email.Trim());
            if (user?.Email is not null)
            {
                var token = await users.GeneratePasswordResetTokenAsync(user);
                var link = AccountLinks.Reset(app.Value.PublicUrl!, user.Email, token);
                try
                {
                    await email.SendAsync(user.Email, "Reset your password", AccountLinks.ResetEmail(user.DisplayName, link), ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Still give the same answer: an error here would reveal that the account exists.
                    log.LogError(ex, "Could not send a password reset email");
                }
            }
            return Results.Ok(new { Message = ForgotReply });
        }).RequireRateLimiting(EmailRateLimit);

        group.MapPost("/reset", async (ResetRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn, HttpContext http) =>
        {
            var user = await users.FindByEmailAsync(req.Email.Trim());
            if (user is null) return Results.Problem(BadResetLink, statusCode: StatusCodes.Status400BadRequest);

            var result = await users.ResetPasswordAsync(user, req.Token, req.Password);
            if (!result.Succeeded)
            {
                // A bad token and a weak password both fail here; tell them apart for a helpful message.
                var badToken = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken));
                return Results.Problem(badToken ? BadResetLink : string.Join(" ", result.Errors.Select(e => e.Description)),
                    statusCode: StatusCodes.Status400BadRequest);
            }

            // Getting the link proves they own the inbox. Also clear any lockout from guessing.
            // (ResetPasswordAsync already changed the security stamp, which signs out other devices.)
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
            await users.ResetAccessFailedCountAsync(user);
            await users.SetLockoutEndDateAsync(user, null);
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Ok(await ToMeAsync(user, http));
        });

        // ---- Email confirmation
        group.MapPost("/confirm", async (ConfirmRequest req, UserManager<AppUser> users) =>
        {
            var user = await users.FindByIdAsync(req.UserId);
            var ok = user is not null && (await users.ConfirmEmailAsync(user, req.Token)).Succeeded;
            return ok ? Results.NoContent() : Results.Problem("This confirmation link is invalid or has expired. Sign in and ask for a new one.", statusCode: 400);
        });

        group.MapPost("/resend-confirmation", async (ClaimsPrincipal principal, UserManager<AppUser> users, IEmailSender email,
            Microsoft.Extensions.Options.IOptions<AppOptions> app, ILogger<AuthOptions> log, CancellationToken ct) =>
        {
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();
            if (!email.IsConfigured) return Results.Problem("This server can't send email.", statusCode: 400);
            await SendConfirmationAsync(user, users, email, app, log, ct);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.Host).RequireRateLimiting(EmailRateLimit);

        group.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> users, HttpContext http) =>
        {
            var user = await users.GetUserAsync(principal);
            return user is null ? Results.Unauthorized() : Results.Ok(await ToMeAsync(user, http));
        }).RequireAuthorization(AuthPolicies.Host);
    }

    /// <summary>The signed-in host as their pages see them, with the games they may start now.</summary>
    internal static async Task<MeResponse> ToMeAsync(AppUser u, HttpContext http)
    {
        var sp = http.RequestServices;
        var access = await Access.ForAsync(sp.GetRequiredService<AppDbContext>(), u, sp.GetRequiredService<TimeProvider>().GetUtcNow(), http.RequestAborted);
        return new(u.Id, u.Email ?? "", u.DisplayName, u.IsAdmin, u.EmailConfirmed,
            access with { Payments = sp.GetRequiredService<ButlerDidIt.Api.Billing.BillingSetup>().Enabled });
    }

    private static async Task SendConfirmationAsync(AppUser user, UserManager<AppUser> users, IEmailSender email,
        Microsoft.Extensions.Options.IOptions<AppOptions> app, ILogger log, CancellationToken ct)
    {
        if (!email.IsConfigured || user.EmailConfirmed || user.Email is null) return;
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        try
        {
            await email.SendAsync(user.Email, "Confirm your email", AccountLinks.ConfirmEmail(user.DisplayName, AccountLinks.Confirm(app.Value.PublicUrl!, user.Id, token)), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sign-up still succeeds; they can ask for another email from the host page.
            log.LogError(ex, "Could not send a confirmation email");
        }
    }

    /// <summary>
    /// Endpoint filter for "create" actions: when the server requires confirmed emails,
    /// an unconfirmed host is asked to confirm first.
    /// </summary>
    public static async ValueTask<object?> RequireConfirmedHost(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var sp = ctx.HttpContext.RequestServices;
        var required = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthOptions>>().Value.RequireConfirmedEmail
            && sp.GetRequiredService<IEmailSender>().IsConfigured;
        if (required)
        {
            var user = await sp.GetRequiredService<UserManager<AppUser>>().GetUserAsync(ctx.HttpContext.User);
            if (user is { EmailConfirmed: false })
                return Results.Problem("Please confirm your email address first. We sent you a link when you signed up.", statusCode: StatusCodes.Status403Forbidden);
        }
        return await next(ctx);
    }
}
