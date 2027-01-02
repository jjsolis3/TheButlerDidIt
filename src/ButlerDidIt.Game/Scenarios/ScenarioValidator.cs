using System.Text.RegularExpressions;

namespace ButlerDidIt.Game.Scenarios;

/// <summary>
/// Checks that a mystery is internally consistent and fair to solve.
///
/// A broken reference (a clue addressed to a character who doesn't exist) would
/// crash or confuse a live party, so every scenario is validated when it is
/// loaded. In milestone 2 the AI generator runs the same checks and retries
/// until they pass, which is why this lives in the Game project and not the API.
/// </summary>
public static class ScenarioValidator
{
    /// <summary>How many genuine (non-red-herring) clues must point at the murderer.</summary>
    public const int MinCluesAgainstMurderer = 3;

    public static IReadOnlyList<string> Validate(Scenario s)
    {
        var errors = new List<string>();
        void Check(bool ok, string message)
        {
            if (!ok) errors.Add(message);
        }

        var characterIds = s.Characters.Select(c => c.Id).ToHashSet();
        var actIds = s.Acts.Select(a => a.Id).ToHashSet();

        Check(s.Characters.Count >= 2, "A mystery needs at least two characters.");
        Check(s.Acts.Count >= 1, "A mystery needs at least one act.");
        Check(s.MinPlayers >= 1 && s.MinPlayers <= s.MaxPlayers, "MinPlayers must be between 1 and MaxPlayers.");
        Check(s.MaxPlayers <= s.Characters.Count, "MaxPlayers cannot exceed the number of characters.");

        CheckUnique(s.Characters.Select(c => c.Id), "character", errors);
        CheckUnique(s.Clues.Select(c => c.Id), "clue", errors);
        CheckUnique(s.Acts.Select(a => a.Id), "act", errors);
        CheckUnique(s.Accusation.Motives.Select(o => o.Id), "motive", errors);
        CheckUnique(s.Accusation.Methods.Select(o => o.Id), "method", errors);
        CheckUnique(s.Characters.SelectMany(c => c.Private.Secrets).Select(x => x.Id), "secret", errors);

        // The solution must reference real things, and the murderer must always be
        // present at the party (as a player or an NPC), otherwise it is unsolvable.
        var murderer = s.FindCharacter(s.Solution.MurdererId);
        Check(murderer is not null, $"Solution murderer '{s.Solution.MurdererId}' is not a character.");
        Check(murderer?.Required ?? true, "The murderer must be a required character so they are always at the party.");
        Check(murderer?.KillerEligible ?? true, $"'{s.Solution.MurdererId}' is marked as never the killer (killerEligible: false).");
        Check(s.Accusation.Motives.Any(o => o.Id == s.Solution.MotiveId), $"Solution motive '{s.Solution.MotiveId}' is not an accusation option.");
        Check(s.Accusation.Methods.Any(o => o.Id == s.Solution.MethodId), $"Solution method '{s.Solution.MethodId}' is not an accusation option.");
        Check(s.Accusation.Motives.Count >= 2, "Offer at least two motives to choose from.");
        Check(s.Accusation.Methods.Count >= 2, "Offer at least two methods to choose from.");
        Check(s.Solution.Explanation.Count > 0, "The solution needs an explanation for the reveal.");

        foreach (var c in s.Characters)
        {
            Check(!string.IsNullOrWhiteSpace(c.PublicBio), $"Character '{c.Id}' needs a public bio.");
            Check(!string.IsNullOrWhiteSpace(c.Private.Alibi), $"Character '{c.Id}' needs an alibi.");
            foreach (var secret in c.Private.Secrets)
            {
                Check(secret.UnlockAct >= 0 && secret.UnlockAct <= s.Acts.Count,
                    $"Secret '{secret.Id}' unlocks in act {secret.UnlockAct}, which does not exist.");
            }
            foreach (var actId in c.Private.Lines.Keys)
            {
                Check(actIds.Contains(actId), $"Character '{c.Id}' has lines for unknown act '{actId}'.");
            }
            errors.AddRange(GoalProblems(s, c));
        }

        foreach (var clue in s.Clues)
        {
            Check(clue.Act >= 1 && clue.Act <= s.Acts.Count, $"Clue '{clue.Id}' is in act {clue.Act}, which does not exist.");
            foreach (var target in clue.PointsTo)
            {
                Check(characterIds.Contains(target), $"Clue '{clue.Id}' points to unknown character '{target}'.");
            }
            if (clue.Visibility == ClueVisibility.Private)
            {
                Check(clue.Recipient is not null && characterIds.Contains(clue.Recipient),
                    $"Private clue '{clue.Id}' needs a valid recipient.");
            }
            if (clue.Puzzle is not null)
            {
                Check(clue.Puzzle.Answers.Count > 0, $"Puzzle on clue '{clue.Id}' needs at least one answer.");
            }
        }

        var allCues = s.Prologue.Concat(s.Finale).Concat(s.Acts.SelectMany(a => a.Cues));
        foreach (var cue in allCues.Where(c => c.Type == CueType.Line))
        {
            Check(cue.Speaker is not null && characterIds.Contains(cue.Speaker),
                $"A line cue has unknown speaker '{cue.Speaker}'.");
        }

        // Fairness: players must be able to deduce the answer from the clues.
        var cluesAgainstMurderer = s.Clues.Count(c => !c.RedHerring && c.PointsTo.Contains(s.Solution.MurdererId));
        Check(cluesAgainstMurderer >= MinCluesAgainstMurderer,
            $"Only {cluesAgainstMurderer} genuine clue(s) point to the murderer; at least {MinCluesAgainstMurderer} are needed.");

        // Solvable by the room, not just on paper: a private clue's holder may keep it to themselves
        // (the murderer certainly will), so enough of the evidence must be seen by everyone.
        var publicAgainstMurderer = s.Clues.Count(c => !c.RedHerring && c.Visibility == ClueVisibility.Public && c.PointsTo.Contains(s.Solution.MurdererId));
        Check(publicAgainstMurderer >= MinCluesAgainstMurderer,
            $"Only {publicAgainstMurderer} genuine public clue(s) point to the murderer; at least {MinCluesAgainstMurderer} must be public, " +
            "because a private clue's holder may never share it.");

        // Suspense: the murderer must not be the only suspect clues point at.
        var otherSuspects = s.Clues.SelectMany(c => c.PointsTo).Where(id => id != s.Solution.MurdererId).Distinct().Count();
        Check(otherSuspects >= 2, "Clues should cast suspicion on at least two innocent characters.");

        // Family mysteries promise no alcohol. Checked here, not just in tests, so text
        // written by the AI or in the editor is held to the same promise as ours.
        if (s.ContentRating == ContentRating.Family)
        {
            foreach (var word in AlcoholWordsIn(s))
                errors.Add($"Family mysteries can't mention alcohol, but this one says \"{word}\". Use cocoa, lemonade or juice instead.");
        }

        return errors;
    }

    /// <summary>A goal the game decides has to be one it can decide: about somebody who exists, and for the right person.</summary>
    private static IEnumerable<string> GoalProblems(Scenario s, Character c)
    {
        // A killer who doesn't know it looks for the killer like everybody else, and must not be told otherwise by a goal.
        var knowsTheyDidIt = s.MurdererKnows && c.Id == s.Solution.MurdererId;
        foreach (var goal in c.Private.Objectives)
        {
            var which = $"A goal of '{c.Id}' (\"{goal.Text}\")";
            if (string.IsNullOrWhiteSpace(goal.Text)) yield return $"Character '{c.Id}' has an empty goal.";
            switch (goal.Check)
            {
                case GoalCheck.NamesKiller when knowsTheyDidIt:
                    yield return $"{which} is to name the killer, but they are the killer.";
                    break;
                case GoalCheck.NotCaught when !knowsTheyDidIt:
                    yield return $"{which} is not to be caught, but they aren't the killer, or don't know it.";
                    break;
                case GoalCheck.KeepsSecret or GoalCheck.Accused or GoalCheck.NotAccused when goal.About.Count == 0:
                    yield return $"{which} doesn't say what it's about.";
                    break;
                case GoalCheck.KeepsSecret:
                    foreach (var id in goal.About.Where(id => c.Private.Secrets.All(x => x.Id != id)))
                        yield return $"{which} is about the secret '{id}', which isn't one of theirs.";
                    break;
                case GoalCheck.Accused or GoalCheck.NotAccused:
                    foreach (var id in goal.About.Where(id => s.FindCharacter(id) is null))
                        yield return $"{which} is about '{id}', who isn't a character.";
                    break;
            }
        }
    }

    /// <summary>
    /// For stories an AI wrote: a goal whose check names a secret or a character that doesn't exist goes to the table's vote
    /// instead. The goal itself is fine, and it isn't worth writing the whole mystery again for. A goal that makes no sense
    /// for its character (an innocent who mustn't be caught) is left for <see cref="Validate"/> to send back.
    /// </summary>
    public static void RepairGoals(Scenario s)
    {
        foreach (var c in s.Characters)
        {
            for (var i = 0; i < c.Private.Objectives.Count; i++)
            {
                var goal = c.Private.Objectives[i];
                var known = goal.Check == GoalCheck.KeepsSecret ? c.Private.Secrets.Select(x => x.Id) : s.Characters.Select(x => x.Id);
                if (goal.Check is GoalCheck.KeepsSecret or GoalCheck.Accused or GoalCheck.NotAccused && (goal.About.Count == 0 || goal.About.Except(known).Any()))
                    c.Private.Objectives[i] = goal.Text;
            }
        }
    }

    private static readonly string[] AlcoholWords = ["wine", "rum", "beer", "gin", "whisky", "whiskey", "vodka", "brandy", "grog", "cocktail", "drunk", "booze"];

    /// <summary>Alcohol words anywhere in the mystery's text. Whole words only, so "ginger" or "Virginia" are fine.</summary>
    public static IReadOnlyList<string> AlcoholWordsIn(Scenario s)
    {
        var text = GameJson.Serialize(s).ToLowerInvariant();
        return AlcoholWords.Where(w => Regex.IsMatch(text, $@"\b{w}s?\b")).ToList();
    }

    private static void CheckUnique(IEnumerable<string> ids, string kind, List<string> errors)
    {
        foreach (var dup in ids.GroupBy(i => i).Where(g => g.Count() > 1))
        {
            errors.Add($"Duplicate {kind} id '{dup.Key}'.");
        }
    }
}
