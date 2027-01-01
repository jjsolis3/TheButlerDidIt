using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Decks;

/// <summary>
/// One host's own deck (#164), for every game at once: written by the AI about their evening, or by hand. It can be
/// small, or leave a game out: when it has nothing new left, the game carries on with our deck. The names are the
/// games', as in <see cref="ParlorDecks"/>, so a deck in the database, in the AI's answer and in a party look the same.
/// </summary>
public sealed record PersonalDeck
{
    /// <summary>What it's called on the host's shelf, and on the TV.</summary>
    public string Title { get; init; } = "";

    /// <summary>A grown-up deck is never dealt at a Family party.</summary>
    public ContentRating Rating { get; init; }

    /// <summary>Phrases to draw.</summary>
    public IReadOnlyList<string> DoodleRelay { get; init; } = [];

    /// <summary>Questions to answer alike.</summary>
    public IReadOnlyList<string> FlockTogether { get; init; } = [];

    public IReadOnlyList<WordGrid> BlendIn { get; init; } = [];

    /// <summary>Phrases to describe. The rules are always ours: they're about how people talk, not what about.</summary>
    public IReadOnlyList<string> SlipUp { get; init; } = [];

    /// <summary>Words for the doors. Half a board comes from here, and the rest from ours.</summary>
    public IReadOnlyList<string> MindTheButler { get; init; } = [];

    /// <summary>Questions with their answers.</summary>
    public IReadOnlyList<TriviaCard> RingForService { get; init; } = [];

    /// <summary>Prompts for a funny answer.</summary>
    public IReadOnlyList<string> BestServedWitty { get; init; } = [];

    /// <summary>Things that go missing in Nobody Leaves This House.</summary>
    public IReadOnlyList<string> NobodyLeaves { get; init; } = [];

    /// <summary>Questions for A Pinch of Truth: what's true, and what the house makes up about it.</summary>
    public IReadOnlyList<TriviaCard> PinchOfTruth { get; init; } = [];

    /// <summary>Lines between two opposites, as in our own deck: "Cold / Hot".</summary>
    public IReadOnlyList<string> SomewhereBetween { get; init; } = [];

    public const int MaxTitle = 60;

    /// <summary>The most of anything in one deck. The whole deck travels with its party, so it can't grow without end.</summary>
    public const int MaxCards = 200;
    public const int MaxBoards = 30;
    public const int MaxQuestions = 100;

    public int Count => DoodleRelay.Count + FlockTogether.Count + BlendIn.Count + SlipUp.Count + MindTheButler.Count + RingForService.Count + BestServedWitty.Count + NobodyLeaves.Count + PinchOfTruth.Count + SomewhereBetween.Count;

    /// <summary>
    /// What's wrong with it, in words its host can act on. There's no check for Family words here: the host knows their
    /// own family, and "The Day of the Dead parade" may be just right. What the AI writes is checked (<see cref="Tidied"/>).
    /// </summary>
    public IEnumerable<string> Problems()
    {
        if (Title.Trim().Length is 0 or > MaxTitle) yield return $"give the deck a name of 1–{MaxTitle} characters";
        if (Count == 0) yield return "the deck is empty";
        foreach (var p in Problems(ParlorGames.DoodleRelay, DoodleRelay, PromptDeck.MaxLength)) yield return p;
        foreach (var p in Problems(ParlorGames.FlockTogether, FlockTogether, PromptDeck.MaxLength)) yield return p;
        foreach (var p in Problems(ParlorGames.SlipUp, SlipUp, SlipDeck.MaxPhrase)) yield return p;
        foreach (var p in Problems(ParlorGames.MindTheButler, MindTheButler, WordDeck.MaxLength)) yield return p;
        // (Its own check, and only where the one for exact repeats has nothing to say, so that nothing's reported twice.)
        foreach (var p in DeckChecks.SameWords(ParlorGames.MindTheButler.Title, MindTheButler.DistinctBy(w => w.ToLowerInvariant()).ToList())) yield return p;
        foreach (var p in Problems(ParlorGames.BestServedWitty, BestServedWitty, WitDeck.MaxLength)) yield return p;
        foreach (var p in Problems(ParlorGames.NobodyLeaves, NobodyLeaves, HouseDeck.MaxLoot)) yield return p;
        foreach (var p in Problems(ParlorGames.SomewhereBetween, SomewhereBetween, Scale.MaxLength).Concat(Scale.Problems(SomewhereBetween.Where(l => l.Length is > 0 and <= Scale.MaxLength)))) yield return p;
        if (BlendIn.Count > MaxBoards) yield return $"{ParlorGames.BlendIn.Title}: at most {MaxBoards} boards";
        foreach (var p in DeckChecks.Twice(ParlorGames.BlendIn.Title, BlendIn.Select(b => b.Topic)).Concat(BlendIn.SelectMany(b => b.Problems()))) yield return p;
        foreach (var p in Problems(ParlorGames.RingForService, RingForService).Concat(Problems(ParlorGames.PinchOfTruth, PinchOfTruth))) yield return p;
    }

    private static IEnumerable<string> Problems(ParlorGame game, IReadOnlyList<TriviaCard> cards) =>
    [
        .. cards.Count > MaxQuestions ? [$"{game.Title}: at most {MaxQuestions} questions"] : Array.Empty<string>(),
        .. DeckChecks.Twice(game.Title, cards.Select(q => q.Question)), .. cards.SelectMany(q => q.Problems()),
    ];

    private static IEnumerable<string> Problems(ParlorGame game, IReadOnlyList<string> cards, int max) =>
    [
        .. cards.Count > MaxCards ? [$"{game.Title}: at most {MaxCards} cards"] : Array.Empty<string>(),
        .. DeckChecks.Lengths(cards, max), .. DeckChecks.Twice(game.Title, cards),
    ];

    /// <summary>
    /// The deck with everything unusable left out: cards that are empty, too long or there twice, boards without enough
    /// different words, and anything that isn't for children in a Family deck. What's left always passes
    /// <see cref="Problems()"/>, unless nothing is left. For what the AI writes: one bad line shouldn't cost the whole deck.
    /// </summary>
    public PersonalDeck Tidied()
    {
        List<string> Cards(IEnumerable<string?>? cards, int max, Func<string, string, bool>? same = null)
        {
            var kept = new List<string>();
            foreach (var card in (cards ?? []).Select(Clean))
            {
                if (card.Length is 0 || card.Length > max || kept.Count == MaxCards || !Suits(card)) continue;
                // "A cat on a bike" and "a cat on a bike." are the same card.
                if (!kept.Any(k => same?.Invoke(k, card) ?? LooseText.Normalize(k) == LooseText.Normalize(card))) kept.Add(card);
            }
            return kept;
        }

        var boards = new List<WordGrid>();
        foreach (var board in BlendIn ?? [])
        {
            var topic = Clean(board?.Topic);
            if (topic.Length is 0 or > TopicDeck.MaxLength || boards.Count == MaxBoards || !Suits(topic) || boards.Any(b => LooseText.SameThing(b.Topic, topic))) continue;
            var words = new List<string>();
            foreach (var word in (board!.Words ?? []).Select(Clean))
                if (word.Length is > 0 and <= TopicDeck.MaxLength && Suits(word) && !words.Any(w => LooseText.SameThing(w, word))) words.Add(word);
            if (words.Count >= TopicDeck.WordsPerTopic) boards.Add(new(topic, words.Take(TopicDeck.WordsPerTopic).ToList()));
        }

        List<TriviaCard> Questions(IEnumerable<TriviaCard?>? cards)
        {
            var kept = new List<TriviaCard>();
            foreach (var card in cards ?? [])
            {
                var (question, answer, note) = (Clean(card?.Question), Clean(card?.Answer), Clean(card?.Note));
                var wrong = new List<string>();
                foreach (var w in (card?.Wrong ?? []).Select(Clean))
                    if (w.Length is > 0 and <= TriviaCard.MaxAnswer && !LooseText.SameThing(w, answer) && !wrong.Any(x => LooseText.SameThing(x, w))) wrong.Add(w);
                var tidy = new TriviaCard(question, answer, wrong.Take(TriviaCard.WrongAnswers).ToList(), note.Length is > 0 and <= TriviaCard.MaxNote ? note : null);
                if (kept.Count < MaxQuestions && !tidy.Problems().Any() && tidy.Texts.All(Suits) && !kept.Any(q => LooseText.Normalize(q.Question) == LooseText.Normalize(question))) kept.Add(tidy);
            }
            return kept;
        }

        var title = Clean(Title);
        return this with
        {
            Title = title.Length > MaxTitle ? title[..MaxTitle].TrimEnd() : title,
            DoodleRelay = Cards(DoodleRelay, PromptDeck.MaxLength), FlockTogether = Cards(FlockTogether, PromptDeck.MaxLength),
            BlendIn = boards, SlipUp = Cards(SlipUp, SlipDeck.MaxPhrase), MindTheButler = Cards(MindTheButler, WordDeck.MaxLength, LooseText.SameThing),
            RingForService = Questions(RingForService), PinchOfTruth = Questions(PinchOfTruth), BestServedWitty = Cards(BestServedWitty, WitDeck.MaxLength), NobodyLeaves = Cards(NobodyLeaves, HouseDeck.MaxLoot), SomewhereBetween = Cards(SomewhereBetween?.Where(l => Scale.TryRead(Clean(l)) is not null), Scale.MaxLength),
        };

        bool Suits(string text) => Rating != ContentRating.Family || !DeckChecks.ForFamilies([text]).Any();
    }

    /// <summary>One line, without the full stop or quotation marks around it that people and AIs add.</summary>
    private static string Clean(string? text)
    {
        var line = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length > 1 && (line[0], line[^1]) is ('"', '"') or ('“', '”')) line = line[1..^1].Trim();
        return line.EndsWith('.') && !line.EndsWith("..") ? line[..^1].TrimEnd() : line;
    }

    /// <summary>
    /// The same deck as its host typed it, without stray spaces and empty lines. Anything else that's wrong with it is
    /// theirs to put right, so it stays for <see cref="Problems()"/> to point at.
    /// </summary>
    public PersonalDeck Trimmed()
    {
        static List<string> Lines(IEnumerable<string?>? lines) => (lines ?? []).Select(x => x?.Trim() ?? "").Where(x => x.Length > 0).ToList();
        static List<TriviaCard> Questions(IEnumerable<TriviaCard?>? cards) => (cards ?? [])
            .Select(q => new TriviaCard(q?.Question?.Trim() ?? "", q?.Answer?.Trim() ?? "", Lines(q?.Wrong), q?.Note?.Trim() is { Length: > 0 } note ? note : null))
            .Where(q => q.Texts.Any(x => x.Length > 0)).ToList();
        return this with
        {
            Title = Title?.Trim() ?? "", DoodleRelay = Lines(DoodleRelay), FlockTogether = Lines(FlockTogether), SlipUp = Lines(SlipUp), MindTheButler = Lines(MindTheButler), BestServedWitty = Lines(BestServedWitty), NobodyLeaves = Lines(NobodyLeaves), SomewhereBetween = Lines(SomewhereBetween),
            BlendIn = (BlendIn ?? []).Select(b => new WordGrid(b?.Topic?.Trim() ?? "", Lines(b?.Words))).Where(b => b.Topic.Length > 0 || b.Words.Count > 0).ToList(),
            RingForService = Questions(RingForService), PinchOfTruth = Questions(PinchOfTruth),
        };
    }
}
