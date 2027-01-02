using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>The TV: public to everyone in the room. Mirrored in src/web/src/lib/types.ts.</summary>
public sealed record ParlorStageView(
    int Version,
    ParlorPhase Phase,
    ContentRating Rating,
    /// <summary>The name of the host's own deck, when one is being dealt. Never what's in it.</summary>
    string? Deck,
    IReadOnlyList<ParlorPlayerView> Players,
    int Round,
    /// <summary>The game being played, or the last one; null before the first round.</summary>
    ParlorGame? Game,
    Pace Pace,
    /// <summary>The host can start a round now.</summary>
    bool BetweenRounds,
    /// <summary>The next game, while everybody reads how it goes (#191). Then there's nothing else to look at.</summary>
    RulesView? Rules,
    RelayView? Relay,
    FlockView? Flock,
    BlendView? Blend,
    SlipView? Slip,
    ButlerView? Butler,
    BlackjackView? Blackjack,
    PokerView? Poker,
    RingView? Ring,
    WitView? Wit,
    HouseView? House,
    PinchView? Pinch,
    BetweenView? Between,
    EightsView? Eights,
    CheatView? Cheat,
    /// <summary>A card table is having a break, or is about to (#196).</summary>
    TableBreakView? Break,
    /// <summary>Who decides what's next (#196).</summary>
    NextBy NextBy,
    /// <summary>The vote for the next game, while it's on and once it's counted. Only between rounds.</summary>
    VoteView? Vote,
    /// <summary>The line-up for the evening, when there is one. Only between rounds.</summary>
    PlanView? Plan,
    /// <summary>A group's records that the last round has just broken; at the end, all of tonight's. Empty without a season.</summary>
    IReadOnlyList<RecordView> Records,
    /// <summary>What everybody goes home with, once the evening is over.</summary>
    IReadOnlyList<EveningTitle> Titles,
    /// <summary>The standings of the host's season, tonight included. Only between rounds and at the end; null without a season.</summary>
    SeasonView? Season,
    /// <summary>There's something for the recap to tell.</summary>
    bool HasRecap,
    /// <summary>The butler, when it hosts the evening (#168).</summary>
    AiHostView? AiHost,
    DateTimeOffset ServerNow);

/// <param name="On">It's going on. Otherwise it comes after this hand.</param>
/// <param name="Nobody">Nobody called it: everybody has stepped away from the table.</param>
public sealed record TableBreakView(bool On, bool Nobody);

/// <param name="Number">Which vote it is: sent back with every tap.</param>
/// <param name="Games">What can be played with these people. With their hearts once it's counted, and the most first.</param>
/// <param name="Voters">Who has voted. Never for what.</param>
public sealed record VoteView(int Number, IReadOnlyList<VoteGameView> Games, IReadOnlyList<VoterView> Voters, bool Counted, string? Winner);

public sealed record VoteGameView(string Id, string Title, string Icon, int? Hearts);

public sealed record VoterView(Guid SeatId, string Name, bool Voted);

/// <param name="Left">About how many minutes what's still to come will take.</param>
public sealed record PlanView(int Minutes, int Left, IReadOnlyList<PlannedGameView> Games);

/// <param name="Id">Sent back when the host swaps it or takes it off.</param>
/// <param name="Winners">Who won it. Null while it's still to come.</param>
public sealed record PlannedGameView(int Id, string GameId, string Title, string Icon, int Minutes, IReadOnlyList<string>? Winners);

/// <param name="Title">What it's a record of.</param>
/// <param name="Was">What it was before tonight, and whose. Null for a record that stands.</param>
public sealed record RecordView(string Icon, string Title, string Value, IReadOnlyList<string> Who, string? Was = null, IReadOnlyList<string>? WasWho = null, DateTimeOffset? On = null);

/// <param name="Round">The round it's for: sent back with every tap.</param>
/// <param name="Aim">What winning looks like, in a sentence.</param>
/// <param name="Steps">What to do, in order.</param>
public sealed record RulesView(ParlorGame Game, int Round, string Aim, IReadOnlyList<string> Steps, IReadOnlyList<RulesReaderView> Readers);

/// <param name="Ready">Has read it.</param>
public sealed record RulesReaderView(Guid SeatId, string Name, bool Ready);

/// <param name="Voice">How the TV's browser reads its lines when they have no recording.</param>
/// <param name="Line">What it has just said, while that's still about what's on the TV.</param>
public sealed record AiHostView(VoiceProfile Voice, HostLineView? Line);

public sealed record HostLineView(int Id, string Text, string? AudioUrl);

/// <summary>A season's standings (#167), best first.</summary>
public sealed record SeasonView(Guid Id, string Title, int Number, IReadOnlyList<SeasonPlayerView> Players);

/// <param name="Points">Over every evening of the season, tonight included.</param>
/// <param name="Tonight">How many of those are tonight's; null for someone who isn't here.</param>
public sealed record SeasonPlayerView(string Name, int Points, int? Tonight);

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
    int PadCount,
    /// <summary>At the end: everyone's stars and what they're worth, best first. Empty before.</summary>
    IReadOnlyList<RelayResultView> Results);

/// <param name="Guessed">Stars for right guesses.</param>
/// <param name="Drawn">Stars for drawings somebody guessed right.</param>
/// <param name="Favorites">Stars for pages that were a pad's favorite.</param>
public sealed record RelayResultView(Guid SeatId, string Name, int Guessed, int Drawn, int Favorites, int Points);

public sealed record RelaySeatView(Guid SeatId, string Name, bool Done);

/// <param name="Number">Which pad it is, from 0: sent back with every tap, so a late one can't land on the next pad.</param>
/// <param name="Pages">Only the ones turned so far.</param>
/// <param name="PageCount">How many it has in all.</param>
/// <param name="Favorite">Its owner's favorite page, once picked.</param>
/// <param name="CanPick">The pages its owner can choose between, once every page is turned. Empty once they have.</param>
/// <param name="Voting">While the others decide which guesses were right (#174): who hasn't voted yet. Never what anyone voted.</param>
public sealed record RelayPadView(int Number, Guid OwnerSeatId, string OwnerName, string Phrase, IReadOnlyList<RelayPageView> Pages, int PageCount, int? Favorite,
    IReadOnlyList<int> CanPick, IReadOnlyList<RoundSeat> Voting);

/// <summary>A page that has been turned. A hidden one comes without what's on it.</summary>
/// <param name="Right">A guess: whether it was right, once that's settled.</param>
public sealed record RelayPageView(Guid SeatId, string Name, PageKind Kind, Drawing? Drawing, string? Text, bool Hidden, bool? Right);

/// <summary>A guess on the open pad for this player to vote on. The pages themselves are in the TV's view.</summary>
/// <param name="Page">The guess.</param>
/// <param name="Drawing">The page with the drawing it's about.</param>
/// <param name="Words">What the drawing was supposed to be.</param>
public sealed record RelayGuessView(int Page, int Drawing, string Words);

/// <summary>One player's phone: the TV's view, and what only they may see.</summary>
/// <param name="Task">Doodle Relay: what to do with the pad in front of them; null when there's nothing to do.</param>
/// <param name="Answer">Flock Together: their own answer to this question; null when they aren't in the round.</param>
/// <param name="Card">Blend In: what this player was told, and what they can do now; null when they aren't in the round.</param>
/// <param name="Part">Slip-Up: this player's part in the turn, and what they can do now; null when they aren't in the round.</param>
public sealed record ParlorPlayerScreen(int Version, ParlorStageView Stage, Guid SeatId, RelayTaskView? Task, FlockAnswerView? Answer, BlendCardView? Card, SlipPartView? Part,
    /// <summary>Mind the Butler: this player's part in the turn, and the doors they know about; null when they aren't in the round.</summary>
    ButlerPartView? Butler,
    /// <summary>Blackjack: what this player can do now; null when they aren't in the game.</summary>
    BlackjackTurnView? Turn,
    /// <summary>Poker: this player's own two cards, and what they can do now; null when they aren't in the game.</summary>
    PokerCardsView? Cards,
    /// <summary>Doodle Relay: the guesses on the open pad that this player still has to vote on. Empty when there's nothing to vote on.</summary>
    IReadOnlyList<RelayGuessView> ToJudge,
    /// <summary>Ring for Service: this player's bell, and the answers once they've rung it; null when they aren't in the round.</summary>
    RingBellView? Bell,
    /// <summary>Best Served Witty: what this player still has to write, and their vote; null when they aren't in the round.</summary>
    WitPartView? Wit,
    /// <summary>Nobody Leaves This House: who this player is, and what they can do now; null when they aren't in the round.</summary>
    HousePartView? House,
    /// <summary>A Pinch of Truth: what this player made up, and what they believe; null when they aren't in the round.</summary>
    PinchPartView? Pinch,
    /// <summary>Somewhere Between: this player's lines with their hidden points, and their marker; null when they aren't in the round.</summary>
    BetweenPartView? Between,
    /// <summary>Crazy Eights: this player's own cards, and what they can do now; null when they aren't in the game.</summary>
    EightsHandView? Eights,
    /// <summary>Cheat: the same.</summary>
    CheatHandView? Cheat,
    /// <summary>A poker or blackjack night: whether this player can sit down, or step away. Null at any other time.</summary>
    TableSeatView? Seat,
    /// <summary>A vote for the next game: what this player gave their hearts to, or null while they haven't.</summary>
    IReadOnlyList<string>? Hearts,
    /// <summary>At the end: what they did better than on any evening before with this group.</summary>
    IReadOnlyList<RecordView> Bests);

/// <param name="Round">Sent back with every tap.</param>
/// <param name="CanSitDown">There's a chair for them from the next hand: they came late, or they had stepped away.</param>
/// <param name="AgainWith">They're out, and can come back once, with this many chips.</param>
/// <param name="CanStepAway">They're at the table.</param>
/// <param name="Coming">They've said so, and get cards with the next hand.</param>
/// <param name="Place">They're out for good, and that's where they came in. It can still get better: those who are left may leave.</param>
public sealed record TableSeatView(int Round, bool CanSitDown, int? AgainWith, bool CanStepAway, bool Coming, int? Place);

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

/// <summary>
/// A round of Blend In on the TV. It says nothing about who the impostor is, or which word is the secret, until
/// <see cref="Result"/> does: the word itself only once the impostor has had their try.
/// </summary>
/// <param name="Turn">Sent back with every clue.</param>
/// <param name="Speaker">Whose turn it is to give a clue.</param>
/// <param name="CluesLeft">Clues still to come, this one included.</param>
/// <param name="Seats">In the order they give clues.</param>
public sealed record BlendView(BlendStage Stage, int Turn, DateTimeOffset? Deadline, string Topic, IReadOnlyList<string> Words,
    IReadOnlyList<BlendSeatView> Seats, IReadOnlyList<BlendClueView> Clues, Guid? Speaker, int CluesLeft, BlendResultView? Result);

/// <param name="Done">Has voted. Never for whom.</param>
public sealed record BlendSeatView(Guid SeatId, string Name, bool Done);

/// <param name="Text">Null when they ran out of time, or the host has hidden it.</param>
public sealed record BlendClueView(int Turn, Guid SeatId, string Name, string? Text, bool Hidden);

/// <summary>Once the vote is in. The word, the guess and the outcome come after a caught impostor's try.</summary>
public sealed record BlendResultView(Guid Impostor, string ImpostorName, IReadOnlyList<BlendVoteView> Votes, BlendOutcome? Outcome,
    string? Word, string? Guess, IReadOnlyDictionary<Guid, int> Points);

public sealed record BlendVoteView(string From, Guid For, string ForName);

/// <param name="Word">The secret word, or null for the impostor.</param>
/// <param name="Vote">Who this player voted for, for their own phone only.</param>
public sealed record BlendCardView(int Round, int Turn, bool Impostor, string? Word, bool CanClue, bool CanVote, bool CanGuess, Guid? Vote);

/// <summary>
/// A round of Slip-Up on the TV, which the guessers are looking at: the phrase being described isn't in it, only that
/// there is one. Phrases that are done with are.
/// </summary>
/// <param name="Turn">Which turn it is, from 0: sent back with every tap.</param>
/// <param name="Card">Which phrase of the turn it is, from 1: sent back with every tap.</param>
/// <param name="PausedSeconds">What's left on the clock while it stands still.</param>
/// <param name="Rule">This turn's, on top of no "um".</param>
/// <param name="Cards">This turn's phrases that are done with. Between turns, the last one's.</param>
/// <param name="CardsBy">Who described those.</param>
/// <param name="CutShort">Too few people were left to play on.</param>
public sealed record SlipView(SlipStage Stage, int Turn, int TurnCount, int Card, DateTimeOffset? Deadline, int? PausedSeconds, string? Rule,
    SlipPersonView? Describer, SlipPersonView? BuzzedBy, IReadOnlyList<SlipSideView> Sides, IReadOnlyList<SlipCardView> Cards, string? CardsBy, bool CutShort);

public sealed record SlipPersonView(Guid SeatId, string Name);

/// <param name="Team">It's a team, and not one player on their own.</param>
public sealed record SlipSideView(string Name, bool Team, int Points, IReadOnlyList<SlipSeatView> Seats);

/// <param name="Role">In this turn. Null once the round is over.</param>
/// <param name="Points">Once the round is over: what it gave them.</param>
public sealed record SlipSeatView(Guid SeatId, string Name, SlipRole? Role, int? Points);

public sealed record SlipCardView(string Phrase, SlipCardResult Result);

/// <param name="Phrase">For whoever describes it, and for the buzzers, who have to know which words are out. Never for a guesser.</param>
public sealed record SlipPartView(int Round, SlipRole Role, string? Phrase, int SkipsLeft);

/// <summary>
/// A round of Mind the Butler on the TV, which everyone who's guessing is looking at: a door says what's behind it once
/// it's open, or once the round is over.
/// </summary>
/// <param name="Turn">Which turn it is, from 0: sent back with every tap.</param>
/// <param name="TurnsLeft">Playing together: this one and the ones to come.</param>
/// <param name="Up">The side whose turn it is, by its place in <paramref name="Sides"/>.</param>
/// <param name="Clues">This turn's is the last one while doors are being opened.</param>
/// <param name="Opened">Doors opened this turn: sent back with every tap.</param>
/// <param name="Needed">How many have to point at a door before it can be opened.</param>
/// <param name="Winner">The team that won, once it's over. Playing together there isn't one.</param>
public sealed record ButlerView(ButlerStage Stage, bool Together, int Turn, int? TurnsLeft, int Up, DateTimeOffset? Deadline,
    IReadOnlyList<ButlerSideView> Sides, IReadOnlyList<DoorView> Doors, IReadOnlyList<ButlerClueView> Clues,
    int Opened, int Needed, ButlerOutcome? Outcome, int? Winner);

/// <param name="Ready">Who gives the clues has said yes.</param>
/// <param name="Left">Doors it still has to find.</param>
public sealed record ButlerSideView(string Name, Guid ClueGiver, bool Ready, int Left, IReadOnlyList<ButlerSeatView> Seats);

/// <param name="Pointing">The number of the door they're pointing at, or -1 for stopping here.</param>
/// <param name="Points">Once the round is over: what it gave them.</param>
public sealed record ButlerSeatView(Guid SeatId, string Name, int? Pointing, int? Points);

/// <param name="Kind">What's behind it, or null while nobody may know.</param>
/// <param name="Side">Whose it is, under the same condition.</param>
public sealed record DoorView(string Word, bool Open, DoorKind? Kind, int? Side);

public sealed record ButlerClueView(int Turn, int Side, string? Text, int Count, int Found, bool Hidden);

/// <param name="Asked">They're asked to give the clues, and the floor plan is theirs when they say yes.</param>
/// <param name="Plan">The doors they know about: all of them for who gives a team's clues, and none for the others. Playing together, their own.</param>
/// <param name="CanOpen">Enough people are pointing at what they're pointing at.</param>
public sealed record ButlerPartView(int Round, ButlerRole Role, bool Asked, IReadOnlyList<KnownDoorView> Plan, bool CanOpen);

/// <param name="Door">Its number on the board, from 0.</param>
public sealed record KnownDoorView(int Door, DoorKind Kind, int? Side);

/// <summary>A game of Blackjack. Everyone's cards are face up, except the house's second until the hand is settled.</summary>
/// <param name="Hands">How many the host picked, or null to keep playing until they say so.</param>
/// <param name="Last">The scores come after this hand.</param>
/// <param name="Hints">Players can ask for help with their next move.</param>
/// <param name="CardsLeft">Still in the shoe. Never which.</param>
/// <param name="House">The house's cards: only the first while people are playing.</param>
/// <param name="HouseTotal">What they come to, once they're all there to see.</param>
public sealed record BlackjackView(BlackjackStage Stage, int Hand, int? Hands, bool Last, bool Hints, int Decks, int CardsLeft, DateTimeOffset? Deadline,
    IReadOnlyList<string> House, int? HouseTotal, IReadOnlyList<BlackjackSeatView> Players, BlackjackNightView? Night);

/// <summary>A blackjack night (#196), which is scored every so many hands.</summary>
/// <param name="ToGo">Hands that still have to be settled before the next score.</param>
/// <param name="JustScored">This hand was the last of them: how they went is in <paramref name="Last"/>.</param>
public sealed record BlackjackNightView(int ToGo, bool JustScored, IReadOnlyList<BlackjackTen> Last);

/// <param name="Bot">The app plays for this chair.</param>
/// <param name="Chips">In front of them: what they've bet has left it.</param>
/// <param name="Done">Has bet, or has played, depending on the stage. Once the hand is dealt, someone without a bet is sitting it out.</param>
/// <param name="OnTheHouse">They had run out, and got a few chips to carry on with.</param>
/// <param name="Change">What the hand won or cost them, once it's settled.</param>
/// <param name="Points">Once the game is over: what it gave them. At a night of it, what it has given them so far.</param>
/// <param name="Resting">A night of it: they've stepped away.</param>
/// <param name="SoFar">A night of it: what they've won, or lost, since the last score.</param>
public sealed record BlackjackSeatView(Guid SeatId, string Name, bool Bot, int Chips, int? Bet, bool Done, bool OnTheHouse, int? Change,
    IReadOnlyList<BlackjackHandView> Hands, int? Points, bool Resting, int? SoFar);

/// <param name="Soft">An ace in it still counts as 11.</param>
public sealed record BlackjackHandView(IReadOnlyList<string> Cards, int Total, bool Soft, int Bet, bool Done, BlackjackResult? Result);

/// <param name="Step">Moves made in this hand: sent back with the next one.</param>
/// <param name="Active">Which of their hands they're deciding about, from 0; null when there's nothing to decide.</param>
public sealed record BlackjackTurnView(int Round, int Hand, int Step, bool CanBet, int LeastBet, int? Active, IReadOnlyList<BlackjackMove> Moves, bool CanGoOn);

/// <summary>A game of Poker. Nobody's own two cards are in it until they're on the table, nor any that are still to come.</summary>
/// <param name="Hands">How many the host picked, or null to keep playing until they say so.</param>
/// <param name="Last">The scores come after this hand.</param>
/// <param name="Hints">Players can ask for help with their next move.</param>
/// <param name="Board">The cards turned so far.</param>
/// <param name="Pot">Everything put in during this hand.</param>
/// <param name="Up">Whose turn it is.</param>
/// <param name="Players">In the order they sit.</param>
/// <param name="Pots">Who won what, once the hand is over.</param>
public sealed record PokerView(PokerStage Stage, int Hand, int? Hands, bool Last, bool Hints, DateTimeOffset? Deadline, int SmallBlind, int BigBlind,
    IReadOnlyList<string> Board, int Pot, Guid? Up, IReadOnlyList<PokerSeatView> Players, IReadOnlyList<PokerPotView> Pots, PokerNightView? Night);

/// <summary>A poker night (#196).</summary>
/// <param name="LevelEnds">When the blinds go up, with the first hand after that. During a break the clock stands still, and it's null.</param>
/// <param name="NextSmall">The small blind after that.</param>
/// <param name="OpenFor">How many levels latecomers can still sit down in, this one included. 0: the doors are closed.</param>
/// <param name="Arriving">Who gets cards with the next hand.</param>
/// <param name="Knockouts">Who went out in the hand that has just been played.</param>
/// <param name="Waiting">It's over, unless somebody who is out takes their second chance.</param>
/// <param name="Minutes">What the host picked for it, and <paramref name="SecondChance"/> too: another night starts from the same.</param>
public sealed record PokerNightView(int Level, DateTimeOffset? LevelEnds, int NextSmall, int OpenFor, IReadOnlyList<string> Arriving, IReadOnlyList<PokerKnockoutView> Knockouts, bool Waiting, int Minutes, bool SecondChance);

public sealed record PokerKnockoutView(string Name, IReadOnlyList<string> By);

/// <param name="Bot">The app plays for this chair.</param>
/// <param name="Bet">Put in during this betting round.</param>
/// <param name="InHand">Was dealt cards for this hand.</param>
/// <param name="Cards">Only once they're on the table.</param>
/// <param name="Shows">What those cards make with the board.</param>
/// <param name="Out">Has lost every chip.</param>
/// <param name="Points">Once the game is over: what it gave them.</param>
/// <param name="Resting">A poker night: they've stepped away, and their hands are folded for them.</param>
/// <param name="Place">A poker night: where they came in, when they're out.</param>
public sealed record PokerSeatView(Guid SeatId, string Name, bool Bot, int Chips, int Bet, bool Button, bool InHand, bool Folded, bool AllIn, bool Away,
    PokerMove? LastMove, IReadOnlyList<string>? Cards, string? Shows, int Won, bool Out, int? Points, bool Resting, int? Place);

/// <param name="Hand">What won it, or null when everyone else folded.</param>
public sealed record PokerPotView(int Chips, IReadOnlyList<Guid> Winners, string? Hand);

/// <summary>For this player's own phone only.</summary>
/// <param name="Turn">Sent back with the next move.</param>
/// <param name="Makes">What their cards make with the board so far.</param>
/// <param name="ToCall">What it costs to stay in; 0 means they can check.</param>
/// <param name="RaiseFrom">The least they can raise the bet to, and <paramref name="RaiseTo"/> the most; null when they can't.</param>
/// <param name="CanShow">The hand is over, and nobody has seen their cards.</param>
public sealed record PokerCardsView(int Round, int Hand, int Turn, IReadOnlyList<string> Cards, string? Makes, bool IsUp, int ToCall, int? RaiseFrom, int? RaiseTo,
    bool CanShow, bool CanGoOn);

/// <summary>Somebody at the table in Crazy Eights or Cheat.</summary>
/// <param name="Bot">The app plays for this chair.</param>
/// <param name="Count">How many cards they have. Which ones is their own business.</param>
/// <param name="Done">Cheat: they've let it go, or nobody waits for them.</param>
/// <param name="Against">What they've been left with so far in this game: the fewest wins.</param>
/// <param name="Added">What this hand added to it, once it's over.</param>
/// <param name="Cards">What they have left, once the hand is over.</param>
/// <param name="Points">Once the game is over: what it gave them.</param>
public sealed record CardHolderView(Guid SeatId, string Name, bool Bot, int Count, bool Done, bool Away, int Against, int? Added, IReadOnlyList<string>? Cards, int? Points);

/// <summary>A game of Crazy Eights. Nobody's cards are in it until the hand is over, nor what anybody has drawn.</summary>
/// <param name="Top">The card on the pile.</param>
/// <param name="Asked">The suit that was asked for with an eight, or null when the card on top speaks for itself.</param>
/// <param name="Stock">How many cards are left to draw.</param>
/// <param name="HasDrawn">Whoever is up has drawn a card, and can still lay one.</param>
/// <param name="WentOut">Who got rid of everything, once the hand is over; null when nobody could go on.</param>
/// <param name="Players">In the order they sit.</param>
public sealed record EightsView(EightsStage Stage, int Hand, int? Hands, bool Last, bool Hints, DateTimeOffset? Deadline, string Top, char? Asked, int Stock,
    Guid? Up, bool HasDrawn, EightsPlay? LastPlay, Guid? WentOut, IReadOnlyList<CardHolderView> Players);

/// <summary>For this player's own phone only.</summary>
/// <param name="Turn">Sent back with the next move.</param>
/// <param name="Fits">Which of their cards they can lay, when it's their turn.</param>
/// <param name="CanDraw">When it's their turn and they can't draw (any more), they can leave it at that.</param>
/// <param name="Drawn">What they've just drawn.</param>
public sealed record EightsHandView(int Round, int Hand, int Turn, IReadOnlyList<string> Cards, bool IsUp, IReadOnlyList<string> Fits, bool CanDraw, string? Drawn, bool CanGoOn);

/// <summary>A game of Cheat. What's in the pile is in nobody's view, and what was put down only once it's been turned over.</summary>
/// <param name="Turn">Sent back to go on from the turned cards.</param>
/// <param name="Rank">What the cards are supposed to be this turn, as it's printed on a card: "K".</param>
/// <param name="Pile">How many cards are on the table, without the ones that were just put down.</param>
/// <param name="Claim">What was just put down, while it can be doubted and when it has been.</param>
/// <param name="WentOut">Who got rid of everything, once the hand is over; null when it had gone on for long enough.</param>
/// <param name="Players">In the order they sit.</param>
public sealed record CheatView(CheatStage Stage, int Hand, int? Hands, bool Last, bool Hints, DateTimeOffset? Deadline, int Turn, string Rank, int Pile, Guid? Up, CheatClaimView? Claim,
    Guid? WentOut, IReadOnlyList<CardHolderView> Players);

/// <param name="Rank">What they say it is.</param>
/// <param name="Cards">What it is, and <paramref name="True"/> whether that's the same. Null until somebody doubts it.</param>
/// <param name="By">Who doubted it.</param>
/// <param name="Took">Who was wrong, and took this many cards.</param>
public sealed record CheatClaimView(Guid SeatId, string Name, string Rank, int Count, IReadOnlyList<string>? Cards, bool? True, string? By, string? Took, int TookCards);

/// <summary>For this player's own phone only.</summary>
/// <param name="Turn">Sent back with the next move.</param>
/// <param name="Rank">What they have to put down when it's their turn: now, or the next time.</param>
/// <param name="Most">How many they can put down at once.</param>
/// <param name="CanDoubt">There's something on the table they can still doubt or let go.</param>
/// <param name="CanGoOn">The cards have been turned, and they don't need to look at them any longer.</param>
public sealed record CheatHandView(int Round, int Hand, int Turn, IReadOnlyList<string> Cards, bool IsUp, string? Rank, int Most, bool CanDoubt, bool CanGoOn, bool CanStartNext);

/// <summary>A round of Ring for Service on the TV.</summary>
/// <param name="Number">Which question it is, from 0 (-1 before the first): sent back with every tap.</param>
/// <param name="Style">Whether everybody answers, or the first to ring.</param>
/// <param name="Question">All of it while it's going up, since every screen shows the words in step by itself. Once somebody rings early, only as far as it got.</param>
/// <param name="Cut">There's more to come: somebody rang before the end.</param>
/// <param name="AskedAt">When its first word went up; null when it's all there, or has stopped.</param>
/// <param name="MsPerWord">How fast the words go up.</param>
/// <param name="OpensAt">When everyone answers: the moment the answers go up. Screens wait for it by themselves, so they're all in time.</param>
/// <param name="Answers">When everyone answers: what there is to pick from, the same on every screen.</param>
/// <param name="RangBy">Who's answering. The answers are on their phone only.</param>
/// <param name="Tries">What it isn't, and who thought so.</param>
/// <param name="Answer">The right one, once it's told, with a line about it.</param>
/// <param name="GotBy">Who got it, once it's told.</param>
public sealed record RingView(RingStage Stage, RingStyle Style, int Number, int Count, string? Question, bool Cut, DateTimeOffset? AskedAt, int MsPerWord,
    DateTimeOffset? OpensAt, IReadOnlyList<RingAnswerView> Answers, DateTimeOffset? Deadline,
    Guid? RangBy, string? RangByName, IReadOnlyList<RingTryView> Tries, string? Answer, string? Note, Guid? GotBy, string? GotByName,
    IReadOnlyList<RingSeatView> Seats, bool CutShort);

/// <param name="Right">Only once it's told, like who picked it.</param>
/// <param name="Picks">The fastest first.</param>
public sealed record RingAnswerView(int Number, string Text, bool? Right, IReadOnlyList<RingPickView> Picks);

/// <param name="Ms">How long they took.</param>
public sealed record RingPickView(Guid SeatId, string Name, int Ms, int Tips);

/// <param name="Answer">Null when they ran out of time.</param>
public sealed record RingTryView(string Name, string? Answer);

/// <param name="Out">Has had their try at this question, or doesn't know it. When everyone answers: they have. Never whether it was right.</param>
/// <param name="Points">Once the round is over: what it gave them.</param>
public sealed record RingSeatView(Guid SeatId, string Name, int Tips, bool Out, int? Points);

/// <param name="Try">How many tries there have been: sent back with the ring.</param>
/// <param name="Choices">The answers to pick from: for everybody who hasn't yet, or only for whoever rang.</param>
/// <param name="Picked">When everyone answers: which one they picked.</param>
/// <param name="CanGoOn">Anyone can go on to the next question, since there's no clock to do it.</param>
public sealed record RingBellView(int Round, int Question, int Try, bool CanRing, IReadOnlyList<RingChoiceView> Choices, int? Picked, bool CanGoOn);

public sealed record RingChoiceView(int Number, string Text);

/// <summary>A round of Best Served Witty on the TV.</summary>
/// <param name="Number">Which course is being served, from 0 (-1 while everyone writes): sent back with every tap.</param>
/// <param name="Answers">To the prompt on the TV, in an order that says nothing.</param>
/// <param name="Uncontested">Only one of them had an answer, so there was no vote.</param>
/// <param name="VotesIn">How many of the voters have voted. Never who: whoever isn't a voter wrote one of the answers.</param>
public sealed record WitView(WitStage Stage, int Number, int Count, DateTimeOffset? Deadline, string? Prompt, IReadOnlyList<WitAnswerView> Answers, bool Uncontested,
    int VotesIn, int Voters, IReadOnlyList<WitSeatView> Seats, bool CutShort);

/// <param name="Text">Null when the host has hidden it, or they had nothing to say.</param>
/// <param name="Blank">They had nothing to say. Only told with the names.</param>
/// <param name="By">Who wrote it, and what it got, once the votes are counted.</param>
public sealed record WitAnswerView(int Number, string? Text, bool Hidden, bool Blank, string? By, int? Laughs);

/// <param name="Done">While everyone is writing: they've answered all of theirs.</param>
/// <param name="Points">Once the round is over: what it gave them.</param>
public sealed record WitSeatView(Guid SeatId, string Name, bool Done, int Laughs, int? Points);

/// <param name="ToWrite">This player's prompts without an answer yet. Nobody else knows who got which.</param>
/// <param name="Prompts">How many they got in all.</param>
/// <param name="Mine">Which answer on the TV is theirs.</param>
/// <param name="Vote">What they voted for.</param>
/// <param name="CanGoOn">Anyone can go on from the result, since there's no clock to do it.</param>
public sealed record WitPartView(int Round, IReadOnlyList<WitPromptView> ToWrite, int Prompts, int? Mine, bool CanVote, int? Vote, bool CanGoOn);

public sealed record WitPromptView(int Course, string Prompt);

/// <summary>A round of A Pinch of Truth on the TV.</summary>
/// <param name="Number">Which question it is, from 0: sent back with every tap.</param>
/// <param name="Options">Once everyone has written: what there is to pick from.</param>
/// <param name="Note">Once it's told: one more true thing about it.</param>
/// <param name="CutShort">It stopped early, because there weren't two people left.</param>
public sealed record PinchView(PinchStage Stage, int Number, int Count, DateTimeOffset? Deadline, string? Question, IReadOnlyList<PinchOptionView> Options, string? Note,
    IReadOnlyList<PinchSeatView> Seats, bool CutShort);

/// <param name="Text">Null while the host has it hidden.</param>
/// <param name="True">Only once it's told.</param>
/// <param name="By">Once it's told: who made it up. Empty for the truth, and for the house's own.</param>
/// <param name="Believers">Once it's told: who picked it.</param>
public sealed record PinchOptionView(int Number, string? Text, bool Hidden, bool? True, IReadOnlyList<string> By, IReadOnlyList<string> Believers);

/// <param name="Done">They've written, or picked.</param>
/// <param name="Pinches">What they've collected so far.</param>
/// <param name="Points">Once the round is over: what it gave them.</param>
public sealed record PinchSeatView(Guid SeatId, string Name, bool Done, int Pinches, int? Points);

/// <param name="Wrote">What they made up for this question.</param>
/// <param name="Mine">Which of the options is theirs, and so can't be picked.</param>
/// <param name="CanGoOn">Anyone can go on once it's told, since there's no clock to do it.</param>
public sealed record PinchPartView(int Round, bool CanWrite, string? Wrote, int? Mine, bool CanPick, int? Pick, bool CanGoOn);

/// <summary>A round of Somewhere Between on the TV.</summary>
/// <param name="Number">Which turn it is, from 0 (-1 while everyone writes): sent back with every tap.</param>
/// <param name="Near">How far from the point a marker can be for 4 marks, 3, 2 and 1.</param>
/// <param name="Best">For two, who play together: all the marks there were to get.</param>
/// <param name="CutShort">It stopped early, because there weren't two people left.</param>
public sealed record BetweenView(BetweenStage Stage, int Number, int Count, DateTimeOffset? Deadline, BetweenTurnView? Turn, IReadOnlyList<int> Near,
    IReadOnlyList<BetweenSeatView> Seats, int? Best, bool CutShort);

/// <param name="Clue">Null while the host has it hidden.</param>
/// <param name="Point">Where it was, from 0 to 100: only once it's shown, like everything after it.</param>
/// <param name="ForClue">What the clue was worth to whoever gave it.</param>
public sealed record BetweenTurnView(Guid SeatId, string Name, string Left, string Right, string? Clue, bool Hidden, int? Point, int? ForClue, IReadOnlyList<BetweenMarkerView> Markers);

public sealed record BetweenMarkerView(Guid SeatId, string Name, int At, int Marks);

/// <param name="Done">They've written all of theirs, or put their marker down.</param>
/// <param name="Marks">What they've collected so far.</param>
/// <param name="Points">Once the round is over: what it gave them.</param>
public sealed record BetweenSeatView(Guid SeatId, string Name, bool Done, int Marks, int? Points);

/// <param name="ToWrite">This player's lines without a clue yet.</param>
/// <param name="Lines">How many they got in all.</param>
/// <param name="Point">While their own clue is on the TV: where its point is.</param>
/// <param name="Marker">Where they put theirs.</param>
/// <param name="CanGoOn">Anyone can go on once it's shown, since there's no clock to do it.</param>
public sealed record BetweenPartView(int Round, IReadOnlyList<BetweenLineView> ToWrite, int Lines, int? Point, bool CanPlace, int? Marker, bool CanGoOn);

public sealed record BetweenLineView(int Turn, string Left, string Right, int Point);

/// <summary>A game of Nobody Leaves This House on the TV: only what everybody in the room may know.</summary>
/// <param name="Night">Which night it is, or the day after it, from 1: sent back with every tap.</param>
/// <param name="Nights">How many the storm lasts.</param>
/// <param name="Loot">What has gone missing so far.</param>
/// <param name="Culprits">How many there were at the start.</param>
/// <param name="Tapped">How many have tapped a name tonight, out of everyone upstairs. Never who.</param>
/// <param name="News">What the last night brought. By day, until the next night.</param>
/// <param name="Sent">Who the vote sent to the cellar, with the verdict. Null when they couldn't agree.</param>
public sealed record HouseView(HouseStage Stage, string House, string Why, int Night, int Nights, DateTimeOffset? Deadline, IReadOnlyList<string> Loot, int Culprits,
    int Tapped, int Upstairs, HouseNewsView? News, IReadOnlyList<HouseSeatView> Seats, HouseSentView? Sent, HouseOutcome? Outcome);

/// <param name="Taken">Who was found in the cellar, and what they were.</param>
/// <param name="Suspects">Whom the guests suspected most.</param>
public sealed record HouseNewsView(string Line, string? Taken, HousePart? Part, IReadOnlyList<string> Suspects);

/// <param name="Part">What they were. Only for somebody in the cellar, and for everyone once it's over.</param>
/// <param name="Ready">Before the first night: they've read their card, and how it goes.</param>
/// <param name="Voted">By day: they've voted. For whom comes with the verdict.</param>
/// <param name="Vote">With the verdict: the name they voted for, or "nobody".</param>
/// <param name="Knock">From the cellar: whom they suspect.</param>
/// <param name="Points">Once the round is over: what it gave them.</param>
public sealed record HouseSeatView(Guid SeatId, string Name, HousePart? Part, bool InCellar, bool Ready, bool Voted, string? Vote, string? Knock, int? Points);

public sealed record HouseSentView(string Name, HousePart Part);

/// <param name="Practice">What they tap tonight does nothing yet.</param>
/// <param name="Partners">For a culprit: who's in it with them.</param>
/// <param name="Findings">For the inspector: what they've found out.</param>
/// <param name="Saved">For the housekeeper: who'd be in the cellar without them.</param>
/// <param name="CanReady">Before the first night: they haven't said yet that they've read this.</param>
/// <param name="Tapped">Whom they tapped tonight.</param>
/// <param name="NotTonight">For the housekeeper: whom they can't sit with again.</param>
/// <param name="CanGoOn">Anyone can go on from the verdict, since there's no clock to do it.</param>
public sealed record HousePartView(int Round, int Night, HousePart Part, bool Practice, IReadOnlyList<string> Partners, IReadOnlyList<HouseFindingView> Findings, IReadOnlyList<string> Saved,
    bool CanReady, bool CanTap, Guid? Tapped, Guid? NotTonight, bool CanVote, bool CanKnock, Guid? Knock, bool CanGoOn);

public sealed record HouseFindingView(int Night, string Name, bool Culprit);

/// <summary>The evening's recap (#167). No seats, no codes: nothing that leads back to the party.</summary>
/// <param name="Players">Best first.</param>
/// <param name="Keepsakes">What the host left on the page. Their own preview has the rest too, marked as not shown.</param>
public sealed record ParlorRecapView(ContentRating Rating, IReadOnlyList<ParlorRecapPlayer> Players, IReadOnlyList<ParlorRecapRound> Rounds, IReadOnlyList<KeepsakeView> Keepsakes, IReadOnlyList<RecapTitleView> Titles);

/// <summary>What somebody went home with (#196).</summary>
public sealed record RecapTitleView(string Name, string Icon, string Title, string Why);

/// <param name="Place">From 1. Equal scores share one.</param>
/// <param name="RoundsWon">Shared wins included.</param>
public sealed record ParlorRecapPlayer(string Name, string? PhotoUrl, int Score, int Place, int RoundsWon);

public sealed record ParlorRecapRound(int Number, string Game, string Icon, IReadOnlyList<string> Winners, IReadOnlyList<Moment> Moments);

/// <summary>A drawing, or something someone said, with what it was about.</summary>
public sealed record KeepsakeView(int Id, int Round, string Game, string Icon, string By, string Title, Drawing? Drawing, string? Text, string? Foot, bool Shown);
