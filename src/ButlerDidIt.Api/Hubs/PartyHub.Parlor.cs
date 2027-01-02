using ButlerDidIt.Api.Parlor;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;
using Microsoft.AspNetCore.SignalR;

namespace ButlerDidIt.Api.Hubs;

/// <summary>
/// Parlor-game actions (#156). Like the other games', player actions use the caller's seat token and host controls check
/// the signed-in host. Each goes through <see cref="ButlerDidIt.Api.Parlor.ParlorService"/>, which refuses parties of
/// another kind.
/// </summary>
public sealed partial class PartyHub
{
    /// <summary>The host starts a round: which game, and how long everyone gets.</summary>
    public async Task ParlorStart(string code, string gameId, Pace pace)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new StartRound(now, gameId, pace));
    }

    /// <summary>
    /// The host starts a round with everything there is to choose: the card games' table (#173, #181), who gets to answer in
    /// Ring for Service (#186), who sits it out because their phone is away (#188), and whether it's explained first (#191).
    /// </summary>
    public async Task ParlorStartWith(string code, string gameId, Pace pace, RoundChoices choices)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new StartRound(now, gameId, pace, choices.Table, choices.Bells, choices.Without, choices.Explain));
    }

    /// <summary>A player has read how the next game goes (#191). It begins when everybody has.</summary>
    public async Task ParlorHaveRead(int round)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new HaveReadRules(now, seatId, round));
    }

    /// <summary>The host starts it without waiting for the last ones to have read it.</summary>
    public async Task ParlorBeginAnyway(string code, int round)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new BeginAnyway(now, round));
    }

    /// <summary>The host goes back to the picker, now that they've read how it goes.</summary>
    public async Task ParlorPickAnother(string code, int round)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new PickAnotherGame(now, round));
    }

    /// <summary>The host goes on without somebody whose phone is away, until this round is over (#188).</summary>
    public async Task ParlorSitOut(string code, Guid seatId)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new SitOut(now, seatId));
    }

    // ------------------------------------------------------------------ who picks what's next (#196)

    /// <summary>The host picks the games, or everybody votes, or there's a programme. Picking the vote again opens another.</summary>
    public async Task ParlorPickNextBy(string code, NextBy by)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new PickNextBy(now, by));
    }

    /// <summary>A player gives their hearts to the games they'd like next. None: they don't mind.</summary>
    public async Task ParlorHearts(int vote, List<string> games)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new GiveHearts(now, seatId, vote, games));
    }

    /// <summary>The host counts the hearts that are in, without waiting for the rest.</summary>
    public async Task ParlorCountHearts(string code, int vote)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new CountHearts(now, vote));
    }

    /// <summary>A programme for the time they have, or another one for what's left of the evening.</summary>
    public async Task ParlorPlan(string code, int minutes, Pace pace)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new PlanEvening(now, minutes, pace));
    }

    /// <summary>The host would rather have another game there.</summary>
    public async Task ParlorSwapPlanned(string code, int id, Pace pace)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new SwapPlanned(now, id, pace));
    }

    /// <summary>The host takes a game off the programme.</summary>
    public async Task ParlorDropPlanned(string code, int id)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new DropPlanned(now, id));
    }

    /// <summary>Between rounds, the host deals from another of their own decks (#164), or from ours alone (null).</summary>
    public async Task ParlorUseDeck(string code, Guid? deckId)
    {
        var party = await RequireHostParty(code);
        PersonalDeck? deck = null;
        if (deckId is { } id) deck = await ParlorDecksOfHosts.FindAsync(db, party.HostUserId, id, Context.ConnectionAborted) ?? throw new HubException("Pick one of your own decks.");
        await parlor.ExecuteAsync(party.Id, now => new UseDeck(now, deck));
    }

    /// <summary>The host counts the evening for one of their groups' seasons (#167), or for none. Also once it's over.</summary>
    public async Task ParlorUseSeason(string code, Guid? seasonId)
    {
        var party = await RequireHostParty(code);
        await parlor.UseSeasonAsync(party.Id, seasonId, Context.ConnectionAborted);
    }

    /// <summary>The butler, the AI host (#168), hosts from now on, or stops.</summary>
    public async Task ParlorUseButler(string code, bool on)
    {
        var party = await RequireHostParty(code);
        await butler.UseAsync(party.Id, on, Context.ConnectionAborted);
    }

    /// <summary>The host ends the evening. The scores stay on the screens.</summary>
    public async Task ParlorEnd(string code)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new EndEvening(now));
    }

    /// <summary>The host calls time early. Phones hand in what they have.</summary>
    public async Task ParlorCallTime(string code)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new CallTime(now));
    }

    // ------------------------------------------------------------------ Doodle Relay

    /// <summary>The host turns the page from the TV.</summary>
    public async Task ParlorHostTurn(string code, int pad, int shown)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new TurnPage(now, null, pad, shown));
    }

    /// <summary>The host hides a page from every screen, or shows it again.</summary>
    public async Task ParlorHide(string code, int pad, int page, bool hidden)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new HidePage(now, pad, page, hidden));
    }

    public async Task ParlorHandInDrawing(int round, int step, Drawing? drawing)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new HandInPage(now, seatId, round, step, drawing, null));
    }

    public async Task ParlorHandInGuess(int round, int step, string? text)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new HandInPage(now, seatId, round, step, null, text));
    }

    /// <summary>Whoever's pad is on the TV turns the page from their phone.</summary>
    public async Task ParlorTurn(int pad, int shown)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new TurnPage(now, seatId, pad, shown));
    }

    /// <summary>A player's vote on a pad's guesses: the ones that were right, or none (#174).</summary>
    public async Task ParlorJudge(int round, int pad, int[] right)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new JudgeGuesses(now, seatId, round, pad, right));
    }

    /// <summary>The host counts the votes that are in, without waiting for the rest.</summary>
    public async Task ParlorCountGuesses(string code, int round, int pad)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new CountGuesses(now, round, pad));
    }

    public async Task ParlorPickFavorite(int pad, int page)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PickFavorite(now, seatId, pad, page));
    }

    // ------------------------------------------------------------------ Flock Together

    public async Task FlockAnswer(int round, int question, string? text)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new HandInAnswer(now, seatId, round, question, text));
    }

    /// <summary>The host says two answers mean the same.</summary>
    public async Task FlockMerge(string code, int question, int from, int into)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new MergeFlocks(now, question, from, into));
    }

    /// <summary>The host takes a put-together flock apart.</summary>
    public async Task FlockSplit(string code, int question, int flock)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new SplitFlock(now, question, flock));
    }

    /// <summary>The host is happy with the flocks: count them.</summary>
    public async Task FlockCount(string code, int question)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new CountFlocks(now, question));
    }

    /// <summary>On to the next question, or the scores.</summary>
    public async Task FlockNext(string code, int question)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new NextQuestion(now, question));
    }

    /// <summary>The host hides an answer from every screen, or shows it again.</summary>
    public async Task FlockHide(string code, int question, int flock, bool hidden)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new HideFlock(now, question, flock, hidden));
    }

    // ------------------------------------------------------------------ Blend In

    public async Task BlendClue(int round, int turn, string? text)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new GiveClue(now, seatId, round, turn, text));
    }

    public async Task BlendVote(int round, Guid forSeat)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new CastVote(now, seatId, round, forSeat));
    }

    /// <summary>A caught impostor's one try at the secret word.</summary>
    public async Task BlendGuess(int round, string word)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new GuessWord(now, seatId, round, word));
    }

    /// <summary>The host hides a clue from every screen, or shows it again.</summary>
    public async Task BlendHide(string code, int round, int turn, bool hidden)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new HideClue(now, round, turn, hidden));
    }

    // ------------------------------------------------------------------ Mind the Butler (#166)

    /// <summary>Whoever was asked says yes, and sees the floor plan.</summary>
    public async Task ButlerTakePlan(int round)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new TakeFloorPlan(now, seatId, round));
    }

    /// <summary>They'd rather guess.</summary>
    public async Task ButlerPassPlan(int round)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PassFloorPlan(now, seatId, round));
    }

    /// <summary>The host asks the next one, when the one who was asked isn't looking at their phone.</summary>
    public async Task ButlerHostPassPlan(string code, int round, Guid seatId)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new PassFloorPlan(now, seatId, round));
    }

    public async Task ButlerClue(int round, int turn, string? text, int count)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new GiveDoorClue(now, seatId, round, turn, text, count));
    }

    /// <summary>A player points at a door, or at stopping here (-1).</summary>
    public async Task ButlerPoint(int round, int turn, int opened, int door)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PointAtDoor(now, seatId, round, turn, opened, door));
    }

    /// <summary>A player opens the door enough of them are pointing at, or stops here (-1).</summary>
    public async Task ButlerOpen(int round, int turn, int opened, int door)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new OpenDoor(now, seatId, round, turn, opened, door));
    }

    /// <summary>The host hides a clue from every screen, or shows it again.</summary>
    public async Task ButlerHide(string code, int round, int turn, bool hidden)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new HideDoorClue(now, round, turn, hidden));
    }

    // ------------------------------------------------------------------ Blackjack and Poker (#165), Crazy Eights and Cheat (#181)

    public async Task BlackjackBet(int round, int hand, int chips)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PlaceBet(now, seatId, round, hand, chips));
    }

    public async Task BlackjackPlay(int round, int hand, int step, BlackjackMove move)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PlayHand(now, seatId, round, hand, step, move));
    }

    /// <summary>Fold, check, call, or raise the bet to this many chips.</summary>
    public async Task PokerPlay(int round, int turn, PokerMove move, int to)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new MakePokerMove(now, seatId, round, turn, move, to));
    }

    /// <summary>A player puts their cards on the table, though nobody made them.</summary>
    public async Task PokerShow(int round, int hand)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new ShowCards(now, seatId, round, hand));
    }

    /// <summary>Crazy Eights: a player lays a card. With an eight, <paramref name="suit"/> is the one they ask for ("H"), and otherwise null.</summary>
    public async Task EightsLay(int round, int turn, string card, char? suit)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new LayCard(now, seatId, round, turn, card, suit));
    }

    /// <summary>A player draws a card; or has drawn one, and leaves it at that.</summary>
    public async Task EightsDraw(int round, int turn)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new DrawOrPass(now, seatId, round, turn));
    }

    /// <summary>Cheat: a player puts these face down. What they're said to be follows from whose turn it is.</summary>
    public async Task CheatPutDown(int round, int turn, List<string> cards)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PutDown(now, seatId, round, turn, cards));
    }

    /// <summary>A player says "Cheat!", or lets it go.</summary>
    public async Task CheatDoubt(int round, int turn, bool cheat)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new DoubtIt(now, seatId, round, turn, cheat));
    }

    /// <summary>
    /// What a player could do now, and why (#175); null when it isn't their turn. It only answers whoever asks: nothing is
    /// saved, and nobody else gets to know that they did.
    /// </summary>
    public Task<CardHint?> CardsHint()
    {
        var (seatId, partyId) = RequireSeat();
        return parlor.HintAsync(partyId, seatId, Context.ConnectionAborted);
    }

    /// <summary>The host makes this hand the last one.</summary>
    public async Task HostLastHand(string code, int round)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new LastHand(now, round));
    }

    /// <summary>The host calls a break after this hand, or ends one (#196).</summary>
    public async Task HostBreak(string code, int round, bool on)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new CallBreak(now, round, on));
    }

    /// <summary>A poker or blackjack night: a player sits down at the table, for the first time or again.</summary>
    public async Task CardsSitDown(int round)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new SitDown(now, seatId, round));
    }

    /// <summary>A player gets up for a while. Nobody waits for them, and their chips stay.</summary>
    public async Task CardsStepAway(int round)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new StepAway(now, seatId, round));
    }

    /// <summary>Anyone at the table is ready for the next hand.</summary>
    public async Task NextHand(int round, int hand)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new NextHand(now, seatId, round, hand));
    }

    /// <summary>The host moves on from the TV.</summary>
    public async Task HostNextHand(string code, int round, int hand)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new NextHand(now, null, round, hand));
    }

    // ------------------------------------------------------------------ Ring for Service (#176)

    /// <summary>A player rings. <paramref name="tries"/> is how many wrong answers they've seen, so a late ring isn't taken for the next chance.</summary>
    public async Task RingBell(int round, int question, int tries)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new RingBell(now, seatId, round, question, tries));
    }

    /// <summary>Somebody picks an answer: everyone does, or whoever rang. <paramref name="ms"/> is how long it took them, by their own phone.</summary>
    public async Task RingAnswer(int round, int question, int choice, int? ms)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new AnswerRing(now, seatId, round, question, choice, ms));
    }

    public async Task RingPass(int round, int question)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PassQuestion(now, seatId, round, question));
    }

    // ------------------------------------------------------------------ Best Served Witty (#177)

    /// <summary>A player answers one of their prompts.</summary>
    public async Task WitServe(int round, int course, string? text)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new ServeWit(now, seatId, round, course, text));
    }

    public async Task WitVote(int round, int course, int answer)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new LaughAt(now, seatId, round, course, answer));
    }

    /// <summary>The host hides an answer from every screen, or shows it again.</summary>
    public async Task WitHide(string code, int round, int course, int answer, bool hidden)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new HideWit(now, round, course, answer, hidden));
    }

    // ------------------------------------------------------------------ A Pinch of Truth (#179)

    /// <summary>A player hands in the answer they made up. Empty: nothing came to mind.</summary>
    public async Task PinchWrite(int round, int question, string? text)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new MakeUp(now, seatId, round, question, text));
    }

    /// <summary>A player picks the answer they believe.</summary>
    public async Task PinchPick(int round, int question, int option)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new Believe(now, seatId, round, question, option));
    }

    /// <summary>The host takes an answer off every screen, or puts it back.</summary>
    public async Task PinchHide(string code, int round, int question, int option, bool hidden)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new HideFib(now, round, question, option, hidden));
    }

    // ------------------------------------------------------------------ Somewhere Between (#180)

    /// <summary>A player hands in a clue for one of their lines. Empty: nothing came to mind.</summary>
    public async Task BetweenClue(int round, int turn, string? text)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new DescribePoint(now, seatId, round, turn, text));
    }

    /// <summary>A player puts their marker on the line, from 0 to 100.</summary>
    public async Task BetweenPlace(int round, int turn, int at)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PlaceMarker(now, seatId, round, turn, at));
    }

    /// <summary>The host takes the clue off every screen, or puts it back.</summary>
    public async Task BetweenHide(string code, int round, int turn, bool hidden)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new HidePointClue(now, round, turn, hidden));
    }

    // ------------------------------------------------------------------ Nobody Leaves This House (#178)

    /// <summary>A player has read their card, and how it goes.</summary>
    public async Task HouseReady(int round)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new HaveReadCard(now, seatId, round));
    }

    /// <summary>A player taps a name in the night. The same action for everyone: what it does is the engine's secret.</summary>
    public async Task HouseTap(int round, int night, Guid target)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new TapName(now, seatId, round, night, target));
    }

    /// <summary>A player votes for who goes to the cellar, or for nobody (null).</summary>
    public async Task HouseVote(int round, int night, Guid? target)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new VoteToCellar(now, seatId, round, night, target));
    }

    /// <summary>Somebody in the cellar says who they suspect.</summary>
    public async Task HouseKnock(int round, int night, Guid target)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new KnockFor(now, seatId, round, night, target));
    }

    // ------------------------------------------------------------------ on from a result, in the games that count questions

    /// <summary>A player goes on to the next question, when there's no clock to do it.</summary>
    public async Task ParlorNext(int round, int number)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new GoOn(now, seatId, round, number));
    }

    /// <summary>The host goes on to the next question, without waiting for the clock.</summary>
    public async Task ParlorHostNext(string code, int round, int number)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new GoOn(now, null, round, number));
    }

    // ------------------------------------------------------------------ Slip-Up

    /// <summary>Whoever is up starts their clock.</summary>
    public async Task SlipBegin(int round, int turn)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new BeginTurn(now, seatId, round, turn));
    }

    /// <summary>The host starts it for them, from the TV.</summary>
    public async Task SlipHostBegin(string code, int round, int turn)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new BeginTurn(now, null, round, turn));
    }

    /// <summary>Whoever is describing moves on to the next phrase: this one was guessed, or skipped.</summary>
    public async Task SlipDone(int round, int turn, int card, bool guessed)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new PhraseDone(now, seatId, round, turn, card, guessed));
    }

    public async Task SlipBuzz(int round, int turn, int card)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new Buzz(now, seatId, round, turn, card));
    }

    /// <summary>Whoever described owns up, or whoever buzzed takes it back.</summary>
    public async Task SlipSettle(int round, int turn, int card, bool slip)
    {
        var (seatId, partyId) = RequireSeat();
        await parlor.ExecuteAsync(partyId, now => new SettleBuzz(now, seatId, round, turn, card, slip));
    }

    /// <summary>The host says whether it was a slip.</summary>
    public async Task SlipHostSettle(string code, int round, int turn, int card, bool slip)
    {
        var party = await RequireHostParty(code);
        await parlor.ExecuteAsync(party.Id, now => new SettleBuzz(now, null, round, turn, card, slip));
    }
}

/// <summary>What a host can choose when a round starts. Everything has a usual answer, so a page sends only what its game asks about.</summary>
public sealed record RoundChoices(CardTable? Table = null, RingStyle Bells = RingStyle.Everyone, IReadOnlyList<Guid>? Without = null, bool Explain = false);
