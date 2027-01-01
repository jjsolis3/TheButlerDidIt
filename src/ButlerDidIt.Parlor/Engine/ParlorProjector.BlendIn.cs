namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static BlendView Blend(BlendRound r)
    {
        string Name(Guid seat) => r.Seats.First(x => x.SeatId == seat).Name;
        return new(r.Stage, r.Turn, r.Deadline, r.Topic, r.Words,
            r.Seats.Select(x => new BlendSeatView(x.SeatId, x.Name, r.Stage == BlendStage.Voting && r.Votes.ContainsKey(x.SeatId))).ToList(),
            r.Clues.Select(c => new BlendClueView(c.Turn, c.SeatId, Name(c.SeatId), c.Hidden ? null : c.Text, c.Hidden)).ToList(),
            r.Speaker, r.Queue.Count,
            // While the impostor is guessing, everyone may know who they are. What the word is, they'd see on the TV.
            r.Stage is BlendStage.Guessing or BlendStage.Scores
                ? new(r.Impostor, Name(r.Impostor), r.Seats.Where(x => r.Votes.ContainsKey(x.SeatId)).Select(x => new BlendVoteView(x.Name, r.Votes[x.SeatId], Name(r.Votes[x.SeatId]))).ToList(),
                    r.Outcome, r.IsOver ? r.Secret : null, r.Guess, r.Points)
                : null);
    }

    /// <summary>What this player was told. The impostor gets the same card as everyone else, without the word.</summary>
    private static BlendCardView? Card(ParlorState s, Guid seatId)
    {
        if (s.Blend is not { IsOver: false } r || r.Seats.All(x => x.SeatId != seatId)) return null;
        var impostor = seatId == r.Impostor;
        var voted = r.Votes.TryGetValue(seatId, out var vote);
        return new(s.Round, r.Turn, impostor, impostor ? null : r.Secret, CanClue: r.Speaker == seatId, CanVote: r.Stage == BlendStage.Voting && !voted,
            CanGuess: impostor && r.Stage == BlendStage.Guessing, voted ? vote : null);
    }
}
