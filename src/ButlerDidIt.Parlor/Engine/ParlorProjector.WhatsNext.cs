namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    /// <summary>Who has voted, but not for what: what the first ones liked would decide for the others.</summary>
    private static VoteView Vote(ParlorState s, GameVote v)
    {
        var games = WhatsNext.Ballot(s).Select(g => new VoteGameView(g.Id, g.Title, g.Icon, v.Count?.GetValueOrDefault(g.Id)));
        return new(v.Number, (v.Count is null ? games : games.OrderByDescending(g => g.Id == v.Winner).ThenByDescending(g => g.Hearts)).ToList(),
            s.Players.Select(p => new VoterView(p.SeatId, p.Name, v.Hearts.ContainsKey(p.SeatId))).ToList(), v.Count is not null, v.Winner);
    }

    private static PlanView Plan(ParlorState s, EveningPlan plan) => new(plan.Minutes, plan.Games.Where(g => g.Round is null).Sum(g => g.Minutes),
        plan.Games.Select(g => new PlannedGameView(g.Id, g.GameId, Title(g.GameId), Icon(g.GameId), g.Minutes,
            g.Round is { } round ? s.Notes.Find(n => n.Round == round)?.Winners.Select(w => w.Name).ToList() ?? [] : null)).ToList());

    /// <summary>A record as the screens write it.</summary>
    public static RecordView Record(GroupRecord r) => new(r.Feat.Icon, r.Feat.Record!, r.Feat.Write(r.Value), r.Who, r.Before is { } was ? r.Feat.Write(was.Value) : null, r.Before?.Who, r.On);

    /// <summary>At a poker or blackjack night people come and go. Everybody's phone says what they can do about it, also of those who weren't dealt in.</summary>
    private static TableSeatView? Seat(ParlorState s, Guid seatId)
    {
        switch (s.Current)
        {
            case BlackjackRound { Night: not null, IsOver: false } r:
                var player = Engine.Blackjack.Find(r, seatId);
                return new(s.Round, CanSitDown: player is { Resting: true } || Engine.Blackjack.CanSitDown(r, seatId), null, CanStepAway: player is { Resting: false }, Coming: false, null);
            case PokerRound { Night: { } night, IsOver: false } r:
                var p = Engine.Poker.Find(r, seatId) is { Gone: false } here ? here : null;
                var back = p is not null && Engine.Poker.CanComeBack(r, p);
                return new(s.Round, CanSitDown: p is { Resting: true, OutIn: null } || Engine.Poker.CanArrive(r, seatId), back ? PokerNight.StartWith : null,
                    CanStepAway: p is { Resting: false, OutIn: null }, Coming: night.Arriving.Contains(seatId), p is not null && !back && !night.Arriving.Contains(seatId) ? Engine.Poker.Place(r, p) : null);
            default:
                return null;
        }
    }
}
