using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Game.Engine;

/// <summary>
/// Turns the full game state into what one particular screen is allowed to see.
///
/// This is the most security-sensitive code in the project. Browsers are not
/// trusted: anything we send can be read in dev tools. So instead of sending
/// everything and hiding it in the UI, we build each view from scratch here and
/// copy in only permitted fields. The tests in ViewProjectorTests check that no
/// secret, private clue or solution text ever appears where it shouldn't.
/// </summary>
public static class ViewProjector
{
    public static StageView Stage(GameState s, Scenario scenario, DateTimeOffset now)
    {
        var act = s.Phase == Phase.Act ? scenario.Acts[s.ActIndex] : null;
        var cast = BuildCast(s, scenario);

        return new StageView(
            Version: s.Version,
            Phase: s.Phase,
            Moment: GameEngine.Moment(s),
            Scenario: Summary(scenario),
            ActNumber: s.Phase == Phase.Act ? s.ActIndex + 1 : 0,
            ActCount: scenario.Acts.Count,
            ActTitle: act?.Title,
            ActStep: s.ActStep,
            Timer: s.Phase == Phase.Act && s.ActStep == ActStep.Mingle ? Timer(s.Timer, now) : null,
            Cues: CurrentCues(s, scenario, act),
            Prompts: act is not null && s.ActStep == ActStep.Mingle ? act.Prompts : [],
            Cast: cast,
            Players: s.Players.Select(p => new PlayerSummary(
                p.SeatId, p.Name, p.CharacterId, p.IsHost, p.IsLocal, p.Ready, s.Accusations.ContainsKey(p.SeatId), p.PhotoUrl)).ToList(),
            Clues: s.DroppedClues
                .Where(d => d.RecipientSeatId is null || d.SharedPublicly)
                .Select(d => ClueFor(s, scenario, d))
                .ToList(),
            RevealedSecrets: s.RevealedSecrets.Select(r =>
            {
                var character = scenario.FindCharacter(r.CharacterId)!;
                var secret = character.Private.Secrets.First(x => x.Id == r.SecretId);
                return new SecretView(character.Id, character.Name, secret.Text);
            }).ToList(),
            PendingClues: s.PendingClueIds.Count,
            Feed: s.Feed.TakeLast(12).ToList(),
            Accusation: s.Phase == Phase.Accusation ? new AccusationProgress(s.Accusations.Count, s.Players.Count) : null,
            Reveal: GameEngine.TruthIsOut(s) ? BuildReveal(s, scenario) : null,
            Goals: Goals.OnStage(s, scenario) is { } owner ? BuildGoals(s, scenario, owner) : null,
            Awards: s.Phase is Phase.Awards or Phase.Finished ? BuildAwards(s, scenario) : null,
            Ai: s.Ai,
            Interrogations: s.Interrogations.TakeLast(30).Select(i =>
            {
                var npc = scenario.FindCharacter(i.CharacterId);
                return new InterrogationView(i.Id, i.Act, i.AskerName, i.CharacterId, npc?.Name ?? i.CharacterId, i.Question, i.Answer, npc?.Voice, i.AudioUrl);
            }).ToList(),
            Options: s.Options,
            Spotlight: BuildSpotlight(s, scenario, now),
            Suspicion: s.Phase == Phase.Act
                ? GameEngine.CharactersInPlay(s, scenario)
                    .Select(c => new SuspicionView(c.Id, c.Name, s.Suspicions.Values.Count(v => v == c.Id)))
                    .Where(v => v.Votes > 0)
                    .OrderByDescending(v => v.Votes).ThenBy(v => v.Name)
                    .ToList()
                : [],
            Tailoring: s.Tailoring,
            LateGuestsWelcome: GameEngine.OpenToLatecomers(s, scenario),
            // Like the cues, only what belongs to now: a later act's track could say how the evening turns.
            // The reveal and the finale are left in silence (or the finale's own video).
            MusicUrl: GameEngine.TruthIsOut(s) ? null : act?.Music ?? scenario.Music,
            Soundscape: GameEngine.TruthIsOut(s) ? Soundscape.Silence
                : act?.Soundscape ?? scenario.Soundscape ?? Soundscape.Drone);
    }

    /// <summary>The recap of a finished game. Throws for a game still in progress, so the solution can't leak early.</summary>
    public static RecapView Recap(GameState s, Scenario scenario, DateTimeOffset now)
    {
        if (s.Phase != Phase.Finished) throw new InvalidOperationException("The recap is only available once the game has finished.");
        var stage = Stage(s, scenario, now);
        var cast = scenario.Characters.Select(c =>
        {
            var player = s.Players.FirstOrDefault(p => p.CharacterId == c.Id);
            var member = stage.Cast.FirstOrDefault(m => m.CharacterId == c.Id);
            return new RecapCharacter(
                c.Id, c.Name, c.Title, c.Portrait, player?.Name, player?.PhotoUrl,
                IsNpc: member?.IsNpc ?? false,
                IsMurderer: c.Id == scenario.Solution.MurdererId,
                Secrets: c.Private.Secrets.Select(x => x.Text).ToList(),
                Goals: player is null || !s.GoalsPlayed ? [] : Goals.Judge(s, scenario, player).Select(ToGoalView).ToList());
        })
        // Characters nobody played and nobody met (optional roles left out) aren't part of the story.
        .Where(c => c.PlayedBy is not null || c.IsNpc)
        .ToList();

        return new RecapView(
            stage.Scenario,
            cast,
            stage.Reveal!,
            stage.Awards!,
            s.Interrogations.Select(i =>
            {
                var npc = scenario.FindCharacter(i.CharacterId);
                return new InterrogationView(i.Id, i.Act, i.AskerName, i.CharacterId, npc?.Name ?? i.CharacterId, i.Question, i.Answer, npc?.Voice, i.AudioUrl);
            }).ToList(),
            stage.RevealedSecrets);
    }

    public static PlayerView Player(GameState s, Scenario scenario, Guid seatId, DateTimeOffset now)
    {
        var player = s.FindPlayer(seatId) ?? throw new GameRuleException("You are not seated at this party.");
        var stage = Stage(s, scenario, now);
        var character = player.CharacterId is { } id ? scenario.FindCharacter(id) : null;

        return new PlayerView(
            Version: s.Version,
            SeatId: player.SeatId,
            Name: player.Name,
            IsHost: player.IsHost,
            IsLocal: player.IsLocal,
            Ready: player.Ready,
            Dossier: character is null ? null : BuildDossier(s, scenario, character),
            // Everything this seat can see: public clues plus its own private ones.
            MyClues: s.DroppedClues
                .Where(d => d.RecipientSeatId is null || d.SharedPublicly || d.RecipientSeatId == seatId)
                .Select(d => ClueFor(s, scenario, d))
                .ToList(),
            AccusationForm: s.Phase == Phase.Accusation
                ? new AccusationForm(
                    GameEngine.CharactersInPlay(s, scenario).Select(c => new Option { Id = c.Id, Text = c.Name }).ToList(),
                    scenario.Accusation.Motives,
                    scenario.Accusation.Methods,
                    s.Accusations.GetValueOrDefault(seatId))
                : null,
            GoalBallot: Goals.OnStage(s, scenario) is { } owner && owner.SeatId != seatId && Goals.Judge(s, scenario, owner) is var goals && goals.Any(g => g.ByTable)
                ? goals.Select(g => s.GoalVotes.FirstOrDefault(v => v.OwnerSeatId == owner.SeatId && v.Goal == g.Index && v.VoterSeatId == seatId)?.Done).ToList()
                : null,
            AwardBallot: s.Phase == Phase.Awards
                ? new AwardBallot(
                    GameEngine.Awards.Select(a => new AwardOption(a.Id, a.Title)).ToList(),
                    s.Players.Where(p => p.SeatId != seatId)
                        .Select(p => new Option { Id = p.SeatId.ToString(), Text = NameWithCharacter(p, scenario) })
                        .ToList(),
                    s.AwardVotes.GetValueOrDefault(seatId) ?? new Dictionary<string, Guid>())
                : null,
            QuestionsLeft: GameEngine.QuestionsLeft(s, seatId),
            HintsLeft: GameEngine.HintsLeft(s, seatId),
            MySuspicion: s.Suspicions.GetValueOrDefault(seatId),
            CanConfront: s.Phase == Phase.Act && s.ActStep == ActStep.Mingle && character is not null
                && s.ConfrontedInAct.GetValueOrDefault(seatId) != GameEngine.CurrentActNumber(s),
            // Hints are private: only this seat's own hints are copied in.
            MyHints: s.Hints.Where(h => h.SeatId == seatId).Select(h => new HintView(h.Id, h.Act, h.Text)).ToList(),
            // Only what everybody knows about them. Their secrets come with the character, once chosen.
            OpenCharacters: character is null && GameEngine.EveningUnderWay(s)
                ? GameEngine.OpenCharacters(s, scenario).Select(c => ToCastMember(s, c)).ToList()
                : [],
            Stage: stage);
    }

    // ------------------------------------------------------------------ pieces

    // A version shows the shared story's id, so no screen can tell which version (and so which killer) is being played.
    private static ScenarioSummary Summary(Scenario s) => new(
        s.VariantOf ?? s.Id, s.ThemeSlug, s.Title, s.Synopsis, s.Setting.Place, s.Setting.Era, s.Setting.Description, s.Setting.Image,
        s.Victim.Name, s.Victim.Description, s.Victim.Portrait, s.MinPlayers, s.MaxPlayers);

    private static TimerView Timer(Timer t, DateTimeOffset now) => new(
        now, t.EndsAt, t.IsPaused, t.PausedRemaining is { } r ? (int)Math.Ceiling(r.TotalSeconds) : null);

    private static List<CastMember> BuildCast(GameState s, Scenario scenario)
    {
        // In the lobby everyone sees every character so they can choose.
        // Once the game starts, only characters actually at the party are listed.
        var characters = s.Phase == Phase.Lobby ? scenario.Characters : GameEngine.CharactersInPlay(s, scenario);
        return characters.Select(c => ToCastMember(s, c)).ToList();
    }

    private static CastMember ToCastMember(GameState s, Character c) => new(
        c.Id, c.Name, c.Title, c.Pronouns, c.PublicBio, c.CostumeTips, c.Portrait, c.Required,
        s.PlayerFor(c.Id)?.Name, s.NpcCharacterIds.Contains(c.Id), c.Voice);

    /// <summary>The cinematic the stage should be playing right now, if any.</summary>
    private static List<CueView> CurrentCues(GameState s, Scenario scenario, Act? act)
    {
        IEnumerable<Cue> cues = s.Phase switch
        {
            Phase.Prologue => scenario.Prologue,
            Phase.Act when s.ActStep == ActStep.Cinematic && act is not null => ActCinematic(s, scenario, act),
            Phase.Reveal when RevealPlan.Steps(s, scenario)[s.RevealStep] == RevealStage.HowClose => scenario.Finale,
            _ => [],
        };

        // Line cues are only voiced on stage when the speaker is an NPC. When a
        // guest plays that character, the line is on their phone to perform.
        // Toasts only appear when the host switched on drinking prompts.
        return cues
            .Where(c => c.Type != CueType.Line || (c.Speaker is not null && s.NpcCharacterIds.Contains(c.Speaker)))
            .Where(c => c.Type != CueType.Toast || s.Options.DrinkingPrompts)
            .Select(c =>
            {
                var speaker = c.Speaker is null ? null : scenario.FindCharacter(c.Speaker);
                return new CueView(c.Type, c.Text, c.Src, c.Speaker, speaker?.Name, c.Effect, speaker?.Voice, c.Alternative);
            })
            .ToList();
    }

    private static IEnumerable<Cue> ActCinematic(GameState s, Scenario scenario, Act act)
    {
        foreach (var cue in act.Cues) yield return cue;

        // NPCs deliver their scripted lines for this act at the end of the cinematic.
        foreach (var npcId in s.NpcCharacterIds)
        {
            var npc = scenario.FindCharacter(npcId);
            if (npc is null || !npc.Private.Lines.TryGetValue(act.Id, out var lines)) continue;
            for (var i = 0; i < lines.Count; i++)
            {
                yield return new Cue
                {
                    Type = CueType.Line, Speaker = npcId, Text = lines[i],
                    Src = npc.Private.LineAudio.GetValueOrDefault($"{act.Id}/{i}"),
                };
            }
        }
    }

    private static ClueView ClueFor(GameState s, Scenario scenario, DroppedClue d)
    {
        var clue = scenario.FindClue(d.ClueId)!;
        var solved = s.SolvedPuzzles.FirstOrDefault(p => p.ClueId == clue.Id);

        // "Found among X's belongings" for private clues that went public because nobody plays X.
        string? foundAmong = null;
        if (clue.Visibility == ClueVisibility.Private && d.RecipientSeatId is null && clue.Recipient is not null)
        {
            foundAmong = scenario.FindCharacter(clue.Recipient)?.Name;
        }

        return new ClueView(
            clue.Id, clue.Title, clue.Text, clue.Image, clue.Act,
            IsPrivate: d.RecipientSeatId is not null,
            SharedPublicly: d.SharedPublicly,
            FoundAmong: foundAmong,
            // Deliberately NOT copied: clue.PointsTo, clue.RedHerring, puzzle answers.
            Puzzle: clue.Puzzle is null ? null : new PuzzleView(
                clue.Puzzle.Prompt,
                clue.Puzzle.Hint,
                solved is not null,
                solved is null ? null : s.FindPlayer(solved.SolvedBySeatId)?.Name,
                solved is null ? null : clue.Puzzle.SolvedText));
    }

    private static SpotlightView? BuildSpotlight(GameState s, Scenario scenario, DateTimeOffset now)
    {
        if (s.SpotlightCharacterId is not { } id || scenario.FindCharacter(id) is not { } character) return null;
        var player = s.PlayerFor(id);
        // A narrator-played character says their line for this act (the narrator voices it in the scene
        // anyway, so it's public), or their public introduction during the cast reveal.
        string? npcLine = null;
        if (player is null)
        {
            npcLine = s.Phase == Phase.Act && character.Private.Lines.TryGetValue(scenario.Acts[s.ActIndex].Id, out var lines) && lines.Count > 0
                ? lines[0]
                : character.PublicBio;
        }
        ConfrontationView? confrontation = null;
        if (s.Confrontation is { } c && scenario.FindClue(c.ClueId) is { } clue && s.FindPlayer(c.AccuserSeatId) is { } accuser)
        {
            var accuserName = accuser.CharacterId is { } aid ? scenario.FindCharacter(aid)?.Name ?? accuser.Name : accuser.Name;
            confrontation = new ConfrontationView(accuserName, clue.Title, clue.Text);
        }
        return new SpotlightView(id, character.Name, player?.SeatId, player?.Name, player is null, npcLine,
            SpotlightCards.Question(s, scenario, character), new TimerView(now, s.SpotlightEndsAt, Paused: false, null), confrontation);
    }

    private static Dossier BuildDossier(GameState s, Scenario scenario, Character c)
    {
        var started = s.Phase != Phase.Lobby;
        var cast = ToCastMember(s, c);
        if (!started)
        {
            // Before the party: like a printed invitation, only the public bio and costume tips.
            // Not even how many secrets: with "Surprise me" the version (and its secrets) is dealt at the start.
            return new Dossier(cast, false, false, null, null, [], [], [], 0, []);
        }

        var actNumber = GameEngine.CurrentActNumber(s);
        var unlocked = c.Private.Secrets.Where(x => x.UnlockAct <= actNumber).ToList();
        var lines = s.Phase == Phase.Act && c.Private.Lines.TryGetValue(scenario.Acts[s.ActIndex].Id, out var l) ? l : [];

        return new Dossier(
            cast,
            Unlocked: true,
            IsMurderer: scenario.MurdererKnows && scenario.Solution.MurdererId == c.Id,
            c.Private.Backstory,
            c.Private.Alibi,
            c.Private.Objectives.Select(g => new DossierGoal(g.Text, Goals.Rule(scenario, c, g))).ToList(),
            c.Private.Knows,
            unlocked.Select(x => new DossierSecret(x.Id, x.Text, s.RevealedSecrets.Any(r => r.SecretId == x.Id),
                CostsGoal: c.Private.Objectives.Any(g => g.Check == GoalCheck.KeepsSecret && g.About.Contains(x.Id)))).ToList(),
            LockedSecrets: c.Private.Secrets.Count - unlocked.Count,
            LinesThisAct: lines);
    }

    private static RevealView BuildReveal(GameState s, Scenario scenario)
    {
        var solution = scenario.Solution;
        var steps = RevealPlan.Steps(s, scenario);
        // After the reveal phase everything is shown. The step is clamped because a game saved by an older server counted other steps.
        var step = s.Phase == Phase.Reveal ? Math.Min(s.RevealStep, steps.Count - 1) : steps.Count - 1;
        var stage = steps[step];
        var unmasked = stage >= RevealStage.Killer; // the stages are declared in the order they're played
        var final = stage == RevealStage.HowClose;

        string? OptionText(List<Option> options, string id) => options.FirstOrDefault(o => o.Id == id)?.Text;

        // While they're being read out, only those that have been. The rest would be there for anyone who looks.
        var heard = stage == RevealStage.Accusation ? RevealPlan.Accusers(s).Take(step + 1) : s.Players;
        var guesses = heard.Select(p =>
        {
            var character = p.CharacterId is { } id ? scenario.FindCharacter(id)?.Name : null;
            // The Inspector's verdict mentions the solution, so it only appears once the killer is unmasked.
            var verdict = unmasked ? s.Verdicts.GetValueOrDefault(p.SeatId) : null;
            if (!s.Accusations.TryGetValue(p.SeatId, out var a))
                return new GuessView(p.Name, character, null, null, null, null, null, verdict);
            return new GuessView(
                p.Name, character, a.SuspectId,
                scenario.FindCharacter(a.SuspectId)?.Name,
                OptionText(scenario.Accusation.Motives, a.MotiveId),
                OptionText(scenario.Accusation.Methods, a.MethodId),
                unmasked ? a.SuspectId == solution.MurdererId : null,
                verdict);
        }).ToList();

        // Only copy solution fields in once the reveal has reached them.
        return new RevealView(
            step,
            steps.Count,
            stage,
            guesses,
            stage == RevealStage.Suspects ? RevealPlan.CrossedOff(s, scenario) : [],
            unmasked ? solution.MurdererId : null,
            unmasked ? scenario.FindCharacter(solution.MurdererId)?.Name : null,
            unmasked ? OptionText(scenario.Accusation.Motives, solution.MotiveId) : null,
            unmasked ? OptionText(scenario.Accusation.Methods, solution.MethodId) : null,
            // The paragraphs up to this one: as many as there have been explanation steps so far.
            solution.Explanation.Take(steps.Take(step + 1).Count(x => x == RevealStage.Explanation)).ToList(),
            final ? solution.Timeline : [],
            final ? HowClose(s, scenario) : null,
            s.Phase is Phase.Awards or Phase.Finished ? Scoring.Compute(s, scenario) : [],
            VerdictsPending: s.Phase == Phase.Reveal && s.Ai.Verdicts && s.Verdicts.Count == 0);
    }

    /// <summary>Who suspected whom. Until now the room only ever saw totals, so this is for after the killer is known.</summary>
    private static CloseView? HowClose(GameState s, Scenario scenario)
    {
        if (s.SuspicionsAfterAct.Count == 0) return null; // an evening from before they were kept
        var acts = Enumerable.Range(1, scenario.Acts.Count).Select(act => s.SuspicionsAfterAct.GetValueOrDefault(act) ?? []).ToList();
        return new CloseView(acts.Count, s.Players.Select(p => new CloseRow(
            p.Name,
            IsKiller: p.CharacterId == scenario.Solution.MurdererId,
            acts.Select(act => act.GetValueOrDefault(p.SeatId)).ToList(),
            s.Accusations.GetValueOrDefault(p.SeatId)?.SuspectId)).ToList());
    }

    private static GoalsView BuildGoals(GameState s, Scenario scenario, PlayerState owner)
    {
        var goals = Goals.Judge(s, scenario, owner);
        return new GoalsView(
            s.GoalStep,
            Goals.Order(s, scenario).Count,
            owner.SeatId,
            owner.Name,
            owner.CharacterId!,
            scenario.FindCharacter(owner.CharacterId!)!.Name,
            IsKiller: owner.CharacterId == scenario.Solution.MurdererId,
            goals.Select(ToGoalView).ToList(),
            Goals.Voted(s, scenario, owner),
            goals.Any(g => g.ByTable) ? Goals.Voters(s, owner).Count() : 0);
    }

    private static GoalView ToGoalView(GoalResult g) => new(g.Goal.Text, g.Done, g.ByTable, g.Yes, g.No, g.Why);

    private static AwardsView BuildAwards(GameState s, Scenario scenario)
    {
        var finished = s.Phase == Phase.Finished;
        var scores = Scoring.Compute(s, scenario);
        var murdererSeat = s.PlayerFor(scenario.Solution.MurdererId)?.SeatId;
        // Everyone on the top score shares the title, like the awards. The killer plays for other points.
        var detectives = scores.Where(x => x.SeatId != murdererSeat && x.Points > 0).ToList();
        var best = detectives.Where(x => x.Points == detectives[0].Points).ToList();
        return new AwardsView(
            GameEngine.Awards.Select(a => new AwardOption(a.Id, a.Title)).ToList(),
            VotesCast: s.AwardVotes.Count,
            Voters: s.Players.Count,
            // Votes stay hidden until the host closes voting, so nobody can campaign.
            Results: finished ? Scoring.TallyAwards(s) : null,
            BestDetectives: finished ? best : []);
    }

    private static string NameWithCharacter(PlayerState p, Scenario scenario) =>
        p.CharacterId is { } id && scenario.FindCharacter(id) is { } c ? $"{p.Name} ({c.Name})" : p.Name;
}
