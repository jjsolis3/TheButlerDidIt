using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// The evening's rules as one pure function, like the other engines: (state, decks, command) → new state. No database,
/// clock or randomness. A command that breaks a rule throws <see cref="GameRuleException"/> with a message players can
/// read, and one that changes nothing returns the same instance.
///
/// This class has what every parlor game shares: who's here, starting a round and ending the evening. Each game's own
/// rules are in their own class (<see cref="DoodleRelay"/>, <see cref="FlockTogether"/>, <see cref="BlendIn"/>,
/// <see cref="SlipUp"/>, <see cref="MindTheButler"/>, <see cref="Blackjack"/>, <see cref="Poker"/>,
/// <see cref="RingForService"/>, <see cref="BestServedWitty"/>,
/// <see cref="NobodyLeaves"/>, <see cref="PinchOfTruth"/>, <see cref="SomewhereBetween"/>, <see cref="CrazyEights"/>,
/// <see cref="Cheat"/>), working on that game's round.
/// </summary>
public static class ParlorEngine
{
    /// <summary>
    /// A step stays open this long after its time is up. Phones hand in what they have when they see the time run out,
    /// and that has to get here first.
    /// </summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(4);

    /// <param name="deck">The host's own deck, dealt before ours.</param>
    /// <param name="seen">What this host's earlier evenings were dealt, the longest ago first.</param>
    public static ParlorState NewEvening(long seed, ContentRating rating, PersonalDeck? deck = null, IEnumerable<string>? seen = null)
    {
        var s = new ParlorState { Seed = seed, Rating = rating, UsedPrompts = [.. seen ?? []] };
        Use(s, deck);
        return s;
    }

    /// <summary>When the ticker should look again, or null while nothing is on the clock.</summary>
    public static DateTimeOffset? NextDueAt(ParlorState s) =>
        s.Phase == ParlorPhase.Playing && s.Current is { IsOpen: true, Deadline: { } deadline } round ? deadline + round.Grace : null;

    public static ParlorState Apply(ParlorState state, ParlorDecks decks, ParlorCommand command)
    {
        if (ChangesNothing(state, command)) return state;
        var s = GameJson.Deserialize<ParlorState>(GameJson.Serialize(state)); // a copy: the state passed in is never touched
        switch (command)
        {
            case AddParlorPlayer c: AddPlayer(s, c); break;
            case RemoveParlorPlayer c:
                s.Players.RemoveAll(p => p.SeatId == c.SeatId);
                WhatsNext.CountIfAllIn(s);
                GoOnWithout(s, decks, c.SeatId, c.Now);
                break;
            case SitOut c when CardGame(s) is { IsNight: true }: LeaveTheTable(s, new(c.Now, c.SeatId, s.Round)); break; // they keep their chair
            case SitOut c:
                s.FindPlayer(c.SeatId)!.SatOut = s.Round;
                GoOnWithout(s, decks, c.SeatId, c.Now);
                break;
            case SetParlorPlayerPhoto c: (s.FindPlayer(c.SeatId) ?? throw new GameRuleException("You're not at this party.")).PhotoUrl = c.PhotoUrl; break;
            case StartRound c: Start(s, decks, c); break;
            case HaveReadRules c: HasRead(s, decks, c); break;
            case BeginAnyway c: BeginExplained(s, decks, c.Now); break;
            case PickAnotherGame: PutRulesAway(s); break;
            case UseDeck c: Use(s, c.Deck); break;
            case PickNextBy c: WhatsNext.Set(s, c.By); break;
            case GiveHearts c: WhatsNext.Give(s, c); break;
            case CountHearts: WhatsNext.Count(s); break;
            case PlanEvening c: WhatsNext.Plan(s, c); break;
            case SwapPlanned c: WhatsNext.Swap(s, c); break;
            case DropPlanned c: s.Plan!.Games.RemoveAll(g => g.Id == c.Id); break;
            case EndEvening c: End(s, c.Now); break;
            case UseSeason c: s.SeasonId = c.SeasonId; break;
            case KeepOnRecap c: Find(s, c.Id).Shown = c.Shown; break;
            case UseAiHost c: Use(s, c); break;
            case SayLine c: EveningHost.Say(s, c); break;
            case SkipCues c: foreach (var cue in s.Cues.Where(x => x.Id < c.BeforeCueId && x.Text is null)) cue.Skipped = true; break;
            // What the butler said goes as well: its recordings are deleted at the same time.
            case ForgetKeepsakes c: s.Keepsakes.RemoveAll(k => c.All || !k.Shown); s.Cues.Clear(); break;
            case ParlorTick c: TimeIsUp(s, decks, c.Now); break;
            case CallTime c: s.Current!.Deadline = c.Now; break;
            case HandInPage c: DoodleRelay.HandIn(Relay(s), s, c); break;
            case TurnPage c: DoodleRelay.Turn(Relay(s), s, c); break;
            case PickFavorite c: DoodleRelay.Pick(Relay(s), c); break;
            case JudgeGuesses c: DoodleRelay.Judge(Relay(s), s, c); break;
            case CountGuesses: DoodleRelay.Count(Relay(s)); break;
            case HidePage c: DoodleRelay.Hide(Relay(s), s, c); break;
            case HandInAnswer c: FlockTogether.HandIn(Flock(s), c); break;
            case MergeFlocks c: FlockTogether.Merge(Flock(s), c); break;
            case SplitFlock c: FlockTogether.Split(Flock(s), c); break;
            case CountFlocks: FlockTogether.Count(Flock(s)); break;
            case NextQuestion c: FlockTogether.Next(Flock(s), s, c.Now); break;
            case HideFlock c: FlockTogether.Hide(Flock(s), c); break;
            case GiveClue c: BlendIn.Give(Blend(s), s, c); break;
            case CastVote c: BlendIn.Vote(Blend(s), s, c); break;
            case GuessWord c: BlendIn.TakeGuess(Blend(s), s, c); break;
            case HideClue c: BlendIn.Hide(Blend(s), c); break;
            case BeginTurn c: SlipUp.Begin(Slip(s), s, decks, c); break;
            case PhraseDone c: SlipUp.Done(Slip(s), s, decks, c); break;
            case Buzz c: SlipUp.Press(Slip(s), c); break;
            case SettleBuzz c: SlipUp.Settle(Slip(s), s, decks, c); break;
            case TakeFloorPlan c: MindTheButler.Take(Butler(s), s, c); break;
            case PassFloorPlan c: MindTheButler.Pass(Butler(s), c); break;
            case GiveDoorClue c: MindTheButler.Give(Butler(s), s, c); break;
            case PointAtDoor c: MindTheButler.Point(Butler(s), c); break;
            case OpenDoor c: MindTheButler.Open(Butler(s), s, c); break;
            case HideDoorClue c: MindTheButler.Hide(Butler(s), c); break;
            case PlaceBet c: Blackjack.Bet(Table(s), s, c); break;
            case PlayHand c: Blackjack.Play(Table(s), s, c); break;
            case MakePokerMove c: Poker.Move(PokerTable(s), s, c); break;
            case ShowCards c: Poker.Show(PokerTable(s), c); break;
            case LayCard c: CrazyEights.Lay(Eights(s), s, c); break;
            case DrawOrPass c: CrazyEights.Draw(Eights(s), s, c); break;
            case PutDown c: Cheat.PutDown(CheatTable(s), s, c); break;
            case DoubtIt c: Cheat.Doubt(CheatTable(s), s, c); break;
            case RingBell c: RingForService.Ring(Ring(s), s, c); break;
            case AnswerRing c: RingForService.Answer(Ring(s), s, c); break;
            case PassQuestion c: RingForService.Pass(Ring(s), s, c); break;
            case ServeWit c: BestServedWitty.HandIn(Wit(s), s, c); break;
            case LaughAt c: BestServedWitty.Vote(Wit(s), s, c); break;
            case HideWit c: BestServedWitty.Hide(Wit(s), c); break;
            case HaveReadCard c: NobodyLeaves.Ready(House(s), s, c); break;
            case TapName c: NobodyLeaves.Tap(House(s), s, decks, c); break;
            case VoteToCellar c: NobodyLeaves.Vote(House(s), s, c); break;
            case KnockFor c: NobodyLeaves.Knock(House(s), c); break;
            case MakeUp c: PinchOfTruth.HandIn(Pinch(s), s, c); break;
            case Believe c: PinchOfTruth.Pick(Pinch(s), s, c); break;
            case HideFib c: PinchOfTruth.Hide(Pinch(s), c); break;
            case DescribePoint c: SomewhereBetween.HandIn(Between(s), s, c); break;
            case PlaceMarker c: SomewhereBetween.Place(Between(s), s, c); break;
            case HidePointClue c: SomewhereBetween.Hide(Between(s), c); break;
            case GoOn c: OnToTheNext(s, c); break;
            case LastHand c: CallLastHand(s, CardGame(s)!, c.Now); break;
            case CallBreak c: TakeBreak(s, CardGame(s)!, c); break;
            case SitDown c when s.Poker is { } table: Poker.SitDown(table, s, c); break;
            case SitDown c: Blackjack.SitDown(Table(s), s, c); break;
            case StepAway c: LeaveTheTable(s, c); break;
            case NextHand c: OnToTheNextHand(s, c); break;
            default: throw new GameRuleException($"Unknown command {command.GetType().Name}.");
        }
        if (CardGame(s) is { HandIsOver: true, Break: { Since: null } wanted } hand)
        {
            // Now it's time for it; unless there's nothing to come back for.
            if (hand.IsLastHand) hand.Break = null;
            else (wanted.Since, hand.Deadline) = (command.Now, null);
        }
        if (state.Current is not { IsOver: true } && s.Current is { IsOver: true } over)
        {
            if (Diary.Write(s, over, command.Now) is { } note) EveningHost.TellsTheResult(s, note, command.Now);
            WhatsNext.OpenVote(s);
        }
        s.Version++;
        return s;
    }

    /// <summary>
    /// Ticks with nothing due, and taps that arrive too late to mean anything: a page for a step that's closed, a page
    /// already handed in or already turned. Phones and the clock race each other all the time, so these aren't mistakes.
    /// </summary>
    private static bool ChangesNothing(ParlorState s, ParlorCommand command) => command switch
    {
        ParlorTick c => NextDueAt(s) is not { } due || c.Now < due,
        HandInPage c => s.Relay is not { Stage: RelayStage.Passing } r || c.Round != s.Round || c.Step != r.Step || DoodleRelay.HasHandedIn(r, c.SeatId),
        HaveReadRules c => s.Rules is not { } r || c.Round != s.Round + 1 || r.Ready.Contains(c.SeatId) || s.FindPlayer(c.SeatId) is null,
        BeginAnyway c => s.Rules is null || c.Round != s.Round + 1,
        PickAnotherGame c => s.Rules is null || c.Round != s.Round + 1,
        SitOut c => s.Current is not { IsOver: false } r || s.FindPlaying(c.SeatId) is null || r.Seats.All(x => x.SeatId != c.SeatId) || r is ICardGame game && game.IsResting(c.SeatId),
        UseSeason c => c.SeasonId == s.SeasonId,
        PickNextBy c => c.By == s.NextBy && (c.By != NextBy.Vote || s.Vote is { Count: null } || !s.BetweenRounds), // asked again once it's counted: another vote
        GiveHearts c => s.Vote is not { Count: null } v || c.Number != v.Number || v.Hearts.ContainsKey(c.SeatId) || !s.BetweenRounds,
        CountHearts c => s.Vote is not { Count: null } v || c.Number != v.Number,
        SwapPlanned c => s.Plan?.Games.Find(g => g.Id == c.Id) is not { Round: null },
        DropPlanned c => s.Plan?.Games.Find(g => g.Id == c.Id) is not { Round: null },
        UseAiHost c => c.On == s.AiHost.On && (c.On && c.Voice) == s.AiHost.Voice,
        SayLine c => EveningHost.Waiting(s, c.CueId) is null,
        SkipCues c => !s.Cues.Any(x => x.Id < c.BeforeCueId && x is { Text: null, Skipped: false }),
        KeepOnRecap c => s.Keepsakes.Any(k => k.Id == c.Id && k.Shown == c.Shown),
        ForgetKeepsakes c => s.Cues.Count == 0 && !s.Keepsakes.Any(k => c.All || !k.Shown),
        CallTime c => s.Current is not { IsOpen: true } r || r.Deadline <= c.Now,
        TurnPage c => s.Relay is not { Stage: RelayStage.Reveal } r || c.Pad != r.OpenPad || c.Shown != r.Shown,
        PickFavorite c => s.Relay is not { Stage: RelayStage.Reveal } r || c.Pad != r.OpenPad || r.Pads[c.Pad].Favorite is not null,
        JudgeGuesses c => s.Relay is not { Stage: RelayStage.Reveal } r || c.Round != s.Round || c.Pad != r.OpenPad || r.Pads[c.Pad].Counted || r.Pads[c.Pad].Votes.ContainsKey(c.SeatId),
        CountGuesses c => s.Relay is not { Stage: RelayStage.Reveal } r || c.Round != s.Round || c.Pad != r.OpenPad || !DoodleRelay.IsVoting(r, s),
        HandInAnswer c => s.Flock is not { Stage: FlockStage.Answering } r || c.Round != s.Round || c.Question != r.Index || FlockTogether.HasAnswered(r, c.SeatId),
        MergeFlocks c => s.Flock is not { Stage: FlockStage.Sorting } r || c.Question != r.Index,
        SplitFlock c => s.Flock is not { Stage: FlockStage.Sorting } r || c.Question != r.Index,
        CountFlocks c => s.Flock is not { Stage: FlockStage.Sorting } r || c.Question != r.Index,
        NextQuestion c => s.Flock is not { Stage: FlockStage.Counted } r || c.Question != r.Index,
        HideFlock c => s.Flock is not { Stage: FlockStage.Sorting or FlockStage.Counted } r || c.Question != r.Index,
        GiveClue c => s.Blend is not { Stage: BlendStage.Clues } r || c.Round != s.Round || c.Turn != r.Turn || c.SeatId != r.Speaker,
        CastVote c => s.Blend is not { Stage: BlendStage.Voting } r || c.Round != s.Round || r.Votes.ContainsKey(c.SeatId),
        GuessWord c => s.Blend is not { Stage: BlendStage.Guessing } r || c.Round != s.Round || c.SeatId != r.Impostor,
        HideClue c => s.Blend is null || c.Round != s.Round,
        BeginTurn c => s.Slip is not { Stage: SlipStage.Ready } r || c.Round != s.Round || c.Turn != r.Turn,
        PhraseDone c => s.Slip is not { Stage: SlipStage.Talking } || !SlipUp.IsAbout(s, c.Round, c.Turn, c.Card) || IsLate(s, c.Now),
        Buzz c => s.Slip is not { Stage: SlipStage.Talking } || !SlipUp.IsAbout(s, c.Round, c.Turn, c.Card) || IsLate(s, c.Now),
        SettleBuzz c => s.Slip is not { Stage: SlipStage.Buzzed } || !SlipUp.IsAbout(s, c.Round, c.Turn, c.Card),
        TakeFloorPlan c => s.Butler is not { } r || c.Round != s.Round || !MindTheButler.IsAsked(r, c.SeatId),
        PassFloorPlan c => s.Butler is not { } r || c.Round != s.Round || !MindTheButler.IsAsked(r, c.SeatId),
        GiveDoorClue c => s.Butler is not { Stage: ButlerStage.Clue } r || c.Round != s.Round || c.Turn != r.Turn,
        PointAtDoor c => !MindTheButler.IsAbout(s, c.Round, c.Turn, c.Opened) || IsLate(s, c.Now),
        OpenDoor c => !MindTheButler.IsAbout(s, c.Round, c.Turn, c.Opened) || IsLate(s, c.Now),
        HideDoorClue c => s.Butler is null || c.Round != s.Round,
        PlaceBet c => s.Blackjack is not { Stage: BlackjackStage.Betting } r || c.Round != s.Round || c.Hand != r.Hand || Blackjack.Find(r, c.SeatId)?.Bet is not null,
        PlayHand c => s.Blackjack is not { Stage: BlackjackStage.Playing } r || c.Round != s.Round || c.Hand != r.Hand || Blackjack.Find(r, c.SeatId) is { } p && p.Step != c.Step,
        MakePokerMove c => s.Poker is not { Stage: PokerStage.Betting } r || c.Round != s.Round || c.Turn != r.Turn || c.SeatId != r.Up,
        ShowCards c => s.Poker is not { Stage: PokerStage.HandOver } r || c.Round != s.Round || c.Hand != r.Hand || Poker.Find(r, c.SeatId) is { Shows: true },
        LayCard c => s.Eights is not { Stage: EightsStage.Playing } r || c.Round != s.Round || c.Turn != r.Turn || c.SeatId != r.Up,
        DrawOrPass c => s.Eights is not { Stage: EightsStage.Playing } r || c.Round != s.Round || c.Turn != r.Turn || c.SeatId != r.Up,
        PutDown c => s.Cheat is not { Stage: CheatStage.Playing } r || c.Round != s.Round || c.Turn != r.Turn || c.SeatId != r.Up,
        DoubtIt c => s.Cheat is not { } r || c.Round != s.Round || c.Turn != r.Turn || !Cheat.CanDoubt(r, c.SeatId),
        RingBell c => s.Ring is not { Stage: RingStage.Asking, Style: RingStyle.FirstToRing } r || c.Round != s.Round || c.Question != r.Index || c.Try != r.Tries.Count || RingForService.IsOut(r, c.SeatId) || IsLate(s, c.Now),
        AnswerRing c => s.Ring is not { } r || c.Round != s.Round || c.Question != r.Index || !RingForService.CanAnswer(r, c.SeatId, c.Now) || IsLate(s, c.Now),
        PassQuestion c => s.Ring is not { } r || c.Round != s.Round || c.Question != r.Index || !RingForService.CanRing(r, c.SeatId),
        ServeWit c => s.Wit is not { Stage: WitStage.Writing } r || c.Round != s.Round || !BestServedWitty.ToWrite(r, c.SeatId).Contains(c.Course),
        LaughAt c => s.Wit is not { } r || c.Round != s.Round || c.Course != r.Index || !BestServedWitty.CanVote(r, c.SeatId),
        HideWit c => s.Wit is not { Stage: WitStage.Voting or WitStage.Counted } r || c.Round != s.Round || c.Course != r.Index,
        HaveReadCard c => s.House is not { } r || c.Round != s.Round || !NobodyLeaves.StillReading(r, c.SeatId),
        TapName c => s.House is not { } r || c.Round != s.Round || c.Night != r.Night || !NobodyLeaves.CanTap(r, c.SeatId),
        VoteToCellar c => s.House is not { } r || c.Round != s.Round || c.Night != r.Night || !NobodyLeaves.CanVote(r, c.SeatId),
        KnockFor c => s.House is not { } r || c.Round != s.Round || c.Night != r.Night || !NobodyLeaves.CanKnock(r, c.SeatId),
        MakeUp c => s.Pinch is not { } r || c.Round != s.Round || c.Question != r.Index || !PinchOfTruth.CanWrite(r, c.SeatId),
        Believe c => s.Pinch is not { } r || c.Round != s.Round || c.Question != r.Index || !PinchOfTruth.CanPick(r, c.SeatId),
        HideFib c => s.Pinch is not { Stage: PinchStage.Picking or PinchStage.Told } r || c.Round != s.Round || c.Question != r.Index,
        DescribePoint c => s.Between is not { Stage: BetweenStage.Writing } r || c.Round != s.Round || !SomewhereBetween.ToWrite(r, c.SeatId).Contains(c.Turn),
        PlaceMarker c => s.Between is not { } r || c.Round != s.Round || c.Turn != r.Index || !SomewhereBetween.CanPlace(r, c.SeatId),
        HidePointClue c => s.Between is not { Stage: BetweenStage.Placing or BetweenStage.Shown } r || c.Round != s.Round || c.Turn != r.Index,
        GoOn c => c.Round != s.Round || c.Number != ResultUp(s),
        LastHand c => CardGame(s) is not { IsOver: false } r || c.Round != s.Round || r.IsLastHand,
        CallBreak c => CardGame(s) is not { IsOver: false } r || c.Round != s.Round || c.On == r.Break is not null || c.On && r.IsLastHand,
        SitDown c => CardGame(s) is not { IsNight: true, IsOver: false } || c.Round != s.Round || HasAChair(s, c.SeatId),
        StepAway c => CardGame(s) is not { IsNight: true, IsOver: false } r || c.Round != s.Round || r.Seats.All(x => x.SeatId != c.SeatId) || r.IsResting(c.SeatId),
        // Only the host ends a break, or a poker night while somebody can still come back to it.
        NextHand c => c.Round != s.Round || CardGame(s) is not { HandIsOver: true } r || c.Hand != r.Hand || c.SeatId is not null && (r.Break is not null || r is PokerRound p && Poker.IsWaiting(p)),
        _ => false,
    };

    private static RelayRound Relay(ParlorState s) => s.Relay ?? throw NoRound();
    private static FlockRound Flock(ParlorState s) => s.Flock ?? throw NoRound();
    private static BlendRound Blend(ParlorState s) => s.Blend ?? throw NoRound();
    private static SlipRound Slip(ParlorState s) => s.Slip ?? throw NoRound();
    private static ButlerRound Butler(ParlorState s) => s.Butler ?? throw NoRound();
    private static BlackjackRound Table(ParlorState s) => s.Blackjack ?? throw NoRound();
    private static PokerRound PokerTable(ParlorState s) => s.Poker ?? throw NoRound();
    private static EightsRound Eights(ParlorState s) => s.Eights ?? throw NoRound();
    private static CheatRound CheatTable(ParlorState s) => s.Cheat ?? throw NoRound();
    private static RingRound Ring(ParlorState s) => s.Ring ?? throw NoRound();
    private static WitRound Wit(ParlorState s) => s.Wit ?? throw NoRound();
    private static HouseRound House(ParlorState s) => s.House ?? throw NoRound();
    private static PinchRound Pinch(ParlorState s) => s.Pinch ?? throw NoRound();
    private static BetweenRound Between(ParlorState s) => s.Between ?? throw NoRound();
    private static ICardGame? CardGame(ParlorState s) => s.Current as ICardGame;
    private static Keepsake Find(ParlorState s, int id) => s.Keepsakes.Find(k => k.Id == id) ?? throw new GameRuleException("That isn't kept any more.");
    private static GameRuleException NoRound() => new("There's no round of that game going.");

    /// <summary>Time was up, and the tick that says so just hasn't come round yet.</summary>
    private static bool IsLate(ParlorState s, DateTimeOffset now) => NextDueAt(s) is { } due && now >= due;

    private static void TimeIsUp(ParlorState s, ParlorDecks decks, DateTimeOffset now)
    {
        switch (s.Current)
        {
            case RelayRound r: DoodleRelay.CloseStep(r, s, now); break;
            case FlockRound r: FlockTogether.Close(r); break;
            case BlendRound r: BlendIn.TimeIsUp(r, s, now); break;
            case SlipRound r: SlipUp.TimeIsUp(r, s); break;
            case ButlerRound r: MindTheButler.TimeIsUp(r, s, now); break;
            case BlackjackRound r: Blackjack.TimeIsUp(r, s, now); break;
            case PokerRound r: Poker.TimeIsUp(r, s, now); break;
            case EightsRound r: CrazyEights.TimeIsUp(r, s, now); break;
            case CheatRound r: Cheat.TimeIsUp(r, s, now); break;
            case RingRound r: RingForService.TimeIsUp(r, s, now); break;
            case WitRound r: BestServedWitty.TimeIsUp(r, s, now); break;
            case HouseRound r: NobodyLeaves.TimeIsUp(r, s, decks, now); break;
            case PinchRound r: PinchOfTruth.TimeIsUp(r, s, now); break;
            case BetweenRound r: SomewhereBetween.TimeIsUp(r, s, now); break;
        }
    }

    /// <summary>The question whose result is on the TV, in the games that go on by themselves. Null while there's nothing to go on from.</summary>
    private static int? ResultUp(ParlorState s) => s.Current switch
    {
        RingRound { Stage: RingStage.Ready or RingStage.Told } r => r.Index,
        WitRound { Stage: WitStage.Counted } r => r.Index,
        HouseRound { Stage: HouseStage.Briefing } => 0,
        HouseRound { Stage: HouseStage.Verdict } r => r.Night,
        PinchRound { Stage: PinchStage.Told } r => r.Index,
        BetweenRound { Stage: BetweenStage.Shown } r => r.Index,
        CheatRound { Stage: CheatStage.Turned } r => r.Turn,
        _ => null,
    };

    /// <summary>Players, too, can go on from a result, but only without a clock. With one it happens by itself, and nobody can hurry the others past it.</summary>
    public static bool CanGoOn(ParlorState s) => s.Pace == Pace.NoClock && ResultUp(s) is not null && s.House is not { Stage: HouseStage.Briefing };

    private static void OnToTheNext(ParlorState s, GoOn c)
    {
        if (c.SeatId is { } seat)
        {
            if (!CanGoOn(s)) throw new GameRuleException("The next one comes by itself.");
            if (s.Current!.Seats.All(x => x.SeatId != seat)) throw new GameRuleException("You're in from the next round.");
        }
        switch (s.Current)
        {
            case RingRound r: RingForService.Next(r, s, c.Now); break;
            case WitRound r: BestServedWitty.Serve(r, s, c.Now); break;
            case HouseRound r: NobodyLeaves.Next(r, s, c.Now); break;
            case PinchRound r: PinchOfTruth.Next(r, s, c.Now); break;
            case BetweenRound r: SomewhereBetween.Next(r, s, c.Now); break;
            case CheatRound r: Cheat.Settle(r, s, c.Now); break;
        }
    }

    private static void OnToTheNextHand(ParlorState s, NextHand c)
    {
        if (c.SeatId is { } seat && s.Current!.Seats.All(x => x.SeatId != seat)) throw new GameRuleException("You're in from the next round.");
        if (CardGame(s) is { Break: not null } game) EndBreak(game, s, c.Now);
        else DealNext(s, c.Now);
    }

    private static void DealNext(ParlorState s, DateTimeOffset now)
    {
        switch (s.Current)
        {
            case BlackjackRound r: Blackjack.Next(r, s, now); break;
            case PokerRound r: Poker.Next(r, s, now); break;
            case EightsRound r: CrazyEights.Next(r, s, now); break;
            case CheatRound r: Cheat.Next(r, s, now); break;
        }
    }

    // ------------------------------------------------------------------ breaks, and nights that people come and go at (#196)

    private static void TakeBreak(ParlorState s, ICardGame game, CallBreak c)
    {
        if (c.On) game.Break = new();
        else if (game.Break!.Since is null) game.Break = null; // it hadn't begun
        else EndBreak(game, s, c.Now);
    }

    /// <summary>Everybody is back: on with the next hand. The blinds of a poker night didn't go up in the meantime.</summary>
    internal static void EndBreak(ICardGame game, ParlorState s, DateTimeOffset now)
    {
        if (game is PokerRound { Night: { } night } && game.Break?.Since is { } since) night.LevelEnds += now - since;
        game.Break = null;
        DealNext(s, now);
    }

    private static void CallLastHand(ParlorState s, ICardGame game, DateTimeOffset now)
    {
        game.LastCalled = true;
        if (game.Break is { Since: not null }) EndBreak(game, s, now); // the last hand has been played
    }

    /// <summary>They don't need another: they're at the table, or about to be.</summary>
    private static bool HasAChair(ParlorState s, Guid seatId) => s.Current switch
    {
        PokerRound r => r.Night!.Arriving.Contains(seatId) || Poker.Find(r, seatId) is { Gone: false, Resting: false, OutIn: null },
        BlackjackRound r => Blackjack.Find(r, seatId) is { Resting: false },
        _ => true,
    };

    private static void LeaveTheTable(ParlorState s, StepAway c)
    {
        if (s.Poker is { } table) Poker.StepAway(table, s, c);
        else Blackjack.StepAway(Table(s), s, c);
    }

    /// <summary>Welcome at any time: someone who comes late plays from the next round.</summary>
    private static void AddPlayer(ParlorState s, AddParlorPlayer c)
    {
        if (s.Phase == ParlorPhase.Finished) throw new GameRuleException("This evening is over.");
        if (c.IsLocal) throw new GameRuleException("Parlor games need everyone on their own phone.");
        if (s.Players.Count >= ParlorGames.MaxPlayers) throw new GameRuleException($"Parlor games are for at most {ParlorGames.MaxPlayers} players.");
        var name = c.Name.Trim();
        if (name.Length is 0 or > 40) throw new GameRuleException("Pick a name of 1–40 characters.");
        // Names say who drew, who's bluffing and whose points these are, so two people can't share one.
        if (s.Players.Any(p => Season.Key(p.Name) == Season.Key(name)))
            throw new GameRuleException($"There's already a {name} here. Add an initial, so everyone knows who's who.");
        s.Players.Add(new ParlorPlayer { SeatId = c.SeatId, Name = name, IsHost = c.IsHost });
    }

    /// <summary>The others shouldn't wait for someone who has left, or whose phone is away.</summary>
    private static void GoOnWithout(ParlorState s, ParlorDecks decks, Guid seat, DateTimeOffset now)
    {
        if (s.Rules is { } rules)
        {
            rules.Without.Remove(seat);
            var reading = Reading(s).ToList();
            if (!Enough(ParlorGames.Find(rules.GameId)!, reading.Count, rules.Table)) PutRulesAway(s);
            else if (reading.All(p => rules.Ready.Contains(p.SeatId))) BeginExplained(s, decks, now);
            return;
        }
        switch (s.Current)
        {
            case RelayRound r: DoodleRelay.SomeoneLeft(r, s, now); break;
            case FlockRound r: FlockTogether.SomeoneLeft(r, seat); break;
            case BlendRound r: BlendIn.SomeoneLeft(r, s, seat, now); break;
            case SlipRound r: SlipUp.SomeoneLeft(r, s, seat, now); break;
            case ButlerRound r: MindTheButler.SomeoneLeft(r, s, seat, now); break;
            case BlackjackRound r: Blackjack.SomeoneLeft(r, s, seat, now); break;
            case PokerRound r: Poker.SomeoneLeft(r, s, seat, now); break;
            case EightsRound r: CrazyEights.SomeoneLeft(r, s, seat, now); break;
            case CheatRound r: Cheat.SomeoneLeft(r, s, seat, now); break;
            case RingRound r: RingForService.SomeoneLeft(r, s, seat, now); break;
            case WitRound r: BestServedWitty.SomeoneLeft(r, s, seat, now); break;
            case HouseRound r: NobodyLeaves.SomeoneLeft(r, s, decks, seat, now); break;
            case PinchRound r: PinchOfTruth.SomeoneLeft(r, s, seat, now); break;
            case BetweenRound r: SomewhereBetween.SomeoneLeft(r, s, seat, now); break;
        }
        // Bots would play on by themselves, for nobody.
        if (CardGame(s) is { IsOver: false } game && game.Seats.All(x => s.FindPlaying(x.SeatId) is null)) game.CallOff();
    }

    /// <summary>The host has picked a game: explained first when nobody has read about it tonight, or dealt at once.</summary>
    private static void Start(ParlorState s, ParlorDecks decks, StartRound c)
    {
        if (s.Phase == ParlorPhase.Finished) throw new GameRuleException("This evening is over.");
        if (!s.BetweenRounds) throw new GameRuleException("Finish this round first.");
        var game = ParlorGames.Find(c.GameId) ?? throw new GameRuleException("Pick a game to play.");
        if (game.AdultsOnly && s.Rating == ContentRating.Family) throw new GameRuleException($"{game.Title} is for grown-ups, and this is a Family party.");
        if (!Enum.IsDefined(c.Pace)) throw new GameRuleException("Pick how long everyone gets.");
        if (c.Table is { Bots: < 0 or > Bots.Most }) throw new GameRuleException($"Play with at most {Bots.Most} bots.");
        var left = (c.Without ?? []).Where(x => s.FindPlayer(x) is not null).Distinct().ToList();
        var people = s.Players.Count - left.Count;
        if (people == 0) throw new GameRuleException("Somebody has to play.");
        if (!Enough(game, people, c.Table)) throw new GameRuleException($"{game.Title} needs at least {game.MinPlayers} players.");
        if (c.Table is { Night: true } night)
        {
            if (!game.HasNights) throw new GameRuleException($"{game.Title} is played by the hand.");
            if (!PokerNight.MinutesToChoose.Contains(night.Minutes)) throw new GameRuleException("Pick how long the poker night should take.");
        }
        if (c.Table is { Hands: < 1 or > CardTable.MaxHands }) throw new GameRuleException($"Play 1 to {CardTable.MaxHands} hands, or as many as you like.");
        if (c.Table is { } table && !Blackjack.DecksToChoose.Contains(table.Decks)) throw new GameRuleException($"Play with {string.Join(", ", Blackjack.DecksToChoose.SkipLast(1))} or {Blackjack.DecksToChoose[^1]} decks.");

        if (c.Explain && HowItGoes.For(game, people, c.Bells, c.Table?.Night ?? false) is { } rules && !s.Explained.Contains(rules.Key))
        {
            s.Rules = new() { GameId = game.Id, Pace = c.Pace, Table = c.Table, Bells = c.Bells, Without = left };
            EveningHost.Opens(s, c.Now);
            return;
        }
        Deal(s, decks, game, c.Pace, c.Table, c.Bells, left, c.Now);
        EveningHost.Opens(s, c.Now);
    }

    private static bool Enough(ParlorGame game, int people, CardTable? table) => people > 0 && people + (game.HasBots ? table?.Bots ?? 0 : 0) >= game.MinPlayers;

    /// <summary>Who's going to play the game on the explanation: everyone but those whose phone is away.</summary>
    public static IEnumerable<ParlorPlayer> Reading(ParlorState s) => s.Players.Where(p => s.Rules?.Without.Contains(p.SeatId) == false);

    private static void HasRead(ParlorState s, ParlorDecks decks, HaveReadRules c)
    {
        var rules = s.Rules!;
        rules.Without.Remove(c.SeatId); // their phone was away, and here they are
        rules.Ready.Add(c.SeatId);
        if (Reading(s).All(p => rules.Ready.Contains(p.SeatId))) BeginExplained(s, decks, c.Now);
    }

    /// <summary>Everybody has read it, or the host won't wait: now it's dealt, and the clock starts.</summary>
    private static void BeginExplained(ParlorState s, ParlorDecks decks, DateTimeOffset now)
    {
        var rules = s.Rules!;
        s.Rules = null;
        Deal(s, decks, ParlorGames.Find(rules.GameId)!, rules.Pace, rules.Table, rules.Bells, rules.Without, now);
    }

    /// <summary>Back to the picker, as if it had never been picked. What the butler was going to say about it goes too.</summary>
    private static void PutRulesAway(ParlorState s)
    {
        s.Rules = null;
        s.Cues.RemoveAll(c => c.Round > s.Round);
    }

    private static void Deal(ParlorState s, ParlorDecks decks, ParlorGame game, Pace pace, CardTable? table, RingStyle bells, List<Guid> without, DateTimeOffset now)
    {
        s.Phase = ParlorPhase.Playing;
        s.GameId = game.Id;
        s.Pace = pace;
        s.Round++;
        s.BeganAt = now;
        if (HowItGoes.For(game, s.Players.Count - without.Count, bells, table?.Night ?? false) is { } rules && !s.Explained.Contains(rules.Key)) s.Explained.Add(rules.Key);
        foreach (var p in s.Players) p.ScoreBefore = p.Score;
        foreach (var x in without) s.FindPlayer(x)!.SatOut = s.Round;
        // Each round deals its own way, and always the same way for the same party: a reloaded game can't change its prompts.
        var rng = new SeededRandom(s.Seed + 7919L * s.Round);
        s.ClearRound();
        s.Tally = new();
        WhatsNext.Played(s, game);
        if (game == ParlorGames.DoodleRelay) s.Relay = DoodleRelay.Deal(s, decks, rng, now);
        else if (game == ParlorGames.FlockTogether) s.Flock = FlockTogether.Deal(s, decks, rng, now);
        else if (game == ParlorGames.BlendIn) s.Blend = BlendIn.Deal(s, decks, rng, now);
        else if (game == ParlorGames.SlipUp) s.Slip = SlipUp.Deal(s, decks, rng);
        else if (game == ParlorGames.MindTheButler) s.Butler = MindTheButler.Deal(s, decks, rng, now);
        else if (game == ParlorGames.Blackjack) s.Blackjack = Blackjack.Deal(s, table, now);
        else if (game == ParlorGames.Poker) s.Poker = Poker.Deal(s, table, rng, now);
        else if (game == ParlorGames.CrazyEights) s.Eights = CrazyEights.Deal(s, table, rng, now);
        else if (game == ParlorGames.Cheat) s.Cheat = Cheat.Deal(s, table, rng, now);
        else if (game == ParlorGames.RingForService) s.Ring = RingForService.Deal(s, decks, rng, bells, now);
        else if (game == ParlorGames.BestServedWitty) s.Wit = BestServedWitty.Deal(s, decks, rng, now);
        else if (game == ParlorGames.NobodyLeaves) s.House = NobodyLeaves.Deal(s, decks, rng, now);
        else if (game == ParlorGames.PinchOfTruth) s.Pinch = PinchOfTruth.Deal(s, decks, rng, now);
        else if (game == ParlorGames.SomewhereBetween) s.Between = SomewhereBetween.Deal(s, decks, rng, now);
        else throw new GameRuleException($"{game.Title} isn't ready to play yet.");
    }

    /// <summary>
    /// What a round collected, feathers or stars, turned into points for the evening: 3 for the most, then 2, then 1. Equal
    /// numbers share a place, and the next number takes the place after it. Nothing for someone who has left.
    /// </summary>
    internal static void AwardPlaces(ParlorState s, Dictionary<Guid, int> points, IEnumerable<KeyValuePair<Guid, int>> collected)
    {
        int[] byPlace = [3, 2, 1];
        foreach (var (place, worth) in collected.Where(x => s.FindPlaying(x.Key) is not null).GroupBy(x => x.Value).OrderByDescending(g => g.Key).Zip(byPlace))
            foreach (var (seat, _) in place)
            {
                points[seat] = worth;
                s.FindPlayer(seat)!.Score += worth;
            }
    }

    /// <summary>Which deck to deal from first, chosen between rounds: a round that's going keeps the one it was dealt from.</summary>
    private static void Use(ParlorState s, PersonalDeck? deck)
    {
        if (s.Phase == ParlorPhase.Finished) throw new GameRuleException("This evening is over.");
        if (!s.BetweenRounds) throw new GameRuleException("Finish this round first.");
        if (deck is { Rating: not ContentRating.Family } && s.Rating == ContentRating.Family) throw new GameRuleException("That deck is for grown-ups, and this is a Family party.");
        s.Deck = deck;
    }

    /// <summary>
    /// Deals prompts nobody at this host's parties has had: the host's own first, then ours. When too few of ours are
    /// left, the ones from longest ago come back.
    /// </summary>
    internal static List<string> Prompts(ParlorState s, IReadOnlyList<string> own, IReadOnlyList<string> ours, SeededRandom rng, int count)
    {
        var prompts = rng.Pick(own.Except(s.UsedPrompts).ToList(), count);
        if (prompts.Count < count)
        {
            var missing = count - prompts.Count;
            var deck = ours.Except(prompts).ToList();
            var fresh = deck.Except(s.UsedPrompts).ToList();
            if (fresh.Count < missing)
            {
                // Half of them, not just as many as it takes: with only the very oldest to pick from, a group would
                // keep getting the same ones together.
                var seen = s.UsedPrompts.Where(deck.ToHashSet().Contains).ToList();
                var back = seen.Take(Math.Max(missing - fresh.Count, seen.Count / 2)).ToHashSet();
                s.UsedPrompts.RemoveAll(back.Contains);
                fresh.AddRange(back);
            }
            prompts.AddRange(rng.Pick(fresh, missing));
        }
        s.UsedPrompts.AddRange(prompts);
        s.Dealt += prompts.Count;
        return prompts;
    }

    private static void End(ParlorState s, DateTimeOffset now)
    {
        if (s.Phase == ParlorPhase.Finished) throw new GameRuleException("This evening is already over.");
        s.Phase = ParlorPhase.Finished;
        s.Vote = null;
        PutRulesAway(s);
        s.ClearRound();
        s.Titles = Awards.Give(s);
        // Nothing will be dealt any more, and a personal deck has its host's own words in it.
        (s.Deck, s.UsedPrompts, s.Dealt) = (null, [], 0);
        EveningHost.SaysGoodbye(s, now);
    }

    private static void Use(ParlorState s, UseAiHost c)
    {
        s.AiHost = new() { On = c.On, Voice = c.On && c.Voice };
        if (!c.On) s.Cues.Clear(); // sent away, so what it was going to say goes too
    }
}
