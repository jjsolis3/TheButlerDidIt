using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Api.Hubs;

/// <summary>
/// Parlor-game actions (#156). Like the other games', player actions use the caller's seat token and host controls check
/// the signed-in host. Each goes through <see cref="ButlerDidIt.Api.Parlor.ParlorService"/>, which refuses parties of
/// another kind.
/// </summary>
public sealed partial class PartyHub
{
    /// <summary>The host starts a round: which game, and how long everyone gets.</summary>
    public async Task ParlorStart(string code, string gameId, Pace pace)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new StartRound(now, gameId, pace));
    }

    /// <summary>The host ends the evening. The scores stay on the screens.</summary>
    public async Task ParlorEnd(string code)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new EndEvening(now));
    }

    /// <summary>The host calls time early. Phones hand in what they have.</summary>
    public async Task ParlorCallTime(string code)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new CallTime(now));
    }

    /// <summary>The host turns the page from the TV.</summary>
    public async Task ParlorHostTurn(string code, int pad, int shown)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new TurnPage(now, null, pad, shown));
    }

    /// <summary>The host hides a page from every screen, or shows it again.</summary>
    public async Task ParlorHide(string code, int pad, int page, bool hidden)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new HidePage(now, pad, page, hidden));
    }

    public async Task ParlorHandInDrawing(int round, int step, Drawing? drawing)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new HandInPage(now, seatId, round, step, drawing, null));
    }

    public async Task ParlorHandInGuess(int round, int step, string? text)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new HandInPage(now, seatId, round, step, null, text));
    }

    /// <summary>Whoever's pad is on the TV turns the page from their phone.</summary>
    public async Task ParlorTurn(int pad, int shown)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new TurnPage(now, seatId, pad, shown));
    }

    public async Task ParlorPickFavorite(int pad, int page)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PickFavorite(now, seatId, pad, page));
    }
}
