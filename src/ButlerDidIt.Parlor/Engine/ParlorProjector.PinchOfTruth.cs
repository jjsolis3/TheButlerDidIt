namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static PinchView Pinch(PinchRound r)
    {
        var told = r.Stage == PinchStage.Told;
        string NameOf(Guid seat) => r.Seats.FirstOrDefault(x => x.SeatId == seat)?.Name ?? "Someone who left";
        return new(r.Stage, r.Index, r.Questions.Count, r.Deadline, r.IsOver ? null : r.Now.Question,
            // Until it's told, an answer is only its words: not whose it is, and not that it's the truth or the house's.
            r.IsOver ? [] : r.Options.Select((o, i) => new PinchOptionView(i, o.Hidden && !(told && o.True) ? null : o.Text, o.Hidden,
                told ? o.True : null, told ? o.By.Select(NameOf).ToList() : [], told ? r.Seats.Where(x => r.Picks.TryGetValue(x.SeatId, out var pick) && pick == i).Select(x => x.Name).ToList() : [])).ToList(),
            told ? r.Now.Note : null,
            r.Seats.Select(x => new PinchSeatView(x.SeatId, x.Name,
                r.Stage == PinchStage.Writing ? r.Written.ContainsKey(x.SeatId) : r.Stage == PinchStage.Picking && r.Picks.ContainsKey(x.SeatId),
                r.Pinches.GetValueOrDefault(x.SeatId), r.IsOver ? r.Points.GetValueOrDefault(x.SeatId) : null)).ToList(),
            r.CutShort);
    }

    private static PinchPartView? PinchPart(ParlorState s, Guid seatId)
    {
        if (s.Pinch is not { IsOver: false } r || r.Seats.All(x => x.SeatId != seatId)) return null;
        var mine = r.Options.FindIndex(o => o.By.Contains(seatId));
        return new(s.Round, PinchOfTruth.CanWrite(r, seatId), r.Written.GetValueOrDefault(seatId), mine >= 0 ? mine : null,
            PinchOfTruth.CanPick(r, seatId), r.Picks.TryGetValue(seatId, out var pick) ? pick : null, ParlorEngine.CanGoOn(s));
    }
}
