using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Game.Engine;

// Views are what the server sends to browsers. They are deliberately separate
// types from Scenario/GameState: a view can only contain what we explicitly copy
// into it, so there is no way to leak the solution by accident when someone adds
// a new field to the scenario later.

/// <summary>The public picture of the party, shown on the TV / shared screen and embedded in every player view.</summary>
public sealed record StageView(
    int Version,
    Phase Phase,
    // Which step of the evening this is. The host's "what's next" button sends it back (see the Advance command).
    string Moment,
    ScenarioSummary Scenario,
    int ActNumber,
    int ActCount,
    string? ActTitle,
    ActStep ActStep,
    TimerView? Timer,
    IReadOnlyList<CueView> Cues,
    IReadOnlyList<string> Prompts,
    IReadOnlyList<CastMember> Cast,
    IReadOnlyList<PlayerSummary> Players,
    IReadOnlyList<ClueView> Clues,
    IReadOnlyList<SecretView> RevealedSecrets,
    int PendingClues,
    IReadOnlyList<FeedItem> Feed,
    AccusationProgress? Accusation,
    RevealView? Reveal,
    // Set during the goals round only: the guest on the big screen now, and never the goals of those still to come.
    GoalsView? Goals,
    AwardsView? Awards,
    AiFeatures Ai,
    IReadOnlyList<InterrogationView> Interrogations,
    PartyOptions Options,
    SpotlightView? Spotlight,
    // "Who looks guiltiest?" totals per character, during the acts only. Never who voted for whom.
    IReadOnlyList<SuspicionView> Suspicion,
    // True while the AI writes a version of the mystery for tonight's cast; the lobby is frozen meanwhile.
    bool Tailoring,
    // The evening has begun, and somebody who turns up now can still take over a character nobody plays.
    bool LateGuestsWelcome,
    // The background track to loop now: the current act's, else the mystery's. Never a later act's; null from the reveal on.
    string? MusicUrl = null,
    // The made-up background sound when there's no track: the current act's, else the mystery's. Silence from the reveal on.
    Soundscape Soundscape = Soundscape.Drone);

/// <summary>
/// Whose turn it is to speak (see GameState.SpotlightCharacterId). SeatId and PlayerName are set when a
/// guest plays the character; for a narrator-played character (IsNpc) NpcLine is what the narrator says.
/// Question is the card shown on the big screen; Confrontation is set when a guest made the challenge.
/// </summary>
public sealed record SpotlightView(
    string CharacterId,
    string CharacterName,
    Guid? SeatId,
    string? PlayerName,
    bool IsNpc,
    string? NpcLine,
    string Question,
    // The turn's countdown, with the server's own time like every other timer: a TV's clock is often minutes out.
    TimerView Timer,
    ConfrontationView? Confrontation);

public sealed record ConfrontationView(string AccuserName, string ClueTitle, string ClueText);

public sealed record SuspicionView(string CharacterId, string Name, int Votes);

/// <summary>A question to an NPC and its answer. Public: the whole room hears the interrogation.</summary>
public sealed record InterrogationView(
    Guid Id,
    int Act,
    string AskerName,
    string CharacterId,
    string CharacterName,
    string Question,
    string? Answer,
    VoiceProfile? Voice,
    string? AudioUrl);

public sealed record HintView(Guid Id, int Act, string? Text);

public sealed record ScenarioSummary(
    string Id,
    string ThemeSlug,
    string Title,
    string Synopsis,
    string Place,
    string Era,
    string SettingDescription,
    string? SettingImage,
    string VictimName,
    string VictimDescription,
    string? VictimPortrait,
    int MinPlayers,
    int MaxPlayers);

/// <summary>
/// ServerNow lets each browser work out how far its own clock is off from the
/// server's, so every phone shows the same countdown even if one clock is wrong.
/// </summary>
public sealed record TimerView(DateTimeOffset ServerNow, DateTimeOffset? EndsAt, bool Paused, int? PausedRemainingSeconds);

public sealed record CueView(CueType Type, string? Text, string? Src, string? Speaker, string? SpeakerName, string? Effect, VoiceProfile? Voice, string? Alternative);

public sealed record CastMember(
    string CharacterId,
    string Name,
    string Title,
    string Pronouns,
    string PublicBio,
    string CostumeTips,
    string? Portrait,
    bool Required,
    string? PlayedBy,
    bool IsNpc,
    VoiceProfile Voice);

public sealed record PlayerSummary(Guid SeatId, string Name, string? CharacterId, bool IsHost, bool IsLocal, bool Ready, bool HasAccused, string? PhotoUrl);

public sealed record ClueView(
    string Id,
    string Title,
    string Text,
    string? Image,
    int Act,
    bool IsPrivate,
    bool SharedPublicly,
    string? FoundAmong,
    PuzzleView? Puzzle);

public sealed record PuzzleView(string Prompt, string Hint, bool Solved, string? SolvedBy, string? SolvedText);

public sealed record SecretView(string CharacterId, string CharacterName, string Text);

public sealed record AccusationProgress(int Submitted, int Total);

/// <summary>
/// The reveal so far. Everything about the solution is null or empty until <see cref="Stage"/> gets to it, and the scores
/// until the goals round is over, because goals are points too.
/// </summary>
public sealed record RevealView(
    int Step,
    int StepCount,
    RevealStage Stage,
    // The accusations read out so far, the latest last. Once they're all out, also the guests who accused nobody.
    IReadOnlyList<GuessView> Guesses,
    // The innocent in the order they're crossed off. Only while the suspects are on the screen.
    IReadOnlyList<string> CrossedOff,
    string? MurdererId,
    string? MurdererName,
    string? Motive,
    string? Method,
    IReadOnlyList<string> Explanation,
    IReadOnlyList<TimelineEntry> Timeline,
    CloseView? Close,
    IReadOnlyList<ScoreLine> Scores,
    // The Inspector is still writing the verdicts, so the host may want to read the accusations out slowly.
    bool VerdictsPending);

public sealed record GuessView(string PlayerName, string? CharacterName, string? SuspectId, string? SuspectName, string? Motive, string? Method, bool? Correct, string? Verdict);

/// <summary>"How close were we?" (#184): one line for each guest, and one column for each act and for the accusation.</summary>
public sealed record CloseView(int Acts, IReadOnlyList<CloseRow> Rows);

/// <summary>Whom a guest had in mind at the end of each act, and in the end. Ids of characters, or null for nobody.</summary>
public sealed record CloseRow(string PlayerName, bool IsKiller, IReadOnlyList<string?> Suspects, string? Accused);

/// <summary>The guest whose goals are on the big screen (#184), and how the vote is going.</summary>
public sealed record GoalsView(
    int Step,
    int StepCount,
    Guid SeatId,
    string PlayerName,
    string CharacterId,
    string CharacterName,
    bool IsKiller,
    IReadOnlyList<GoalView> Goals,
    // How many of the others have voted on everything there is to vote on. Voters is 0 when the game decided it all.
    int Voted,
    int Voters);

/// <summary>A goal and how it turned out. Done is null while the table hasn't said anything yet.</summary>
public sealed record GoalView(string Text, bool? Done, bool ByTable, int Yes, int No, string? Why);

public sealed record AwardsView(IReadOnlyList<AwardOption> Awards, int VotesCast, int Voters, IReadOnlyList<AwardResult>? Results, IReadOnlyList<ScoreLine> BestDetectives);

public sealed record AwardOption(string Id, string Title);

/// <summary>One player's private screen. Contains the public stage view plus only this seat's secrets.</summary>
public sealed record PlayerView(
    int Version,
    Guid SeatId,
    string Name,
    bool IsHost,
    bool IsLocal,
    bool Ready,
    Dossier? Dossier,
    IReadOnlyList<ClueView> MyClues,
    AccusationForm? AccusationForm,
    // This guest's votes on the goals on the big screen: a yes or a no for each, null where they haven't said. Null when there's nothing for them to vote on.
    IReadOnlyList<bool?>? GoalBallot,
    AwardBallot? AwardBallot,
    int QuestionsLeft,
    int HintsLeft,
    IReadOnlyList<HintView> MyHints,
    // This guest's own "who looks guiltiest?" pick, and whether they can still confront someone this act.
    string? MySuspicion,
    bool CanConfront,
    // For a guest who arrived after the evening began and hasn't chosen yet: the characters nobody plays. Otherwise empty.
    IReadOnlyList<CastMember> OpenCharacters,
    StageView Stage);

public sealed record Dossier(
    CastMember Character,
    bool Unlocked,
    bool IsMurderer,
    string? Backstory,
    string? Alibi,
    IReadOnlyList<DossierGoal> Objectives,
    IReadOnlyList<string> Knows,
    IReadOnlyList<DossierSecret> Secrets,
    int LockedSecrets,
    IReadOnlyList<string> LinesThisAct);

/// <summary>CostsGoal: telling everybody this secret loses a goal, and with it a point.</summary>
public sealed record DossierSecret(string Id, string Text, bool Revealed, bool CostsGoal);

/// <summary>A goal and how it will be decided, in words for the person who has to pull it off.</summary>
public sealed record DossierGoal(string Text, string Rule);

public sealed record AccusationForm(
    IReadOnlyList<Option> Suspects,
    IReadOnlyList<Option> Motives,
    IReadOnlyList<Option> Methods,
    AccusationEntry? Current);

public sealed record AwardBallot(IReadOnlyList<AwardOption> Awards, IReadOnlyList<Option> Nominees, IReadOnlyDictionary<string, Guid> MyVotes);

/// <summary>
/// The after-party page, for a finished game only. It deliberately shows what the
/// game kept hidden (the solution, everyone's secrets) but still leaves out anything
/// private to one guest: their notes and hints.
/// </summary>
public sealed record RecapView(
    ScenarioSummary Scenario,
    IReadOnlyList<RecapCharacter> Cast,
    RevealView Reveal,
    AwardsView Awards,
    IReadOnlyList<InterrogationView> Interrogations,
    IReadOnlyList<SecretView> SecretsRevealedDuringPlay);

public sealed record RecapCharacter(
    string CharacterId,
    string Name,
    string Title,
    string? Portrait,
    string? PlayedBy,
    string? PhotoUrl,
    bool IsNpc,
    bool IsMurderer,
    IReadOnlyList<string> Secrets,
    // Empty for the characters the narrator played.
    IReadOnlyList<GoalView> Goals);

