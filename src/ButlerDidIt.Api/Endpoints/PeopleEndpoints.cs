using System.Security.Claims;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Parties;
using Microsoft.EntityFrameworkCore;

namespace ButlerDidIt.Api.Endpoints;

public sealed record AwaySeat(string Name);

/// <param name="In">They have their seat back. Otherwise the host was asked, and the phone looks at <see cref="BackState"/> until there's an answer.</param>
public sealed record BackResponse(Guid SeatId, string Token, string Code, string Name, bool In);

public enum BackAnswer { In, Waiting, Refused }
public sealed record BackState(BackAnswer State);

/// <summary>
/// Losing your phone's connection doesn't lose your seat (#188), in any kind of game:
///
/// <list type="bullet">
/// <item>The same phone comes back by itself: it kept its token.</item>
/// <item>Another phone, or one that forgot, gives the same name. <see cref="People.TakeBackAsync"/> says whether that's
/// enough, or whether the host has to say yes.</item>
/// <item>The host sees who's at the party and whose phone is away, and can remove anyone at any time.</item>
/// </list>
/// </summary>
public static class PeopleEndpoints
{
    public static void MapPeopleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/parties/{code}");

        // ---- The host: who's here.
        group.MapGet("/people", async (string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, People people, CancellationToken ct) =>
        {
            // Someone else's party looks the same as no party.
            var party = await parties.FindByCodeAsync(code, ct);
            return party is not null && party.HostUserId == user.FindFirstValue(ClaimTypes.NameIdentifier) ? Results.Ok(await people.ListAsync(db, party.Id, ct)) : Results.NotFound();
        }).RequireAuthorization(AuthPolicies.Host);

        // ---- Anyone with the code: whose phone is away, so somebody who's coming back can tap their name.
        group.MapGet("/away", async (string code, PartyService parties, AppDbContext db, People people, CancellationToken ct) =>
        {
            if (await parties.FindByCodeAsync(code, ct) is not { } party) return Results.NotFound();
            var seats = await db.Seats.AsNoTracking().Where(s => s.PartyId == party.Id && !s.IsLocal).OrderBy(s => s.CreatedAt).ToListAsync(ct);
            return Results.Ok(seats.Where(s => !people.IsOnline(s)).Select(s => new AwaySeat(s.DisplayName)).ToList());
        }).RequireRateLimiting(PartyEndpoints.LookRateLimit);

        // ---- "That's me": a new token for a seat that's there already.
        group.MapPost("/back", async (string code, JoinRequest req, ClaimsPrincipal user, PartyService parties, AppDbContext db, People people, CancellationToken ct) =>
        {
            if (await parties.FindByCodeAsync(code, ct) is not { } party) return Results.Problem("No party with that code.", statusCode: 404);
            if (await people.FindAsync(db, party.Id, req.Name, ct) is not { } seat) return Results.Problem("Nobody at this party has that name.", statusCode: 404);
            var token = SeatTokens.NewToken();
            var isHost = party.HostUserId == user.FindFirstValue(ClaimTypes.NameIdentifier);
            var straightIn = await people.TakeBackAsync(db, party, seat, SeatTokens.Hash(token), isHost, ct);
            return Results.Ok(new BackResponse(seat.Id, token, party.Code, seat.DisplayName, straightIn));
        }).RequireRateLimiting(PartyEndpoints.JoinRateLimit);

        // ---- What the host said. The token that isn't good for anything yet says who's asking.
        group.MapGet("/back/{seatId:guid}", async (string code, Guid seatId, HttpRequest http, PartyService parties, AppDbContext db, CancellationToken ct) =>
        {
            if (await parties.FindByCodeAsync(code, ct) is not { } party) return Results.NotFound();
            var hash = SeatTokens.Hash(http.Headers[SeatTokens.HeaderName].ToString());
            var seat = await db.Seats.AsNoTracking().Where(s => s.Id == seatId && s.PartyId == party.Id).Select(s => new { s.TokenHash, s.AskedTokenHash }).FirstOrDefaultAsync(ct);
            return Results.Ok(new BackState(seat?.TokenHash == hash ? BackAnswer.In : seat?.AskedTokenHash == hash ? BackAnswer.Waiting : BackAnswer.Refused));
        });
    }
}
