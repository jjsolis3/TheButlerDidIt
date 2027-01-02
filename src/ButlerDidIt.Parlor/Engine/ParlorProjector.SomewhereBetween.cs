namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static BetweenView Between(BetweenRound r)
    {
        var turn = r.IsOver ? null : r.Now;
        var shown = r.Stage == BetweenStage.Shown;
        return new(r.Stage, r.Index, r.Turns.Count, r.Deadline,
            // Where the point is stays with whoever gave the clue until everyone has looked for it.
            turn is null ? null : new BetweenTurnView(turn.SeatId, r.Seats.FirstOrDefault(x => x.SeatId == turn.SeatId)?.Name ?? "Someone who left",
                turn.Scale.Left, turn.Scale.Right, turn.Hidden ? null : turn.Clue, turn.Hidden, shown ? turn.Point : null, shown ? turn.ForClue : null,
                // Nor does anybody see where the others are looking: they'd follow whoever is usually right.
                shown ? r.Seats.Where(x => turn.Markers.ContainsKey(x.SeatId))
                    .Select(x => new BetweenMarkerView(x.SeatId, x.Name, turn.Markers[x.SeatId], SomewhereBetween.MarksFor(turn.Point, turn.Markers[x.SeatId]))).ToList() : []),
            SomewhereBetween.Near,
            r.Seats.Select(x => new BetweenSeatView(x.SeatId, x.Name,
                r.Stage == BetweenStage.Writing ? !SomewhereBetween.ToWrite(r, x.SeatId).Any() : r.Stage == BetweenStage.Placing && turn!.Markers.ContainsKey(x.SeatId),
                r.Marks.GetValueOrDefault(x.SeatId), r.IsOver ? r.Points.GetValueOrDefault(x.SeatId) : null)).ToList(),
            r.Together ? SomewhereBetween.Best(r) : null, r.CutShort);
    }

    private static BetweenPartView? BetweenPart(ParlorState s, Guid seatId)
    {
        if (s.Between is not { IsOver: false } r || r.Seats.All(x => x.SeatId != seatId)) return null;
        return new(s.Round,
            r.Stage == BetweenStage.Writing ? SomewhereBetween.ToWrite(r, seatId).Select(i => new BetweenLineView(i, r.Turns[i].Scale.Left, r.Turns[i].Scale.Right, r.Turns[i].Point)).ToList() : [],
            r.Turns.Count(t => t.SeatId == seatId),
            r.Now is { } turn && turn.SeatId == seatId ? turn.Point : null,
            SomewhereBetween.CanPlace(r, seatId), r.Now?.Markers.TryGetValue(seatId, out var at) == true ? at : null, ParlorEngine.CanGoOn(s));
    }
}
