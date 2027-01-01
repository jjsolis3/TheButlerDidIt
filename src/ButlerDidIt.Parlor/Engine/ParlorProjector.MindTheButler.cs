namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static ButlerView Butler(ButlerRound r) => new(
        r.Stage, r.Together, r.Turn, r.Turns is { } turns && !r.IsOver ? turns - r.Turn : null, r.Up, r.Deadline,
        r.Sides.Select((side, i) => new ButlerSideView(side.Name, side.ClueGiver, side.Ready, MindTheButler.Left(r, i),
            side.Seats.Select(seat => new ButlerSeatView(seat, r.Seats.First(x => x.SeatId == seat).Name,
                r.Pointing.TryGetValue(seat, out var at) ? at : null, r.IsOver ? r.Points.GetValueOrDefault(seat) : null)).ToList())).ToList(),
        // What's behind a closed door is the whole game: it goes to the phones that may know, one by one (ButlerPart).
        r.Doors.Select(d => d.Open || r.IsOver ? new DoorView(d.Word, d.Open, d.Kind, d.Side) : new DoorView(d.Word, false, null, null)).ToList(),
        r.Clues.Select(c => new ButlerClueView(c.Turn, c.Side, c.Hidden ? null : c.Text, c.Count, c.Found, c.Hidden)).ToList(),
        r.Opened, MindTheButler.Needed(r), r.Outcome, r.Winner);

    private static ButlerPartView? ButlerPart(ParlorState s, Guid seatId)
    {
        if (s.Butler is not { IsOver: false } r || MindTheButler.RoleOf(r, seatId) is not { } role) return null;
        return new(s.Round, role, MindTheButler.IsAsked(r, seatId),
            MindTheButler.KnownTo(r, seatId).Select(i => new KnownDoorView(i, r.Doors[i].Kind, r.Doors[i].Side)).ToList(),
            CanOpen: r.Pointing.TryGetValue(seatId, out var at) && MindTheButler.CanOpen(r, seatId, at));
    }
}
