using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Blend In (#158): everyone knows the secret word but one, who has to sound as if they do.
///
/// - Everyone gives a one-word clue in turn: vague enough not to hand the impostor the word, sharp enough to show they
///   know it. With five players or fewer they go round twice, or there'd be too little to go on.
/// - Then everyone votes at once. The impostor is caught when more people voted for them than for anyone else: when the
///   vote is tied, the room couldn't agree, and they get away.
/// - Points: 1 for voting for the impostor. An impostor who gets away takes 3; one who's caught but names the word, 2.
///   When they can't, everyone else takes 1 more.
///
/// Anyone may be the impostor, the first to speak included. It's harder for them, but a rule against it would tell the
/// room that the first speaker is safe.
/// </summary>
public static class BlendIn
{
    public const int MaxClue = 24;
    public const int TwiceRoundUpTo = 5;

    /// <summary>How long each part lasts, or null without a clock.</summary>
    public static TimeSpan? TimeFor(Pace pace, BlendStage stage) => (pace, stage) switch
    {
        (Pace.NoClock, _) or (_, BlendStage.Scores) => null,
        (Pace.Quick, BlendStage.Voting) => TimeSpan.FromSeconds(60),
        (Pace.Quick, _) => TimeSpan.FromSeconds(20),
        (Pace.Relaxed, BlendStage.Voting) => TimeSpan.FromMinutes(4),
        (Pace.Relaxed, _) => TimeSpan.FromSeconds(75),
        (_, BlendStage.Voting) => TimeSpan.FromMinutes(2), // talking it over is half the fun
        _ => TimeSpan.FromSeconds(40),
    };

    internal static BlendRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now)
    {
        var (own, ours) = (s.Deck?.BlendIn ?? [], decks.BlendIn.For(s.Rating));
        var topic = ParlorEngine.Prompts(s, own.Select(b => b.Topic).ToList(), ours.Select(b => b.Topic).ToList(), rng, 1)[0];
        var words = rng.Pick(own.Concat(ours).First(b => b.Topic == topic).Words, TopicDeck.WordsPerTopic);
        var seats = rng.Pick(s.Players, s.Players.Count).Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
        var order = seats.Select(x => x.SeatId).ToList();
        return new BlendRound
        {
            Seats = seats, Topic = topic, Words = words,
            Secret = words[rng.Next(words.Count)],
            Impostor = order[rng.Next(order.Count)],
            Queue = seats.Count <= TwiceRoundUpTo ? [.. order, .. order] : order,
            Deadline = now + TimeFor(s.Pace, BlendStage.Clues),
        };
    }

    // ------------------------------------------------------------------ clues

    internal static void Give(BlendRound r, ParlorState s, GiveClue c)
    {
        var text = c.Text?.Trim() ?? "";
        if (LooseText.Normalize(text).Length == 0)
        {
            if (r.Deadline <= c.Now) return; // the time ran out on an empty phone: the tick moves on
            throw new GameRuleException("Write a word first.");
        }
        // None of these may depend on the secret or on who's asking, or trying words would give something away.
        if (text.Any(char.IsWhiteSpace)) throw new GameRuleException("Just one word!");
        if (text.Length > MaxClue) throw new GameRuleException($"Keep it under {MaxClue} characters.");
        if (r.Words.Any(w => IsOn(w, text))) throw new GameRuleException("That's on the board. Say something about it instead.");
        if (r.Clues.Any(x => x.Text is { } said && LooseText.SameThing(said, text))) throw new GameRuleException("Someone already said that.");
        NextClue(r, s, text, c.Now);
    }

    /// <summary>"Ice cream" is on the board, and so are "ice" and "cream".</summary>
    private static bool IsOn(string word, string clue) =>
        LooseText.SameThing(word, clue) || word.Split(' ', '-').Any(part => part.Length > 2 && LooseText.SameThing(part, clue));

    private static void NextClue(BlendRound r, ParlorState s, string? text, DateTimeOffset now)
    {
        r.Clues.Add(new BlendClue { Turn = r.Turn, SeatId = r.Queue[0], Text = text });
        r.Queue.RemoveAt(0);
        NextTurn(r, s, now);
    }

    private static void NextTurn(BlendRound r, ParlorState s, DateTimeOffset now)
    {
        r.Turn++;
        if (r.Queue.Count == 0) r.Stage = BlendStage.Voting;
        r.Deadline = now + TimeFor(s.Pace, r.Stage);
    }

    internal static void Hide(BlendRound r, HideClue c) =>
        (r.Clues.FirstOrDefault(x => x.Turn == c.Turn) ?? throw new GameRuleException("There's no such clue.")).Hidden = c.Hidden;

    // ------------------------------------------------------------------ the vote

    internal static void Vote(BlendRound r, ParlorState s, CastVote c)
    {
        if (r.Seats.All(x => x.SeatId != c.SeatId)) throw new GameRuleException("You're in from the next round.");
        if (c.For == c.SeatId) throw new GameRuleException("You can't vote for yourself.");
        if (r.Seats.All(x => x.SeatId != c.For)) throw new GameRuleException("Pick someone who's playing.");
        r.Votes[c.SeatId] = c.For;
        CloseIfAllIn(r, s, c.Now);
    }

    private static void CloseIfAllIn(BlendRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Seats.All(x => r.Votes.ContainsKey(x.SeatId))) CloseVote(r, s, now);
    }

    private static void CloseVote(BlendRound r, ParlorState s, DateTimeOffset now)
    {
        if (!IsCaught(r)) { Finish(r, s, BlendOutcome.GotAway); return; }
        r.Stage = BlendStage.Guessing;
        r.Deadline = now + TimeFor(s.Pace, BlendStage.Guessing);
    }

    /// <summary>More people voted for them than for anyone else.</summary>
    public static bool IsCaught(BlendRound r)
    {
        var counts = r.Votes.Values.GroupBy(v => v).ToDictionary(g => g.Key, g => g.Count());
        return counts.TryGetValue(r.Impostor, out var mine) && counts.All(x => x.Key == r.Impostor || x.Value < mine);
    }

    // ------------------------------------------------------------------ the last guess, and the points

    internal static void TakeGuess(BlendRound r, ParlorState s, GuessWord c)
    {
        if (!r.Words.Contains(c.Word)) throw new GameRuleException("Pick a word from the board.");
        r.Guess = c.Word;
        Finish(r, s, c.Word == r.Secret ? BlendOutcome.NamedIt : BlendOutcome.Caught);
    }

    private static void Finish(BlendRound r, ParlorState s, BlendOutcome outcome)
    {
        r.Stage = BlendStage.Scores;
        r.Deadline = null;
        r.Outcome = outcome;
        if (outcome == BlendOutcome.CalledOff) return;
        foreach (var (seat, _) in r.Seats)
        {
            var points = seat == r.Impostor
                ? outcome switch { BlendOutcome.GotAway => 3, BlendOutcome.NamedIt => 2, _ => 0 }
                : (r.Votes.TryGetValue(seat, out var vote) && vote == r.Impostor ? 1 : 0) + (outcome == BlendOutcome.Caught ? 1 : 0);
            if (points == 0 || s.FindPlayer(seat) is not { } player) continue;
            r.Points[seat] = points;
            player.Score += points;
        }
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    internal static void TimeIsUp(BlendRound r, ParlorState s, DateTimeOffset now)
    {
        switch (r.Stage)
        {
            case BlendStage.Clues: NextClue(r, s, null, now); break;
            case BlendStage.Voting: CloseVote(r, s, now); break;
            case BlendStage.Guessing: Finish(r, s, BlendOutcome.Caught); break;
        }
    }

    internal static void SomeoneLeft(BlendRound r, ParlorState s, Guid seat, DateTimeOffset now)
    {
        if (r.IsOver || r.Seats.All(x => x.SeatId != seat)) return;
        if (r.Stage == BlendStage.Guessing)
        {
            if (seat == r.Impostor) Finish(r, s, BlendOutcome.Caught);
            return; // the vote is done, so the others' votes stand
        }
        // Without an impostor there's no game, and two people can't outvote each other.
        if (seat == r.Impostor || r.Seats.Count <= ParlorGames.BlendIn.MinPlayers) { Finish(r, s, BlendOutcome.CalledOff); return; }

        var speaking = r.Speaker == seat;
        r.Seats.RemoveAll(x => x.SeatId == seat);
        r.Clues.RemoveAll(x => x.SeatId == seat);
        r.Queue.RemoveAll(x => x == seat);
        r.Votes.Remove(seat);
        foreach (var (voter, _) in r.Votes.Where(v => v.Value == seat).ToList()) r.Votes.Remove(voter); // they can vote again
        if (speaking) NextTurn(r, s, now);
        else if (r.Stage == BlendStage.Voting) CloseIfAllIn(r, s, now);
    }
}
