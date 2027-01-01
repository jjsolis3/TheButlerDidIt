namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static SlipView Slip(SlipRound r)
    {
        SlipPersonView? Person(Guid? seat) => r.Seats.FirstOrDefault(x => x.SeatId == seat) is { } x ? new(x.SeatId, x.Name) : null;
        return new(r.Stage, r.Turn, r.Turns.Count, r.Cards.Count, r.Deadline, r.Left is { } left ? (int)Math.Ceiling(left.TotalSeconds) : null,
            r.IsOver ? null : r.Now?.Rule, r.IsOver ? null : Person(r.Now?.Describer), Person(r.BuzzedBy),
            r.Sides.Select(x => new SlipSideView(x.Name, Team: r.Sides.Count == 2, x.Points,
                x.Seats.Select(seat => new SlipSeatView(seat, r.Seats.First(y => y.SeatId == seat).Name, r.IsOver ? null : SlipUp.RoleOf(r, seat),
                    r.IsOver ? r.Points.GetValueOrDefault(seat) : null)).ToList())).ToList(),
            // The one being described has no result yet, and that's what keeps it off the TV.
            r.Cards.Where(c => c.Result is not null).Select(c => new SlipCardView(c.Phrase, c.Result!.Value)).ToList(),
            Person(r.CardsBy)?.Name, r.CutShort);
    }

    private static SlipPartView? Part(ParlorState s, Guid seatId)
    {
        if (s.Slip is not { IsOver: false } r || SlipUp.RoleOf(r, seatId) is not { } role) return null;
        return new(s.Round, role, role == SlipRole.Guesser ? null : r.Open?.Phrase, SlipUp.SkipsLeft(r));
    }
}
