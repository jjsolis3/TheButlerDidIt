namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static RingView Ring(ParlorState s, RingRound r)
    {
        string NameOf(Guid seat) => r.Seats.FirstOrDefault(x => x.SeatId == seat)?.Name ?? "Someone who left";
        var q = r.IsOver ? null : r.Now;
        // Somebody rang: what wasn't up yet stays out of every screen until their try is over.
        var cut = q is not null && r.Stage == RingStage.Answering && r.Heard < q.Words;
        var told = r.Stage == RingStage.Told;
        return new(r.Stage, r.Index, r.Questions.Count,
            cut ? string.Join(' ', q!.Text.Split(' ').Take(r.Heard)) : q?.Text, cut,
            r.Stage == RingStage.Asking && r.Tries.Count == 0 ? r.AskedAt : null, (int)RingForService.PerWord.TotalMilliseconds,
            r.Deadline, r.RangBy, r.RangBy is { } by ? NameOf(by) : null,
            q is null ? [] : r.Tries.Select(t => new RingTryView(NameOf(t.SeatId), t.Choice is { } i ? q.Answers[i] : null)).ToList(),
            told ? q!.Answers[q.Right] : null, told ? q!.Note : null, told ? r.GotBy : null, told && r.GotBy is { } got ? NameOf(got) : null,
            r.Seats.Select(x => new RingSeatView(x.SeatId, x.Name, r.Tips.GetValueOrDefault(x.SeatId), Out: r.Stage is RingStage.Asking or RingStage.Answering && RingForService.IsOut(r, x.SeatId),
                r.IsOver ? r.Points.GetValueOrDefault(x.SeatId) : null)).ToList(),
            r.CutShort);
    }

    private static RingBellView? Bell(ParlorState s, Guid seatId)
    {
        if (s.Ring is not { IsOver: false } r || r.Seats.All(x => x.SeatId != seatId)) return null;
        // In the order they were shuffled into, and with nothing about them that says which is right.
        var choices = r.RangBy == seatId ? RingForService.Left(r).Select(i => new RingChoiceView(i, r.Now!.Answers[i])).ToList() : [];
        return new(s.Round, r.Index, r.Tries.Count, RingForService.CanRing(r, seatId), choices, RingForService.CanGoOn(r, s));
    }
}
