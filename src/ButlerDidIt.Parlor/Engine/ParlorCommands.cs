using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>Something a person (or the clock) does. Every command carries the time it happened.</summary>
public abstract record ParlorCommand(DateTimeOffset Now);

public sealed record AddParlorPlayer(DateTimeOffset Now, Guid SeatId, string Name, bool IsHost, bool IsLocal) : ParlorCommand(Now);
public sealed record RemoveParlorPlayer(DateTimeOffset Now, Guid SeatId) : ParlorCommand(Now);
public sealed record SetParlorPlayerPhoto(DateTimeOffset Now, Guid SeatId, string? PhotoUrl) : ParlorCommand(Now);

/// <summary>The clock: closes a step whose time is up.</summary>
public sealed record ParlorTick(DateTimeOffset Now) : ParlorCommand(Now);

/// <summary>The host starts a round, of any game, whenever no other round is going.</summary>
/// <param name="Table">For the card games. Without it they're played the usual way.</param>
/// <param name="Bells">For Ring for Service: who gets to answer.</param>
/// <param name="Without">Whose phone is away: they sit this one out, and keep their seat and their points.</param>
/// <param name="Explain">When this game hasn't been played tonight, everybody reads how it goes first (#191). It's dealt once they all have.</param>
public sealed record StartRound(DateTimeOffset Now, string GameId, Pace Pace, CardTable? Table = null, RingStyle Bells = RingStyle.Everyone, IReadOnlyList<Guid>? Without = null, bool Explain = false) : ParlorCommand(Now);

/// <summary>A player has read how it goes. Everybody has: the round begins.</summary>
/// <param name="Round">The round it's for, so a late tap doesn't count for the next game's.</param>
public sealed record HaveReadRules(DateTimeOffset Now, Guid SeatId, int Round) : ParlorCommand(Now);

/// <summary>The host doesn't wait for the last ones to have read it.</summary>
public sealed record BeginAnyway(DateTimeOffset Now, int Round) : ParlorCommand(Now);

/// <summary>The host would rather play something else, now that they've read it. Nothing has been dealt, so nothing is lost.</summary>
public sealed record PickAnotherGame(DateTimeOffset Now, int Round) : ParlorCommand(Now);

/// <summary>The host goes on without somebody who's gone quiet, for the rest of this round. Unlike leaving, it costs them nothing else.</summary>
public sealed record SitOut(DateTimeOffset Now, Guid SeatId) : ParlorCommand(Now);

/// <summary>The host lets the room vote for the next game (#196), follows the programme, or picks it themselves. Asked for a vote again: another one.</summary>
public sealed record PickNextBy(DateTimeOffset Now, NextBy By) : ParlorCommand(Now);

/// <summary>A player's hearts for the games they'd like next. None at all: they don't mind.</summary>
public sealed record GiveHearts(DateTimeOffset Now, Guid SeatId, int Number, IReadOnlyList<string> Games) : ParlorCommand(Now);

/// <summary>The host doesn't wait for the last votes.</summary>
public sealed record CountHearts(DateTimeOffset Now, int Number) : ParlorCommand(Now);

/// <summary>The host says how long there is, and gets a line-up for it. Asked again: another one, for what's still to come.</summary>
public sealed record PlanEvening(DateTimeOffset Now, int Minutes, Pace Pace) : ParlorCommand(Now);

/// <summary>Another game instead of this one.</summary>
public sealed record SwapPlanned(DateTimeOffset Now, int Id, Pace Pace) : ParlorCommand(Now);

/// <summary>The host takes this one off the programme.</summary>
public sealed record DropPlanned(DateTimeOffset Now, int Id) : ParlorCommand(Now);

/// <summary>The host changes which of their own decks is dealt first, or goes back to ours (null), between rounds.</summary>
public sealed record UseDeck(DateTimeOffset Now, PersonalDeck? Deck) : ParlorCommand(Now);

/// <summary>The host ends the evening. The scores stay on the screens.</summary>
public sealed record EndEvening(DateTimeOffset Now) : ParlorCommand(Now);

/// <summary>Which season tonight's scores count for (#167), or none. Any time, also once the evening is over: people often think of it only then.</summary>
public sealed record UseSeason(DateTimeOffset Now, Guid? SeasonId) : ParlorCommand(Now);

/// <summary>The host puts a drawing or an answer on the recap, or takes it off.</summary>
public sealed record KeepOnRecap(DateTimeOffset Now, int Id, bool Shown) : ParlorCommand(Now);

/// <summary>Deletes what the recap doesn't show, or everything guests drew and wrote. Some weeks after the evening, so what the butler said goes too.</summary>
public sealed record ForgetKeepsakes(DateTimeOffset Now, bool All) : ParlorCommand(Now);

/// <summary>The butler hosts the evening (#168), or stops. Any time.</summary>
public sealed record UseAiHost(DateTimeOffset Now, bool On, bool Voice) : ParlorCommand(Now);

/// <summary>What the butler says about a moment, with its recording when it has one. Dropped when the moment has passed.</summary>
public sealed record SayLine(DateTimeOffset Now, int CueId, string Text, string? AudioUrl = null) : ParlorCommand(Now);

/// <summary>Passes over the moments before this one: nobody wants to hear about the last round in the middle of the next.</summary>
public sealed record SkipCues(DateTimeOffset Now, int BeforeCueId) : ParlorCommand(Now);

/// <summary>The host calls time early. Phones send what they have, as they do when the clock runs out.</summary>
public sealed record CallTime(DateTimeOffset Now) : ParlorCommand(Now);

// ---- Doodle Relay

/// <summary>
/// A player hands in their page. It says which round and step it's for: a phone can send it just as the time runs
/// out, and a page for a step that's over is dropped rather than landing on the next pad.
/// </summary>
public sealed record HandInPage(DateTimeOffset Now, Guid SeatId, int Round, int Step, Drawing? Drawing, string? Text) : ParlorCommand(Now);

/// <summary>
/// Turn to the next page, or the next pad after the last one. From the TV (<paramref name="SeatId"/> is null) or the
/// phone of whoever's pad it is. It names the page it was turned from, so two taps at once turn one page.
/// </summary>
public sealed record TurnPage(DateTimeOffset Now, Guid? SeatId, int Pad, int Shown) : ParlorCommand(Now);

/// <summary>Whoever started the pad picks the page they liked best, and its author gets a star.</summary>
public sealed record PickFavorite(DateTimeOffset Now, Guid SeatId, int Pad, int Page) : ParlorCommand(Now);

/// <summary>A player says which guesses on the open pad were right, all in one go (#174). <paramref name="Right"/> lists their pages: empty for none.</summary>
public sealed record JudgeGuesses(DateTimeOffset Now, Guid SeatId, int Round, int Pad, IReadOnlyList<int> Right) : ParlorCommand(Now);

/// <summary>The host doesn't wait for the last votes. Not the same tap as turning to the next pad: doing both at once would skip the result.</summary>
public sealed record CountGuesses(DateTimeOffset Now, int Round, int Pad) : ParlorCommand(Now);

/// <summary>The host hides a page from every screen, or shows it again.</summary>
public sealed record HidePage(DateTimeOffset Now, int Pad, int Page, bool Hidden) : ParlorCommand(Now);

// ---- Flock Together. Like Doodle Relay's, each says which question it's about, so a late one can't land on the next.

/// <summary>A player answers the question.</summary>
public sealed record HandInAnswer(DateTimeOffset Now, Guid SeatId, int Round, int Question, string? Text) : ParlorCommand(Now);

/// <summary>The host says two flocks mean the same thing ("puppy" and "dog").</summary>
public sealed record MergeFlocks(DateTimeOffset Now, int Question, int From, int Into) : ParlorCommand(Now);

/// <summary>The host takes a put-together flock apart again.</summary>
public sealed record SplitFlock(DateTimeOffset Now, int Question, int Flock) : ParlorCommand(Now);

/// <summary>The host is happy with the flocks: count them.</summary>
public sealed record CountFlocks(DateTimeOffset Now, int Question) : ParlorCommand(Now);

/// <summary>On to the next question, or to the scores after the last.</summary>
public sealed record NextQuestion(DateTimeOffset Now, int Question) : ParlorCommand(Now);

/// <summary>The host hides a flock's answer from every screen, or shows it again. It still counts.</summary>
public sealed record HideFlock(DateTimeOffset Now, int Question, int Flock, bool Hidden) : ParlorCommand(Now);

// ---- Blend In. The turn goes up with every clue, so a tap that comes too late can't land on the next one.

/// <summary>A player gives their one-word clue.</summary>
public sealed record GiveClue(DateTimeOffset Now, Guid SeatId, int Round, int Turn, string? Text) : ParlorCommand(Now);

/// <summary>A player votes for who they think the impostor is.</summary>
public sealed record CastVote(DateTimeOffset Now, Guid SeatId, int Round, Guid For) : ParlorCommand(Now);

/// <summary>A caught impostor's one try at the secret word.</summary>
public sealed record GuessWord(DateTimeOffset Now, Guid SeatId, int Round, string Word) : ParlorCommand(Now);

/// <summary>The host hides a clue from every screen, or shows it again.</summary>
public sealed record HideClue(DateTimeOffset Now, int Round, int Turn, bool Hidden) : ParlorCommand(Now);

// ---- Mind the Butler. Taps say which turn they're about, and how many doors were open in it.

/// <summary>Someone who was asked to give the clues says yes. Only now do they see the floor plan.</summary>
public sealed record TakeFloorPlan(DateTimeOffset Now, Guid SeatId, int Round) : ParlorCommand(Now);

/// <summary>They'd rather guess: the next one in their team is asked. Said by themselves, or by the host for someone who isn't looking.</summary>
public sealed record PassFloorPlan(DateTimeOffset Now, Guid SeatId, int Round) : ParlorCommand(Now);

/// <summary>A clue: one word, and how many doors it's about.</summary>
public sealed record GiveDoorClue(DateTimeOffset Now, Guid SeatId, int Round, int Turn, string? Text, int Count) : ParlorCommand(Now);

/// <summary>A player points at a door, or at stopping here (<see cref="MindTheButler.Stop"/>), for everyone to see.</summary>
public sealed record PointAtDoor(DateTimeOffset Now, Guid SeatId, int Round, int Turn, int Opened, int Door) : ParlorCommand(Now);

/// <summary>One of those pointing at it opens the door, or stops here, once enough of them are.</summary>
public sealed record OpenDoor(DateTimeOffset Now, Guid SeatId, int Round, int Turn, int Opened, int Door) : ParlorCommand(Now);

/// <summary>The host hides a clue from every screen, or shows it again.</summary>
public sealed record HideDoorClue(DateTimeOffset Now, int Round, int Turn, bool Hidden) : ParlorCommand(Now);

// ---- The card games. Every tap says which hand it's for, and which move in it, so a double tap counts once.

/// <summary>Blackjack: a player puts their chips down.</summary>
public sealed record PlaceBet(DateTimeOffset Now, Guid SeatId, int Round, int Hand, int Chips) : ParlorCommand(Now);

/// <summary>Blackjack: a player plays their hand.</summary>
public sealed record PlayHand(DateTimeOffset Now, Guid SeatId, int Round, int Hand, int Step, BlackjackMove Move) : ParlorCommand(Now);

/// <summary>Poker: whoever is up folds, checks, calls, or raises the bet to <paramref name="To"/> chips.</summary>
public sealed record MakePokerMove(DateTimeOffset Now, Guid SeatId, int Round, int Turn, PokerMove Move, int To = 0) : ParlorCommand(Now);

/// <summary>Poker: a player shows their cards once the hand is over, though nobody made them.</summary>
public sealed record ShowCards(DateTimeOffset Now, Guid SeatId, int Round, int Hand) : ParlorCommand(Now);

/// <summary>Crazy Eights: whoever is up lays a card. With an eight, <paramref name="Suit"/> is what they ask for.</summary>
public sealed record LayCard(DateTimeOffset Now, Guid SeatId, int Round, int Turn, string Card, char? Suit = null) : ParlorCommand(Now);

/// <summary>Crazy Eights: whoever is up draws a card; or leaves it at that, after drawing one.</summary>
public sealed record DrawOrPass(DateTimeOffset Now, Guid SeatId, int Round, int Turn) : ParlorCommand(Now);

/// <summary>Cheat: whoever is up puts these face down, and it's as if they'd said what they're supposed to be.</summary>
public sealed record PutDown(DateTimeOffset Now, Guid SeatId, int Round, int Turn, IReadOnlyList<string> Cards) : ParlorCommand(Now);

/// <summary>Cheat: somebody says "Cheat!", or lets it go.</summary>
public sealed record DoubtIt(DateTimeOffset Now, Guid SeatId, int Round, int Turn, bool Cheat) : ParlorCommand(Now);

/// <summary>All of them: the host makes this hand the last one.</summary>
public sealed record LastHand(DateTimeOffset Now, int Round) : ParlorCommand(Now);

/// <summary>All of them: the host wants a break after this hand (#196), or changes their mind, or calls everybody back.</summary>
public sealed record CallBreak(DateTimeOffset Now, int Round, bool On) : ParlorCommand(Now);

/// <summary>A poker or blackjack night: a player sits down with the next hand, late, or back from a break of their own, or with their second chance.</summary>
public sealed record SitDown(DateTimeOffset Now, Guid SeatId, int Round) : ParlorCommand(Now);

/// <summary>A poker or blackjack night: a player steps away from the table for a while. Nobody waits for them, and their chips stay.</summary>
public sealed record StepAway(DateTimeOffset Now, Guid SeatId, int Round) : ParlorCommand(Now);

/// <summary>All of them: everyone has seen how the hand went, on to the next. By a player (a seat), or by the host from the TV (null).</summary>
public sealed record NextHand(DateTimeOffset Now, Guid? SeatId, int Round, int Hand) : ParlorCommand(Now);

// ---- Ring for Service. Everything says which question it's about, and a ring how many tries there have been.

/// <summary>A player rings their bell.</summary>
public sealed record RingBell(DateTimeOffset Now, Guid SeatId, int Round, int Question, int Try) : ParlorCommand(Now);

/// <summary>A player picks one of the answers: everyone does, or whoever rang.</summary>
/// <param name="Ms">How long they took, by their own phone. Only when everyone answers.</param>
public sealed record AnswerRing(DateTimeOffset Now, Guid SeatId, int Round, int Question, int Choice, int? Ms = null) : ParlorCommand(Now);

/// <summary>A player doesn't know it. When nobody else can ring either, there's nothing to wait for.</summary>
public sealed record PassQuestion(DateTimeOffset Now, Guid SeatId, int Round, int Question) : ParlorCommand(Now);

// ---- Best Served Witty. A course is one prompt with its answers.

/// <summary>A player answers one of their prompts. Empty: nothing came to mind.</summary>
public sealed record ServeWit(DateTimeOffset Now, Guid SeatId, int Round, int Course, string? Text) : ParlorCommand(Now);

/// <summary>A player votes for the answer that made them laugh.</summary>
public sealed record LaughAt(DateTimeOffset Now, Guid SeatId, int Round, int Course, int Answer) : ParlorCommand(Now);

/// <summary>The host takes an answer off every screen, or puts it back.</summary>
public sealed record HideWit(DateTimeOffset Now, int Round, int Course, int Answer, bool Hidden) : ParlorCommand(Now);

// ---- A Pinch of Truth. Everything says which question it's about.

/// <summary>A player makes up an answer. Nothing in it: nothing came to mind.</summary>
public sealed record MakeUp(DateTimeOffset Now, Guid SeatId, int Round, int Question, string? Text) : ParlorCommand(Now);

/// <summary>A player picks the answer they believe.</summary>
public sealed record Believe(DateTimeOffset Now, Guid SeatId, int Round, int Question, int Option) : ParlorCommand(Now);

/// <summary>The host takes an answer off every screen, or puts it back.</summary>
public sealed record HideFib(DateTimeOffset Now, int Round, int Question, int Option, bool Hidden) : ParlorCommand(Now);

// ---- Somewhere Between. A turn is one line with its clue.

/// <summary>A player's clue for one of their own lines. Nothing in it: nothing came to mind.</summary>
public sealed record DescribePoint(DateTimeOffset Now, Guid SeatId, int Round, int Turn, string? Text) : ParlorCommand(Now);

/// <summary>A player puts their marker on the line, from 0 to 100.</summary>
public sealed record PlaceMarker(DateTimeOffset Now, Guid SeatId, int Round, int Turn, int At) : ParlorCommand(Now);

/// <summary>The host takes the clue off every screen, or puts it back.</summary>
public sealed record HidePointClue(DateTimeOffset Now, int Round, int Turn, bool Hidden) : ParlorCommand(Now);

// ---- Nobody Leaves This House. Everything says which night it's about, or the day after it.

/// <summary>A player has read their card, and how the game goes. When everyone has, the first night begins.</summary>
public sealed record HaveReadCard(DateTimeOffset Now, Guid SeatId, int Round) : ParlorCommand(Now);

/// <summary>A player taps a name at night. What it does depends on their part.</summary>
public sealed record TapName(DateTimeOffset Now, Guid SeatId, int Round, int Night, Guid Target) : ParlorCommand(Now);

/// <summary>A player votes for who goes to the cellar. Null: nobody, today.</summary>
public sealed record VoteToCellar(DateTimeOffset Now, Guid SeatId, int Round, int Night, Guid? Target) : ParlorCommand(Now);

/// <summary>Somebody in the cellar says who they suspect.</summary>
public sealed record KnockFor(DateTimeOffset Now, Guid SeatId, int Round, int Night, Guid Target) : ParlorCommand(Now);

// ---- Shared by the games that go from one question to the next by themselves.

/// <summary>On from the result that's on the TV: by the host (null), or without a clock by any player (a seat).</summary>
/// <param name="Number">Which question, course or clue it's the result of.</param>
public sealed record GoOn(DateTimeOffset Now, Guid? SeatId, int Round, int Number) : ParlorCommand(Now);

// ---- Slip-Up. Taps say which turn and phrase they're about: a buzz that lands after "Got it" isn't about the next one.

/// <summary>The clock starts: by whoever is up (a seat), or by the host from the TV (null).</summary>
public sealed record BeginTurn(DateTimeOffset Now, Guid? SeatId, int Round, int Turn) : ParlorCommand(Now);

/// <summary>Whoever is describing moves on: their team guessed it, or they'd rather skip it.</summary>
public sealed record PhraseDone(DateTimeOffset Now, Guid SeatId, int Round, int Turn, int Card, bool Guessed) : ParlorCommand(Now);

/// <summary>Someone heard a slip.</summary>
public sealed record Buzz(DateTimeOffset Now, Guid SeatId, int Round, int Turn, int Card) : ParlorCommand(Now);

/// <summary>Was it a slip? Settled by whoever described (yes), whoever buzzed (no), or the host (null: either).</summary>
public sealed record SettleBuzz(DateTimeOffset Now, Guid? SeatId, int Round, int Turn, int Card, bool Slip) : ParlorCommand(Now);
