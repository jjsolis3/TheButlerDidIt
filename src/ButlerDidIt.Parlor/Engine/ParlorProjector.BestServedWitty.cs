namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static WitView Wit(WitRound r)
    {
        var course = r.IsOver ? null : r.Now;
        var counted = r.Stage == WitStage.Counted;
        return new(r.Stage, r.Index, r.Courses.Count, r.Deadline, course?.Prompt,
            // Who wrote which comes with the count. Until then nobody is told, and the others can only guess.
            course?.Answers.Select((a, i) => new WitAnswerView(i, a.Hidden ? null : a.Text, a.Hidden, Blank: counted && a.Text is null,
                counted ? r.Seats.FirstOrDefault(x => x.SeatId == a.SeatId)?.Name ?? "Someone who left" : null, counted ? a.Laughs : null))
                .Where(a => counted || a.Hidden || a.Text is not null).ToList() ?? [],
            course?.Uncontested ?? false,
            // How many, and never who: everyone who's left out of that list would be one of the two who wrote them.
            r.Stage == WitStage.Voting ? course!.Votes.Count : 0, r.Stage == WitStage.Voting ? BestServedWitty.Voters(r).Count() : 0,
            r.Seats.Select(x => new WitSeatView(x.SeatId, x.Name, r.Stage == WitStage.Writing && !BestServedWitty.ToWrite(r, x.SeatId).Any(),
                r.Laughs.GetValueOrDefault(x.SeatId), r.IsOver ? r.Points.GetValueOrDefault(x.SeatId) : null)).ToList(),
            r.CutShort);
    }

    private static WitPartView? WitPart(ParlorState s, Guid seatId)
    {
        if (s.Wit is not { IsOver: false } r || r.Seats.All(x => x.SeatId != seatId)) return null;
        var mine = r.Now?.Answers.FindIndex(a => a.SeatId == seatId && a.Text is not null) ?? -1;
        return new(s.Round,
            r.Stage == WitStage.Writing ? BestServedWitty.ToWrite(r, seatId).Select(i => new WitPromptView(i, r.Courses[i].Prompt)).ToList() : [],
            r.Courses.Count(c => c.Answers.Any(a => a.SeatId == seatId)),
            mine >= 0 ? mine : null, BestServedWitty.CanVote(r, seatId), r.Now is { } now && now.Votes.TryGetValue(seatId, out var vote) ? vote : null,
            ParlorEngine.CanGoOn(s));
    }
}
