using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>The TV: public to everyone in the room. Mirrored in src/web/src/lib/types.ts.</summary>
public sealed record ParlorStageView(
    int Version,
    ParlorPhase Phase,
    ContentRating Rating,
    IReadOnlyList<ParlorPlayerView> Players,
    int Round,
    /// <summary>The game being played, or the last one; null before the first round.</summary>
    ParlorGame? Game,
    Pace Pace,
    /// <summary>The host can start a round now.</summary>
    bool BetweenRounds,
    RelayView? Relay,
    FlockView? Flock,
    DateTimeOffset ServerNow);

/// <param name="InRound">Playing this round. Someone who came late is in from the next one.</param>
public sealed record ParlorPlayerView(Guid SeatId, string Name, string? PhotoUrl, int Score, bool InRound);

public sealed record RelayView(
    RelayStage Stage,
    int Step,
    int Steps,
    DateTimeOffset? Deadline,
    /// <summary>While the pads are passed: who has handed in their page. Never what's on it.</summary>
    IReadOnlyList<RelaySeatView> Seats,
    /// <summary>In the reveal: the pad on the TV, as far as its pages have been turned.</summary>
    RelayPadView? Pad,
    int PadCount);

public sealed record RelaySeatView(Guid SeatId, string Name, bool Done);

/// <param name="Number">Which pad it is, from 0: sent back with every tap, so a late one can't land on the next pad.</param>
/// <param name="Pages">Only the ones turned so far.</param>
/// <param name="PageCount">How many it has in all.</param>
/// <param name="Favorite">Its owner's favorite page, once picked.</param>
/// <param name="CanPick">The pages its owner can choose between, once every page is turned. Empty once they have.</param>
public sealed record RelayPadView(int Number, Guid OwnerSeatId, string OwnerName, string Phrase, IReadOnlyList<RelayPageView> Pages, int PageCount, int? Favorite,
    IReadOnlyList<int> CanPick);

/// <summary>A page that has been turned. A hidden one comes without what's on it.</summary>
public sealed record RelayPageView(Guid SeatId, string Name, PageKind Kind, Drawing? Drawing, string? Text, bool Hidden);

/// <summary>One player's phone: the TV's view, and what only they may see.</summary>
/// <param name="Task">Doodle Relay: what to do with the pad in front of them; null when there's nothing to do.</param>
/// <param name="Answer">Flock Together: their own answer to this question; null when they aren't in the round.</param>
public sealed record ParlorPlayerScreen(int Version, ParlorStageView Stage, Guid SeatId, RelayTaskView? Task, FlockAnswerView? Answer);

/// <summary>The one page a player works from: nothing else about the pad, not even whose it is.</summary>
/// <param name="Phrase">The words to draw.</param>
/// <param name="Drawing">The drawing to guess.</param>
/// <param name="First">It's the secret phrase itself, not someone's guess.</param>
public sealed record RelayTaskView(int Round, int Step, RelayTask Kind, string? Phrase, Drawing? Drawing, bool First);

/// <summary>A round of Flock Together on the TV.</summary>
/// <param name="Number">Which question it is, from 0: sent back with every tap.</param>
/// <param name="Flocks">The answers, once the question has closed: the biggest flock first. Empty until then.</param>
/// <param name="Silent">Who didn't answer, once it has closed.</param>
/// <param name="NewDuck">Who has just been handed the Odd Duck, once the flocks are counted.</param>
public sealed record FlockView(FlockStage Stage, int Number, int Count, string Question, DateTimeOffset? Deadline,
    IReadOnlyList<FlockSeatView> Seats, IReadOnlyList<FlockGroupView> Flocks, IReadOnlyList<string> Silent, Guid? NewDuck);

/// <param name="Done">Has answered. Never what.</param>
/// <param name="Feathers">So far this round.</param>
/// <param name="Points">Once the round is over: what it gave them.</param>
public sealed record FlockSeatView(Guid SeatId, string Name, bool Done, int Feathers, bool Duck, int? Points);

/// <param name="Answers">The different ways they put it, as typed. Empty when the host has hidden them.</param>
/// <param name="Merged">Put together by the host, so it can be taken apart.</param>
/// <param name="Feather">Once counted: everyone in it earned a feather.</param>
public sealed record FlockGroupView(int Id, IReadOnlyList<string> Answers, IReadOnlyList<FlockMemberView> Members, bool Merged, bool Hidden, bool Feather);

public sealed record FlockMemberView(Guid SeatId, string Name);

/// <param name="Text">What this player said, for their own phone only until the question closes; null before they've answered.</param>
/// <param name="CanAnswer">The question is open, and they haven't answered yet.</param>
public sealed record FlockAnswerView(int Round, int Question, string? Text, bool CanAnswer);
