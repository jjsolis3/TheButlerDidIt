using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>A host's own deck (#164), and dealing what a group hasn't seen before what it has.</summary>
public class PersonalDeckTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static Guid Seat(int i) => Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}");

    private static ParlorState Evening(PersonalDeck? deck = null, IEnumerable<string>? seen = null, int players = 4, ContentRating rating = ContentRating.Family, long seed = 7)
    {
        var s = ParlorEngine.NewEvening(seed, rating, deck, seen);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        return s;
    }

    private static List<string> Words(string prefix) => Enumerable.Range(0, TopicDeck.WordsPerTopic).Select(i => $"{prefix} {(char)('a' + i)}{(char)('a' + i)}").ToList();

    private static PersonalDeck Mexico(ContentRating rating = ContentRating.Family) => new()
    {
        Title = "Our trip to Mexico", Rating = rating,
        DoodleRelay = Enumerable.Range(1, 6).Select(i => $"Dad and {i} lost suitcases").ToList(),
        FlockTogether = ["Name something we forgot to pack", "Name the best taco filling"],
        BlendIn = [new("At the resort", Words("pool"))],
        SlipUp = ["Sunburn", "Night bus"],
    };

    /// <summary>Plays a round of Doodle Relay to its end by leaving every page blank, and says what was dealt.</summary>
    private static (ParlorState State, List<string> Phrases) Round(ParlorState s)
    {
        s = Do(s, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Quick));
        var phrases = s.Relay!.Pads.Select(p => p.Phrase).ToList();
        while (s.Relay is { Stage: RelayStage.Passing }) s = Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));
        while (s.Relay is { Stage: RelayStage.Reveal } r) s = Do(s, new TurnPage(T0, null, r.OpenPad, r.Shown));
        return (s, phrases);
    }

    // ------------------------------------------------------------------ dealing from it

    [Fact]
    public void A_personal_deck_is_dealt_first_and_ours_carries_on_when_it_runs_out()
    {
        var deck = Mexico();
        var (s, first) = Round(Evening(deck));
        Assert.All(first, p => Assert.Contains(p, deck.DoodleRelay));
        // Two of its six are left for four players: both are dealt, and two of ours.
        (s, var second) = Round(s);
        Assert.Equal(deck.DoodleRelay.Except(first).Order(), second.Intersect(deck.DoodleRelay).Order());
        Assert.Equal(2, second.Count(Decks.DoodleRelay.Family.Contains));
        (_, var third) = Round(s);
        Assert.All(third, p => Assert.Contains(p, Decks.DoodleRelay.Family));
        Assert.Equal(12, first.Concat(second).Concat(third).Distinct().Count());
    }

    [Fact]
    public void Every_game_deals_from_it()
    {
        var deck = Mexico();
        var flock = Do(Evening(deck), new StartRound(T0, ParlorGames.FlockTogether.Id, Pace.Normal)).Flock!;
        Assert.Equal(deck.FlockTogether.Order(), flock.Questions.Intersect(deck.FlockTogether).Order());

        var blend = Do(Evening(deck), new StartRound(T0, ParlorGames.BlendIn.Id, Pace.Normal)).Blend!;
        Assert.Equal(("At the resort", string.Join(",", deck.BlendIn[0].Words.Order())), (blend.Topic, string.Join(",", blend.Words.Order())));

        var s = Do(Evening(deck), new StartRound(T0, ParlorGames.SlipUp.Id, Pace.Normal));
        Assert.Contains(s.Slip!.Turns[0].Rule, Decks.SlipUp.Rules); // the rules are always ours
        s = Do(s, new BeginTurn(T0, s.Slip.Turns[0].Describer, s.Round, 0));
        Assert.Contains(s.Slip!.Cards[0].Phrase, deck.SlipUp);
    }

    [Fact]
    public void A_deck_can_leave_a_game_out()
    {
        var deck = new PersonalDeck { Title = "Only questions", FlockTogether = ["Name a cousin"] };
        Assert.Empty(deck.Problems());
        Assert.All(Round(Evening(deck)).Phrases, p => Assert.Contains(p, Decks.DoodleRelay.Family));
        Assert.Contains("Name a cousin", Do(Evening(deck), new StartRound(T0, ParlorGames.FlockTogether.Id, Pace.Normal)).Flock!.Questions);
    }

    [Fact]
    public void The_host_changes_decks_between_rounds_and_only_then()
    {
        var s = Do(Evening(), new UseDeck(T0, Mexico()));
        Assert.Equal("Our trip to Mexico", ParlorProjector.Stage(s, T0).Deck);
        s = Do(s, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Normal));
        Assert.Equal("Finish this round first.", Assert.Throws<GameRuleException>(() => Do(s, new UseDeck(T0, null))).Message);

        (s, _) = Round(Evening(Mexico()));
        s = Do(s, new UseDeck(T0, null));
        Assert.Null(ParlorProjector.Stage(s, T0).Deck);
        Assert.All(Round(s).Phrases, p => Assert.Contains(p, Decks.DoodleRelay.Family));
        s = Do(s, new EndEvening(T0));
        Assert.Throws<GameRuleException>(() => Do(s, new UseDeck(T0, null)));
    }

    [Fact]
    public void A_grown_up_deck_never_reaches_a_family_party()
    {
        Assert.Contains("grown-ups", Assert.Throws<GameRuleException>(() => Do(Evening(), new UseDeck(T0, Mexico(ContentRating.Mature)))).Message);
        Assert.Throws<GameRuleException>(() => ParlorEngine.NewEvening(1, ContentRating.Family, Mexico(ContentRating.Mature)));
        // The other way round is fine: grown-ups can play the family's deck.
        Assert.Equal("Our trip to Mexico", Evening(Mexico(), rating: ContentRating.Mature).Deck!.Title);
    }

    [Fact]
    public void No_screen_shows_what_is_in_the_deck_before_its_dealt()
    {
        // Two decks with the same name: until a round deals from them, no screen can tell them apart.
        var (one, other) = (Evening(Mexico()), Evening(Mexico() with { DoodleRelay = ["A secret about Dad"], SlipUp = ["Another secret"], FlockTogether = [], BlendIn = [] }));
        Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(one, T0)), GameJson.Serialize(ParlorProjector.Stage(other, T0)));
        Assert.Equal(GameJson.Serialize(ParlorProjector.Player(one, Seat(0), T0)), GameJson.Serialize(ParlorProjector.Player(other, Seat(0), T0)));
    }

    [Fact]
    public void A_party_keeps_the_deck_it_was_given()
    {
        var s = Evening(Mexico());
        var again = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
        Assert.Equal(GameJson.Serialize(s), GameJson.Serialize(again));
        Assert.Equal(Round(s).Phrases, Round(again).Phrases);
        // A party from before there were personal decks still loads.
        Assert.Null(GameJson.Deserialize<ParlorState>("""{"rating":"family","usedPrompts":["A very tall sandwich"]}""").Deck);
    }

    // ------------------------------------------------------------------ what a group has seen

    [Fact]
    public void Earlier_evenings_are_not_repeated_while_anything_is_new()
    {
        var all = Decks.DoodleRelay.Family;
        var s = Evening(seen: all.Skip(8)); // only the first eight are new to this group
        (s, var first) = Round(s);
        (s, var second) = Round(s);
        Assert.Equal(all.Take(8).Order(), first.Concat(second).Order());
        Assert.Equal(8, s.Dealt);
        Assert.Equal(first.Concat(second), s.UsedPrompts.TakeLast(s.Dealt));

        // Nothing is new any more: the older half of what they've seen comes back, and never tonight's.
        for (var i = 0; i < 10; i++)
        {
            (s, var more) = Round(s);
            Assert.Equal(4, more.Distinct().Count());
            Assert.Empty(more.Intersect(s.UsedPrompts.TakeLast(s.Dealt).SkipLast(4)));
            if (i == 0) Assert.All(more, p => Assert.InRange(all.ToList().IndexOf(p), 8, 8 + 60));
        }
    }

    [Fact]
    public void A_few_new_cards_are_dealt_with_the_ones_from_longest_ago()
    {
        var all = Decks.DoodleRelay.Family;
        var s = Evening(seen: all.Skip(2));
        var (_, phrases) = Round(s);
        Assert.Equal(4, phrases.Distinct().Count());
        // Whatever mix it is, nothing from the most recent half.
        Assert.All(phrases, p => Assert.InRange(all.ToList().IndexOf(p), 0, 2 + 59));
    }

    [Fact]
    public void A_personal_deck_starts_afresh_every_evening()
    {
        // Trying a deck out before the party mustn't use it up: only ours are remembered, and the server says which those are.
        Assert.Empty(Decks.CardsFor(ContentRating.Family).Intersect(Mexico().DoodleRelay));
        Assert.Equal(Decks.DoodleRelay.Family.Count + Decks.FlockTogether.Family.Count + Decks.BlendIn.Family.Count + Decks.SlipUp.Family.Count + Decks.SlipUp.Rules.Count + Decks.MindTheButler.Family.Count + Decks.RingForService.Family.Count + Decks.BestServedWitty.Family.Count
            + Decks.NobodyLeaves.Houses.Count + Decks.NobodyLeaves.Family.Count + Decks.PinchOfTruth.Family.Count + Decks.SomewhereBetween.Family.Count,
            Decks.CardsFor(ContentRating.Family).Count());
    }

    // ------------------------------------------------------------------ checking it

    [Fact]
    public void Tidying_keeps_the_good_lines_and_drops_the_rest()
    {
        var deck = new PersonalDeck
        {
            Title = "  “Grandma's 70th.”  ", Rating = ContentRating.Family,
            DoodleRelay = ["Grandma on a surfboard.", "grandma on a SURFBOARD", "  Too   many  spaces ", "", new string('x', 61), "A beer fountain", null!],
            FlockTogether = ["\"Name a flower in her garden\"", "What does she always say?", "Wait for it..."],
            BlendIn =
            [
                new("In her kitchen", [.. Words("pan"), "one too many"]),
                new("Too few", ["Rose", "Tulip"]),
                new("Doubles", [.. Words("rose").Take(15), "ROSE AA"]),
                new("in her kitchen", Words("pot")),
                null!,
            ],
            SlipUp = ["Knitting", new string('y', 31), "Apple pie"],
            MindTheButler = ["Garden", "The gardens", "Bingo.", new string('z', 17), "Beer"],
            RingForService =
            [
                new(" What does she\ngrow?", "Roses.", ["rose", "Tulips", "tulip", "Herbs", "Leeks", "Weeds"], "  "),
                new("what does she grow", "Nothing", ["Cacti", "Ferns", "Moss"]),
                new("Too few?", "Yes", ["No", "nope", new string('w', 41)]),
                new("What's in her glass?", "Wine", ["Water", "Juice", "Milk"]),
                null!,
            ],
        }.Tidied();

        Assert.Equal("Grandma's 70th", deck.Title);
        Assert.Equal(["Grandma on a surfboard", "Too many spaces"], deck.DoodleRelay);
        Assert.Equal(["Name a flower in her garden", "What does she always say?", "Wait for it..."], deck.FlockTogether);
        Assert.Equal(("In her kitchen", 16), (Assert.Single(deck.BlendIn).Topic, deck.BlendIn[0].Words.Count));
        Assert.Equal(["Knitting", "Apple pie"], deck.SlipUp);
        Assert.Equal(["Garden", "Bingo"], deck.MindTheButler);
        var question = Assert.Single(deck.RingForService); // only three wrong ones are kept, none of them the answer in other words
        Assert.Equal(("What does she grow?", "Roses", "Tulips, Herbs, Leeks", (string?)null), (question.Question, question.Answer, string.Join(", ", question.Wrong), question.Note));
        Assert.Empty(deck.Problems());
        // For grown-ups the beer stays.
        Assert.Contains("A beer fountain", (new PersonalDeck { Title = "x", Rating = ContentRating.Mature, DoodleRelay = ["A beer fountain"] }).Tidied().DoodleRelay);
    }

    [Fact]
    public void Tidying_survives_whatever_an_ai_sends()
    {
        var odd = GameJson.Deserialize<PersonalDeck>("""{"title":null,"doodleRelay":null,"blendIn":[{"topic":null,"words":null},null,{"topic":"Ok","words":[null]}],"slipUp":["Fine"],"ringForService":[null,{"question":null,"answer":null,"wrong":null}]}""").Tidied();
        Assert.Equal(("", 1), (odd.Title, odd.Count));
        Assert.Equal(PersonalDeck.MaxCards, new PersonalDeck { SlipUp = Enumerable.Range(0, 500).Select(i => $"Card {i}").ToList() }.Tidied().SlipUp.Count);
    }

    [Fact]
    public void A_host_hears_exactly_what_is_wrong_with_their_deck()
    {
        var problems = new PersonalDeck
        {
            Title = "", DoodleRelay = [new string('x', 61), "Twice", "twice"], BlendIn = [new("Too few", ["Rose"])],
            SlipUp = Enumerable.Range(0, 201).Select(i => $"Card {i}").ToList(), MindTheButler = ["Rose", "rose", "Roses"],
            RingForService = [new("Who won?", "Ana", ["Luis", ""])],
        }.Problems().ToList();
        Assert.Contains(problems, p => p.Contains("name of 1–60"));
        Assert.Contains(problems, p => p.Contains("must be 1–60 characters"));
        Assert.Contains(problems, p => p.Contains("“Twice” is in Doodle Relay twice"));
        Assert.Contains(problems, p => p.Contains("“Too few” needs 16 words, and has 1"));
        Assert.Contains(problems, p => p.Contains("Slip-Up: at most 200 cards"));
        Assert.Equal(["“Rose” is in Mind the Butler twice", "“Rose” and “Roses” in Mind the Butler are the same word"], problems.Where(p => p.Contains("Mind the Butler")));
        Assert.Contains(problems, p => p.Contains("“Who won?” needs 3 wrong answers, and has 2"));
        Assert.Contains("the deck is empty", new PersonalDeck { Title = "Nothing" }.Problems());
        // A host may say what our own Family decks may not.
        Assert.Empty(new PersonalDeck { Title = "Mexico", DoodleRelay = ["The Day of the Dead parade"] }.Problems());
    }

    [Fact]
    public void Trimming_drops_empty_lines_and_changes_nothing_else()
    {
        var deck = new PersonalDeck { Title = " Ours ", DoodleRelay = [" One ", "", "   ", "one"], BlendIn = [new("", []), new(" Topic ", [" a ", ""])],
            RingForService = [new("", " ", [""]), new(" Who? ", " Ana ", [" Luis ", ""], " ")] }.Trimmed();
        Assert.Equal("Ours", deck.Title);
        Assert.Equal(["One", "one"], deck.DoodleRelay);
        Assert.Equal(("Topic", 1), (Assert.Single(deck.BlendIn).Topic, deck.BlendIn[0].Words.Count));
        Assert.Equal(("Who?", "Ana", "Luis", (string?)null), (Assert.Single(deck.RingForService).Question, deck.RingForService[0].Answer, Assert.Single(deck.RingForService[0].Wrong), deck.RingForService[0].Note));
    }
}
