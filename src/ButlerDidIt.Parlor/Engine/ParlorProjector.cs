using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// What each screen may show, copied field by field: nothing reaches a screen unless it's written here. While the pads
/// are being passed the TV gets who's done, and a phone gets the one page it works from. That's the whole game: anyone
/// who could see another page would know too much.
/// </summary>
public static class ParlorProjector
{
    public static ParlorStageView Stage(ParlorState s, DateTimeOffset now) => new(
        s.Version, s.Phase, s.Rating,
        s.Players.Select(p => new ParlorPlayerView(p.SeatId, p.Name, p.PhotoUrl, p.Score,
            InRound: s.Relay is { } r && r.Seats.Any(x => x.SeatId == p.SeatId))).ToList(),
        s.Round, s.GameId is null ? null : ParlorGames.Find(s.GameId), s.Pace, s.BetweenRounds,
        s.Relay is null ? null : Relay(s, s.Relay), now);

    private static RelayView Relay(ParlorState s, RelayRound r) => new(
        r.Stage, r.Step, r.Steps, r.Deadline,
        // In the order people joined. The passing order would say whose drawing everyone is guessing.
        r.Seats.OrderBy(x => s.Players.FindIndex(p => p.SeatId == x.SeatId) is >= 0 and var i ? i : int.MaxValue).ThenBy(x => x.Name).Select(x => new RelaySeatView(x.SeatId, x.Name, r.Stage != RelayStage.Passing || DoodleRelay.HasHandedIn(r, x.SeatId))).ToList(),
        r.Stage == RelayStage.Reveal ? Pad(r, r.OpenPad) : null,
        r.Pads.Count);

    private static RelayPadView Pad(RelayRound r, int number)
    {
        var pad = r.Pads[number];
        var allShown = r.Shown >= pad.Pages.Count;
        return new(number, r.Seats[number].SeatId, r.Seats[number].Name, pad.Phrase,
            pad.Pages.Take(r.Shown).Select(p => new RelayPageView(p.SeatId, r.Seats.First(x => x.SeatId == p.SeatId).Name, p.Kind,
                p.Hidden ? null : p.Drawing, p.Hidden ? null : p.Text, p.Hidden)).ToList(),
            pad.Pages.Count, pad.Favorite,
            allShown && pad.Favorite is null ? DoodleRelay.CanBePicked(r, pad).ToList() : []);
    }

    public static ParlorPlayerScreen Player(ParlorState s, Guid seatId, DateTimeOffset now)
    {
        if (s.FindPlayer(seatId) is null) throw new GameRuleException("You're not at this party.");
        return new(s.Version, Stage(s, now), seatId, Task(s, seatId));
    }

    private static RelayTaskView? Task(ParlorState s, Guid seatId)
    {
        if (s.Relay is not { Stage: RelayStage.Passing } r || DoodleRelay.PadWith(r, seatId) is not { } pad || DoodleRelay.HasHandedIn(r, seatId)) return null;
        var source = DoodleRelay.Source(pad);
        return DoodleRelay.TaskFor(pad) == RelayTask.Draw
            ? new(s.Round, r.Step, RelayTask.Draw, source?.Text ?? pad.Phrase, null, First: source is null)
            : new(s.Round, r.Step, RelayTask.Guess, null, source!.Drawing, First: false);
    }
}
