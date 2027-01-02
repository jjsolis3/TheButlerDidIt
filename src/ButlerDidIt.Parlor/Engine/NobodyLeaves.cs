using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Nobody Leaves This House (#178): a storm, a house full of guests, and one of them (two, from seven on) keeps taking the
/// silver and locking people in the cellar.
///
/// - Before the first night there's a briefing (#187): the TV says how it goes, and everyone has their card to read. It
///   ends when they all say they're ready.
/// - At night everyone taps a name, whatever their part, so nobody's tapping gives them away. The culprits' name is locked
///   in the cellar, unless it's also the housekeeper's. The inspector learns whether theirs is a culprit. The guests'
///   names are only their suspicions, and the TV says in the morning who was suspected most.
/// - On the first night only the silver goes: nobody is out of the game before there has been a word to say.
/// - By day they talk, and vote. Whoever has more votes than anyone else, and than "nobody", goes to the cellar. The TV
///   says what everyone who goes there was.
/// - The cellar still plays: those down there knock for whoever they suspect, and the TV shows it.
/// - The guests win when every culprit is in the cellar. The culprits win when they're as many as the others, or when the
///   storm is over and one of them is still free. So it always ends, however often the room can't agree.
/// - Points: 3 for every culprit if they win, a caught one too. Otherwise 2 for everyone else, and 1 more for a vote or a
///   knock that was right at the end.
/// </summary>
public static class NobodyLeaves
{
    private const int TwoCulpritsFrom = 7;

    /// <summary>How long each part lasts, or null without a clock. The first night is twice as long: for most people it's the first time they see the list.</summary>
    public static TimeSpan? TimeFor(Pace pace, HouseStage stage) => (pace, stage) switch
    {
        (Pace.NoClock, _) => null,
        (Pace.Quick, HouseStage.Briefing) => TimeSpan.FromSeconds(45),
        (Pace.Relaxed, HouseStage.Briefing) => TimeSpan.FromMinutes(3),
        (_, HouseStage.Briefing) => TimeSpan.FromSeconds(90),
        (Pace.Quick, HouseStage.Night) => TimeSpan.FromSeconds(20),
        (Pace.Quick, HouseStage.Day) => TimeSpan.FromSeconds(90),
        (Pace.Quick, _) => TimeSpan.FromSeconds(8),
        (Pace.Relaxed, HouseStage.Night) => TimeSpan.FromSeconds(60),
        (Pace.Relaxed, HouseStage.Day) => TimeSpan.FromMinutes(5),
        (Pace.Relaxed, _) => TimeSpan.FromSeconds(20),
        (_, HouseStage.Night) => TimeSpan.FromSeconds(30),
        (_, HouseStage.Day) => TimeSpan.FromSeconds(150),
        _ => TimeSpan.FromSeconds(12),
    };

    public static int CulpritsFor(int players) => players < TwoCulpritsFrom ? 1 : 2;

    /// <summary>
    /// How many nights the storm lasts: as many as it takes until the culprits have won, if nobody is ever kept safe and no
    /// vote is ever tied, and one more.
    /// </summary>
    public static int NightsFor(int players)
    {
        var (left, culprits, days) = (players, CulpritsFor(players), 0);
        while (left > 2 * culprits)
        {
            (left, days) = (left - 1, days + 1); // one by day…
            if (left > 2 * culprits) left--; // …and one by night
        }
        return days + 1;
    }

    /// <summary>
    /// At some tables the inspector only starts on the second night. Whether a table has an odd or an even number of people
    /// decides who gets the last vote, and that makes some of them much easier for the guests. This evens it out: see the
    /// test that plays a few hundred games at every size.
    /// </summary>
    public static bool InspectorStartsLate(int players) => players is 5 or 6 or 9 or 11 or 12;

    internal static HouseRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now)
    {
        var deck = decks.NobodyLeaves;
        var seats = s.ToDeal.Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
        var shuffled = rng.Pick(seats, seats.Count);
        var (culprits, nights) = (CulpritsFor(seats.Count), NightsFor(seats.Count));
        var house = ParlorEngine.Prompts(s, [], deck.Houses.Select(h => h.Name).ToList(), rng, 1)[0];
        return new HouseRound
        {
            Seats = seats,
            Parts = shuffled.Select((x, i) => (x.SeatId, Part: i < culprits ? HousePart.Culprit : i == culprits ? HousePart.Inspector : i == culprits + 1 ? HousePart.Housekeeper : HousePart.Guest))
                .ToDictionary(x => x.SeatId, x => x.Part),
            House = house, Why = deck.Houses.First(h => h.Name == house).Why,
            Loot = ParlorEngine.Prompts(s, s.Deck?.NobodyLeaves ?? [], deck.For(s.Rating), rng, nights),
            Nights = nights,
            Deadline = now + TimeFor(s.Pace, HouseStage.Briefing),
        };
    }

    // ------------------------------------------------------------------ before the first night

    public static bool StillReading(HouseRound r, Guid seat) => r.Stage == HouseStage.Briefing && r.Upstairs.Contains(seat) && !r.HaveRead.Contains(seat);

    internal static void Ready(HouseRound r, ParlorState s, HaveReadCard c)
    {
        r.HaveRead.Add(c.SeatId);
        BeginIfAllReady(r, s, c.Now);
    }

    private static void BeginIfAllReady(HouseRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Upstairs.All(r.HaveRead.Contains)) Begin(r, s, now);
    }

    private static void Begin(HouseRound r, ParlorState s, DateTimeOffset now) =>
        (r.Stage, r.Deadline) = (HouseStage.Night, now + TimeFor(s.Pace, HouseStage.Night) * 2);

    // ------------------------------------------------------------------ the night

    public static bool CanTap(HouseRound r, Guid seat) => r.Stage == HouseStage.Night && r.Upstairs.Contains(seat) && !r.Taps.ContainsKey(seat);

    /// <summary>The housekeeper doesn't sit with the same person two nights in a row.</summary>
    public static Guid? NotTonight(HouseRound r, Guid seat) => r.Parts[seat] == HousePart.Housekeeper ? r.LastKept : null;

    /// <summary>What this player taps tonight does nothing yet.</summary>
    public static bool IsPractice(HouseRound r, Guid seat) => r.Night == 1 && r.Parts[seat] switch
    {
        HousePart.Guest => false,
        HousePart.Inspector => InspectorStartsLate(r.Seats.Count),
        _ => true,
    };

    internal static void Tap(HouseRound r, ParlorState s, ParlorDecks decks, TapName c)
    {
        CheckUpstairs(r, c.SeatId, c.Target);
        // The same words for both, and nothing grayed out beforehand: the list looks alike on every phone.
        if (c.Target == NotTonight(r, c.SeatId) || r.Parts[c.SeatId] == HousePart.Culprit && r.Parts[c.Target] == HousePart.Culprit)
            throw new GameRuleException("Pick somebody else tonight.");
        r.Taps[c.SeatId] = c.Target;
        EndNightIfAllIn(r, s, decks, c.Now);
    }

    private static void CheckUpstairs(HouseRound r, Guid seat, Guid target)
    {
        if (target == seat) throw new GameRuleException("Pick somebody else.");
        if (!r.Upstairs.Contains(target)) throw new GameRuleException("Pick somebody who's still upstairs.");
    }

    private static void EndNightIfAllIn(HouseRound r, ParlorState s, ParlorDecks decks, DateTimeOffset now)
    {
        if (r.Upstairs.All(r.Taps.ContainsKey)) EndNight(r, s, decks, now);
    }

    private static void EndNight(HouseRound r, ParlorState s, ParlorDecks decks, DateTimeOffset now)
    {
        var rng = new SeededRandom(s.Seed + 7919L * s.Round + 104729L * r.Night);
        IEnumerable<Guid> TappedBy(HousePart part) => r.Upstairs.Where(x => r.Parts[x] == part && r.Taps.ContainsKey(x)).Select(x => r.Taps[x]).ToList();

        // Two culprits who can't agree: one of them gets their way.
        var wanted = TappedBy(HousePart.Culprit).ToList();
        Guid? target = r.Night > 1 && wanted.Count > 0 ? wanted[rng.Next(wanted.Count)] : null;
        var kept = TappedBy(HousePart.Housekeeper).Select(x => (Guid?)x).FirstOrDefault();
        var taken = target == kept ? null : target;
        if (target is { } safe && taken is null) r.Saved.Add(safe);
        r.LastKept = r.Night > 1 ? kept : null; // on the first night there was nothing to keep anyone from

        // Before anybody is taken: a guest who's locked up tonight still had their suspicions.
        var suspected = TappedBy(HousePart.Guest).GroupBy(x => x).ToList();
        var most = suspected.Where(g => g.Count() == suspected.Max(x => x.Count())).Select(g => g.Key).ToList();

        // An inspector who's locked up in the night never gets to the end of it.
        var inspector = r.Upstairs.FirstOrDefault(x => r.Parts[x] == HousePart.Inspector);
        if (inspector != default && inspector != taken && !IsPractice(r, inspector) && r.Taps.TryGetValue(inspector, out var looked))
            r.Findings.Add(new(r.Night, looked, r.Parts[looked] == HousePart.Culprit));

        var line = taken is { } who
            ? rng.Pick(decks.NobodyLeaves.Found, 1)[0].Replace("{name}", r.Seats.First(x => x.SeatId == who).Name)
            : r.Night == 1 ? "Everybody slept in their own bed. But nobody could get in or out, so it was one of you." : rng.Pick(decks.NobodyLeaves.Quiet, 1)[0];
        // Three names or more isn't a suspicion, it's a room that has no idea.
        r.News = new(line, taken, most.Count <= 2 ? r.Seats.Select(x => x.SeatId).Where(most.Contains).ToList() : []);
        if (taken is { } gone) r.Cellar.Add(gone);
        r.Taps.Clear();
        if (Ending(r) is { } end) Finish(r, s, end);
        else (r.Stage, r.Deadline) = (HouseStage.Day, now + TimeFor(s.Pace, HouseStage.Day));
    }

    // ------------------------------------------------------------------ the day

    public static bool CanVote(HouseRound r, Guid seat) => r.Stage == HouseStage.Day && r.Upstairs.Contains(seat) && !r.Votes.ContainsKey(seat);

    public static bool CanKnock(HouseRound r, Guid seat) => r.Stage == HouseStage.Day && r.Cellar.Contains(seat);

    internal static void Vote(HouseRound r, ParlorState s, VoteToCellar c)
    {
        if (c.Target is { } target) CheckUpstairs(r, c.SeatId, target);
        r.Votes[c.SeatId] = c.Target;
        EndDayIfAllIn(r, s, c.Now);
    }

    /// <summary>They can change their mind for as long as the others are talking.</summary>
    internal static void Knock(HouseRound r, KnockFor c)
    {
        CheckUpstairs(r, c.SeatId, c.Target);
        r.Knocks[c.SeatId] = c.Target;
    }

    private static void EndDayIfAllIn(HouseRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Upstairs.All(r.Votes.ContainsKey)) EndDay(r, s, now);
    }

    private static void EndDay(HouseRound r, ParlorState s, DateTimeOffset now)
    {
        // "Nobody" is counted like a name. When it wins, or when it's a tie, nobody goes.
        var counts = r.Votes.Values.GroupBy(v => v).Select(g => (For: g.Key, Votes: g.Count())).OrderByDescending(x => x.Votes).ToList();
        r.Sent = counts.Count(x => x.Votes == counts[0].Votes) == 1 ? counts[0].For : null;
        if (r.Sent is { } sent) r.Cellar.Add(sent);
        foreach (var (voter, suspect) in r.Votes) // culprits know who did it
            if (suspect is { } who && r.Parts[who] == HousePart.Culprit && r.Parts[voter] != HousePart.Culprit) s.Tally.Add(Feats.Accused, voter);
        (r.Stage, r.Deadline) = (HouseStage.Verdict, now + TimeFor(s.Pace, HouseStage.Verdict));
    }

    /// <summary>After the briefing, the first night. After the verdict, the next one, or the end.</summary>
    internal static void Next(HouseRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Stage == HouseStage.Briefing) Begin(r, s, now);
        else if (Ending(r) is { } end) Finish(r, s, end);
        else if (r.Night >= r.Nights) Finish(r, s, HouseOutcome.GotAway); // the storm is over
        else
        {
            r.Votes.Clear();
            r.Knocks.Clear();
            (r.Stage, r.Night, r.Sent, r.News) = (HouseStage.Night, r.Night + 1, null, null);
            r.Deadline = now + TimeFor(s.Pace, HouseStage.Night);
        }
    }

    /// <summary>How it ends, if who's upstairs has decided it. When the culprits are as many as the others, no vote can go against them any more.</summary>
    private static HouseOutcome? Ending(HouseRound r)
    {
        var free = r.Upstairs.Count(x => r.Parts[x] == HousePart.Culprit);
        return free == 0 ? HouseOutcome.Caught : free * 2 >= r.Upstairs.Count() ? HouseOutcome.GotAway : null;
    }

    // ------------------------------------------------------------------ the end

    private static void Finish(HouseRound r, ParlorState s, HouseOutcome outcome)
    {
        (r.Stage, r.Deadline, r.Outcome) = (HouseStage.Scores, null, outcome);
        if (outcome == HouseOutcome.CalledOff) return;
        foreach (var (seat, _) in r.Seats)
        {
            var culprit = r.Parts[seat] == HousePart.Culprit;
            var right = r.Votes.GetValueOrDefault(seat) is { } vote && vote == r.Sent || r.Knocks.TryGetValue(seat, out var knock) && knock == r.Sent;
            var points = outcome == HouseOutcome.GotAway ? culprit ? 3 : 0 : culprit ? 0 : right ? 3 : 2;
            if (points == 0 || s.FindPlaying(seat) is not { } player) continue;
            r.Points[seat] = points;
            player.Score += points;
        }
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    internal static void TimeIsUp(HouseRound r, ParlorState s, ParlorDecks decks, DateTimeOffset now)
    {
        if (r.Stage == HouseStage.Night) EndNight(r, s, decks, now);
        else if (r.Stage == HouseStage.Day) EndDay(r, s, now);
        else Next(r, s, now);
    }

    /// <summary>Somebody left the party, so they're out of the house: as if they had gone to the cellar, part and all.</summary>
    internal static void SomeoneLeft(HouseRound r, ParlorState s, ParlorDecks decks, Guid seat, DateTimeOffset now)
    {
        if (r.IsOver || r.Seats.All(x => x.SeatId != seat)) return;
        r.Knocks.Remove(seat);
        if (r.Cellar.Contains(seat)) return;
        var decided = Ending(r); // by the vote that's on the TV right now
        r.Cellar.Add(seat);
        r.Taps.Remove(seat);
        r.Votes.Remove(seat);
        // (Nobody can look into the room of someone who has gone, or vote for them.)
        foreach (var (who, _) in r.Taps.Where(t => t.Value == seat).ToList()) r.Taps.Remove(who);
        foreach (var (who, _) in r.Votes.Where(v => v.Value == seat).ToList()) r.Votes.Remove(who);
        foreach (var (who, _) in r.Knocks.Where(k => k.Value == seat).ToList()) r.Knocks.Remove(who);
        if (decided is { } end) Finish(r, s, end);
        else if (Ending(r) is not null) Finish(r, s, HouseOutcome.CalledOff);
        else if (r.Stage == HouseStage.Briefing) BeginIfAllReady(r, s, now);
        else if (r.Stage == HouseStage.Night) EndNightIfAllIn(r, s, decks, now);
        else if (r.Stage == HouseStage.Day) EndDayIfAllIn(r, s, now);
    }
}
