using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// What each screen may show, copied field by field: nothing reaches a screen unless it's written here. While the pads
/// are being passed the TV gets who's done, and a phone gets the one page it works from. That's the whole game: anyone
/// who could see another page would know too much.
/// </summary>
public static partial class ParlorProjector
{
    /// <param name="season">The standings before tonight, when the evening counts for a season.</param>
    public static ParlorStageView Stage(ParlorState s, DateTimeOffset now, SeasonSoFar? season = null) => s.Rules is null ? OnTheTv(s, now, season) : OnTheTv(s.WithoutRound(), now, season);

    private static ParlorStageView OnTheTv(ParlorState s, DateTimeOffset now, SeasonSoFar? season) => new(
        s.Version, s.Phase, s.Rating, s.Deck?.Title,
        s.Players.Select(p => new ParlorPlayerView(p.SeatId, p.Name, p.PhotoUrl, p.Score,
            InRound: s.Current?.Seats.Any(x => x.SeatId == p.SeatId) ?? false)).ToList(),
        s.Round, s.GameId is null ? null : ParlorGames.Find(s.GameId), s.Pace, s.BetweenRounds, Rules(s),
        s.Relay is null ? null : Relay(s, s.Relay), s.Flock is null ? null : Flock(s.Flock), s.Blend is null ? null : Blend(s.Blend),
        s.Slip is null ? null : Slip(s.Slip), s.Butler is null ? null : Butler(s.Butler),
        s.Blackjack is null ? null : Blackjack(s.Blackjack), s.Poker is null ? null : Poker(s, s.Poker), s.Ring is null ? null : Ring(s, s.Ring),
        s.Wit is null ? null : Wit(s.Wit), s.House is null ? null : House(s.House), s.Pinch is null ? null : Pinch(s.Pinch), s.Between is null ? null : Between(s.Between),
        s.Eights is null ? null : Eights(s.Eights), s.Cheat is null ? null : Cheat(s.Cheat),
        s.Current is ICardGame { Break: { } pause } ? new(pause.Since is not null, pause.Nobody) : null,
        s.NextBy, s.BetweenRounds && s.Vote is { } vote ? Vote(s, vote) : null, s.BetweenRounds && s.Plan is { } plan ? Plan(s, plan) : null,
        season is null ? [] : (s.Phase == ParlorPhase.Finished ? Engine.Records.Broken(season.People, Awards.Evening(s.Notes), s.Players) : s.BetweenRounds ? Engine.Records.BrokenJustNow(season.People, s) : []).Select(Record).ToList(),
        s.Titles,
        season is not null && (s.BetweenRounds || s.Phase == ParlorPhase.Finished) ? Season.With(season, s) : null, s.Notes.Count > 0, AiHost(s), now);

    private static RulesView? Rules(ParlorState s)
    {
        if (s.Rules is not { } r) return null;
        var (game, readers) = (ParlorGames.Find(r.GameId)!, ParlorEngine.Reading(s).ToList());
        var how = HowItGoes.For(game, readers.Count, r.Bells, r.Table?.Night ?? false)!;
        return new(game, s.Round + 1, how.Aim, how.Steps, readers.Select(p => new RulesReaderView(p.SeatId, p.Name, r.Ready.Contains(p.SeatId))).ToList());
    }

    /// <summary>The line only while it fits: after a reload in the next round, nobody needs to read about the last one.</summary>
    private static AiHostView? AiHost(ParlorState s) => !s.AiHost.On ? null : new(EveningHost.Voice,
        s.Cues.FindLast(c => c.Text is not null) is { } cue && EveningHost.Fits(s, cue) ? new(cue.Id, cue.Text!, cue.AudioUrl) : null);

    private static RelayView Relay(ParlorState s, RelayRound r) => new(
        r.Stage, r.Step, r.Steps, r.Deadline,
        // In the order people joined. The passing order would say whose drawing everyone is guessing.
        r.Seats.OrderBy(x => s.Players.FindIndex(p => p.SeatId == x.SeatId) is >= 0 and var i ? i : int.MaxValue).ThenBy(x => x.Name).Select(x => new RelaySeatView(x.SeatId, x.Name, r.Stage != RelayStage.Passing || DoodleRelay.HasHandedIn(r, x.SeatId))).ToList(),
        r.Stage == RelayStage.Reveal ? Pad(s, r, r.OpenPad) : null,
        r.Pads.Count,
        !r.IsOver ? [] : r.Seats.Select(x => (Seat: x, Stars: DoodleRelay.StarsOf(r, x.SeatId))).OrderByDescending(x => x.Stars.Total).ThenBy(x => x.Seat.Name)
            .Select(x => new RelayResultView(x.Seat.SeatId, x.Seat.Name, x.Stars.Guessed, x.Stars.Drawn, x.Stars.Favorites, r.Points.GetValueOrDefault(x.Seat.SeatId))).ToList());

    private static RelayPadView Pad(ParlorState s, RelayRound r, int number)
    {
        var pad = r.Pads[number];
        var allShown = r.Shown >= pad.Pages.Count;
        // The same words are right without a vote, so there's no need to wait for it.
        var right = allShown ? DoodleRelay.Guesses(pad).Where(g => DoodleRelay.IsTheSame(pad, g)).Select(g => g.Page).ToHashSet() : [];
        return new(number, r.Seats[number].SeatId, r.Seats[number].Name, pad.Phrase,
            pad.Pages.Take(r.Shown).Select((p, i) => new RelayPageView(p.SeatId, r.Seats.First(x => x.SeatId == p.SeatId).Name, p.Kind,
                p.Hidden ? null : p.Drawing, p.Hidden ? null : p.Text, p.Hidden, p.Hidden ? null : p.Right ?? (right.Contains(i) ? true : null))).ToList(),
            pad.Pages.Count, pad.Favorite,
            allShown && pad.Favorite is null ? DoodleRelay.CanBePicked(r, pad).ToList() : [],
            DoodleRelay.StillToVote(r, s));
    }

    private static List<RelayGuessView> ToJudge(ParlorState s, Guid seatId) =>
        s.Relay is { } r && DoodleRelay.StillToVote(r, s).Any(x => x.SeatId == seatId)
            ? DoodleRelay.ToJudge(r.Pads[r.OpenPad], seatId).Select(g => new RelayGuessView(g.Page, g.Drawing, g.Words)).ToList() : [];

    private static FlockView Flock(FlockRound r)
    {
        // What people said stays here until the question closes. The questions to come always do.
        var closed = r.Stage is FlockStage.Sorting or FlockStage.Counted;
        var biggest = r.Stage == FlockStage.Counted ? FlockTogether.Biggest(r) : new HashSet<int>();
        return new(r.Stage, r.Index, r.Questions.Count, r.Questions[r.Index], r.Deadline,
            r.Seats.Select(x => new FlockSeatView(x.SeatId, x.Name, r.IsOpen && FlockTogether.HasAnswered(r, x.SeatId), r.Feathers.GetValueOrDefault(x.SeatId),
                r.Duck == x.SeatId, r.IsOver ? r.Points.GetValueOrDefault(x.SeatId) : null)).ToList(),
            closed ? r.Answers.GroupBy(a => a.Flock).OrderByDescending(f => f.Count()).ThenBy(f => f.Key).Select(f => new FlockGroupView(f.Key,
                f.Any(a => a.Hidden) ? [] : f.Select(a => a.Text).DistinctBy(LooseText.Normalize).ToList(),
                f.Select(a => new FlockMemberView(a.SeatId, r.Seats.First(x => x.SeatId == a.SeatId).Name)).ToList(),
                Merged: f.Any(a => !LooseText.SameThing(a.Text, f.First().Text)), Hidden: f.Any(a => a.Hidden), Feather: biggest.Contains(f.Key))).ToList() : [],
            closed ? r.Seats.Where(x => !FlockTogether.HasAnswered(r, x.SeatId)).Select(x => x.Name).ToList() : [],
            r.Stage == FlockStage.Counted && FlockTogether.OddOneOut(r) is { } odd && odd == r.Duck ? odd : null);
    }

    private static FlockAnswerView? Answer(ParlorState s, Guid seatId)
    {
        if (s.Flock is not { IsOver: false } r || r.Seats.All(x => x.SeatId != seatId)) return null;
        var mine = r.Answers.FirstOrDefault(a => a.SeatId == seatId);
        return new(s.Round, r.Index, mine?.Text, CanAnswer: r.IsOpen && mine is null);
    }

    public static ParlorPlayerScreen Player(ParlorState s, Guid seatId, DateTimeOffset now, SeasonSoFar? season = null)
    {
        if (s.FindPlayer(seatId) is null) throw new GameRuleException("You're not at this party.");
        if (s.Rules is not null) s = s.WithoutRound();
        return new(s.Version, Stage(s, now, season), seatId, Task(s, seatId), Answer(s, seatId), Card(s, seatId), Part(s, seatId),
            ButlerPart(s, seatId), BlackjackTurn(s, seatId), PokerCards(s, seatId), ToJudge(s, seatId), Bell(s, seatId), WitPart(s, seatId), PartInTheHouse(s, seatId), PinchPart(s, seatId), BetweenPart(s, seatId),
            EightsHand(s, seatId), CheatHand(s, seatId), Seat(s, seatId),
            s.BetweenRounds && s.Vote is { Count: null } vote ? vote.Hearts.GetValueOrDefault(seatId) : null,
            season is not null && s.Phase == ParlorPhase.Finished ? Engine.Records.OwnBests(season.People, Awards.Evening(s.Notes), s.FindPlayer(seatId)!).Select(Record).ToList() : []);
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
