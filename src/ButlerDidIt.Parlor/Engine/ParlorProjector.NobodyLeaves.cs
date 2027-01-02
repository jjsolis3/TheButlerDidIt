namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static HouseView House(HouseRound r)
    {
        string NameOf(Guid seat) => r.Seats.First(x => x.SeatId == seat).Name;
        var verdict = r.Stage == HouseStage.Verdict;
        // Only as far as it has got: what goes missing tomorrow isn't missed yet.
        var loot = r.Loot.Take(r.Stage is HouseStage.Briefing or HouseStage.Night ? r.Night - 1 : r.Night).ToList();
        return new(r.Stage, r.House, r.Why, r.Night, r.Nights, r.Deadline, loot,
            r.Seats.Count(x => r.Parts[x.SeatId] == HousePart.Culprit),
            // How many have tapped, and never who: somebody who thinks longer than the others has more to think about.
            r.Stage == HouseStage.Night ? r.Taps.Count : 0, r.Upstairs.Count(),
            r.News is not { } news || r.Stage == HouseStage.Night ? null
                : new(news.Line, news.Taken is { } taken ? NameOf(taken) : null, news.Taken is { } t ? r.Parts[t] : null, news.Suspects.Select(NameOf).ToList()),
            r.Seats.Select(x =>
            {
                var down = r.Cellar.Contains(x.SeatId);
                return new HouseSeatView(x.SeatId, x.Name, down || r.IsOver ? r.Parts[x.SeatId] : null, down,
                    Ready: r.Stage == HouseStage.Briefing && r.HaveRead.Contains(x.SeatId),
                    Voted: r.Stage == HouseStage.Day && r.Votes.ContainsKey(x.SeatId),
                    Vote: verdict && r.Votes.TryGetValue(x.SeatId, out var vote) ? vote is { } v ? NameOf(v) : "nobody" : null,
                    Knock: r.Stage is HouseStage.Day or HouseStage.Verdict && r.Knocks.TryGetValue(x.SeatId, out var knock) ? NameOf(knock) : null,
                    r.IsOver ? r.Points.GetValueOrDefault(x.SeatId) : null);
            }).ToList(),
            verdict && r.Sent is { } sent ? new(NameOf(sent), r.Parts[sent]) : null, r.Outcome);
    }

    private static HousePartView? PartInTheHouse(ParlorState s, Guid seatId)
    {
        if (s.House is not { IsOver: false } r || r.Seats.All(x => x.SeatId != seatId)) return null;
        string NameOf(Guid seat) => r.Seats.First(x => x.SeatId == seat).Name;
        var part = r.Parts[seatId];
        return new(s.Round, r.Night, part, NobodyLeaves.IsPractice(r, seatId),
            part == HousePart.Culprit ? r.Culprits.Where(x => x != seatId).Select(NameOf).ToList() : [],
            part == HousePart.Inspector ? r.Findings.Select(f => new HouseFindingView(f.Night, NameOf(f.SeatId), f.Culprit)).ToList() : [],
            part == HousePart.Housekeeper ? r.Saved.Select(NameOf).ToList() : [],
            NobodyLeaves.StillReading(r, seatId), NobodyLeaves.CanTap(r, seatId), r.Stage == HouseStage.Night && r.Taps.TryGetValue(seatId, out var tap) ? tap : null, NobodyLeaves.NotTonight(r, seatId),
            NobodyLeaves.CanVote(r, seatId), NobodyLeaves.CanKnock(r, seatId), r.Knocks.TryGetValue(seatId, out var knock) ? knock : null,
            ParlorEngine.CanGoOn(s));
    }
}
