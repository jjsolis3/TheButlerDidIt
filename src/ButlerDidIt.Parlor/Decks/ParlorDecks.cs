using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Decks;

/// <summary>What the app needs from any game's deck: whether it's sound, and how big it is.</summary>
public interface IParlorDeck
{
    int Count { get; }
    IEnumerable<string> Problems();
}

/// <summary>Every game's prompts, written by us in content/parlor: one file per game.</summary>
public sealed record ParlorDecks(PromptDeck DoodleRelay, PromptDeck FlockTogether, TopicDeck BlendIn, SlipDeck SlipUp, WordDeck MindTheButler, TriviaDeck RingForService, WitDeck BestServedWitty, HouseDeck NobodyLeaves, TruthDeck PinchOfTruth, ScaleDeck SomewhereBetween)
{
    /// <summary>The longest text a card can be remembered by: what a host's parties have seen is kept in the database.</summary>
    public const int MaxCard = 160;

    public static ParlorDecks Load(string root)
    {
        T Deck<T>(ParlorGame game) => GameJson.Deserialize<T>(File.ReadAllText(Path.Combine(root, $"{game.Id}.json")));
        return new(Deck<PromptDeck>(ParlorGames.DoodleRelay), Deck<PromptDeck>(ParlorGames.FlockTogether), Deck<TopicDeck>(ParlorGames.BlendIn), Deck<SlipDeck>(ParlorGames.SlipUp), Deck<WordDeck>(ParlorGames.MindTheButler),
            Deck<TriviaDeck>(ParlorGames.RingForService), Deck<WitDeck>(ParlorGames.BestServedWitty), Deck<HouseDeck>(ParlorGames.NobodyLeaves), Deck<TruthDeck>(ParlorGames.PinchOfTruth), Deck<ScaleDeck>(ParlorGames.SomewhereBetween));
    }

    public IEnumerable<(ParlorGame Game, IParlorDeck Deck)> All =>
        [(ParlorGames.DoodleRelay, DoodleRelay), (ParlorGames.FlockTogether, FlockTogether), (ParlorGames.BlendIn, BlendIn), (ParlorGames.SlipUp, SlipUp), (ParlorGames.MindTheButler, MindTheButler),
            (ParlorGames.RingForService, RingForService), (ParlorGames.BestServedWitty, BestServedWitty), (ParlorGames.NobodyLeaves, NobodyLeaves), (ParlorGames.PinchOfTruth, PinchOfTruth), (ParlorGames.SomewhereBetween, SomewhereBetween)];

    /// <summary>Every card, board and rule a party of this kind can be dealt, by the text that remembers it's been seen.</summary>
    public IEnumerable<string> CardsFor(ContentRating rating) =>
        [.. DoodleRelay.For(rating), .. FlockTogether.For(rating), .. BlendIn.For(rating).Select(b => b.Topic), .. SlipUp.For(rating), .. SlipUp.Rules, .. MindTheButler.For(rating),
            .. RingForService.For(rating).Select(q => q.Question), .. BestServedWitty.For(rating),
            .. NobodyLeaves.Houses.Select(h => h.Name), .. NobodyLeaves.For(rating), .. PinchOfTruth.For(rating).Select(c => c.Question), .. SomewhereBetween.For(rating)];

    /// <summary>Every problem with every deck. The app refuses to start with any, like a broken mystery or room.</summary>
    public List<string> Problems() => All.SelectMany(d => d.Deck.Problems().Select(p => $"{d.Game.Id}: {p}")).ToList();
}

/// <summary>Checks every deck shares.</summary>
internal static class DeckChecks
{
    // Children play the Family decks: silly is fine, gruesome, rude or boozy isn't.
    private static readonly string[] NotForFamilies =
        ["blood", "kill", "murder", "corpse", "gore", "dead", "death", "drunk", "beer", "wine", "vodka", "tequila", "hangover", "sexy", "naked", "nude", "gun", "knife"];

    public static IEnumerable<string> ForFamilies(IEnumerable<string> texts) => texts
        .Where(p => p.ToLowerInvariant().Split(' ', '-').Any(w => NotForFamilies.Contains(w.Trim(',', '.', '!', '?'))))
        .Select(p => $"“{p}” isn't right for a Family party");

    public static IEnumerable<string> Lengths(IEnumerable<string> texts, int max) => texts
        .Where(p => p.Trim().Length is 0 || p.Length > max || p != p.Trim())
        .Select(p => $"“{p}” must be 1–{max} characters, with no spaces around it");

    public static IEnumerable<string> Twice(string where, IEnumerable<string> texts) => texts
        .GroupBy(p => p.ToLowerInvariant()).Where(g => g.Count() > 1).Select(g => $"“{g.First()}” is in {where} twice");

    /// <summary>"Star" and "Stars" on one board couldn't be told apart when the clues are checked.</summary>
    public static IEnumerable<string> SameWords(string where, IReadOnlyList<string> words)
    {
        for (var i = 0; i < words.Count; i++)
            for (var j = i + 1; j < words.Count; j++)
                if (LooseText.SameThing(words[i], words[j])) yield return $"“{words[i]}” and “{words[j]}” in {where} are the same word";
    }
}

/// <summary>Short prompts, for a Family party and for a grown-up one: phrases to draw, or questions to answer.</summary>
public record PromptDeck : IParlorDeck
{
    public IReadOnlyList<string> Family { get; init; } = [];
    public IReadOnlyList<string> Mature { get; init; } = [];

    public const int MaxLength = 60;

    /// <summary>Enough for a few rounds, even at a full table, before anything comes up again.</summary>
    public const int MinPrompts = 5 * ParlorGames.MaxPlayers;

    protected virtual int Longest => MaxLength;

    public int Count => Family.Count + Mature.Count;

    public IReadOnlyList<string> For(ContentRating rating) => rating == ContentRating.Family ? Family : Mature;

    public IEnumerable<string> Problems() => [.. Problems("family", Family), .. Problems("mature", Mature), .. DeckChecks.ForFamilies(Family)];

    private IEnumerable<string> Problems(string name, IReadOnlyList<string> deck) =>
    [
        .. deck.Count < MinPrompts ? [$"the {name} deck needs at least {MinPrompts} prompts, and has {deck.Count}"] : Array.Empty<string>(),
        .. DeckChecks.Lengths(deck, Longest), .. DeckChecks.Twice($"the {name} deck", deck),
    ];
}

/// <summary>Best Served Witty's prompts. They set up a joke, and that takes more words.</summary>
public sealed record WitDeck : PromptDeck
{
    public new const int MaxLength = 100;

    protected override int Longest => MaxLength;
}

/// <summary>Blend In's boards: a topic and the words on it, one of which is the secret.</summary>
public sealed record TopicDeck : IParlorDeck
{
    public IReadOnlyList<WordGrid> Family { get; init; } = [];
    public IReadOnlyList<WordGrid> Mature { get; init; } = [];

    /// <summary>Four by four: readable from the sofa, and enough words that one clue can't give the secret away.</summary>
    public const int WordsPerTopic = 16;
    public const int MinTopics = 20;
    public const int MaxLength = 20;

    public int Count => Family.Count + Mature.Count;

    public IReadOnlyList<WordGrid> For(ContentRating rating) => rating == ContentRating.Family ? Family : Mature;

    public IEnumerable<string> Problems() => [.. Problems("family", Family), .. Problems("mature", Mature), .. DeckChecks.ForFamilies(Family.SelectMany(t => t.Words.Prepend(t.Topic)))];

    private static IEnumerable<string> Problems(string name, IReadOnlyList<WordGrid> deck)
    {
        if (deck.Count < MinTopics) yield return $"the {name} deck needs at least {MinTopics} topics, and has {deck.Count}";
        foreach (var p in DeckChecks.Twice($"the {name} deck", deck.Select(t => t.Topic))) yield return p;
        foreach (var p in deck.SelectMany(t => t.Problems())) yield return p;
    }
}

public sealed record WordGrid(string Topic, IReadOnlyList<string> Words)
{
    public IEnumerable<string> Problems()
    {
        if (Words.Count != TopicDeck.WordsPerTopic) yield return $"“{Topic}” needs {TopicDeck.WordsPerTopic} words, and has {Words.Count}";
        foreach (var p in DeckChecks.Lengths(Words.Prepend(Topic), TopicDeck.MaxLength)) yield return p;
        foreach (var p in DeckChecks.SameWords($"“{Topic}”", Words)) yield return p;
    }
}

/// <summary>Slip-Up's phrases to describe, and the rules to describe them by. The rules are for everyone, so there's one list.</summary>
public sealed record SlipDeck : IParlorDeck
{
    public IReadOnlyList<string> Family { get; init; } = [];
    public IReadOnlyList<string> Mature { get; init; } = [];
    public IReadOnlyList<string> Rules { get; init; } = [];

    /// <summary>A phrase takes ten seconds or so, and a full table describes for twelve minutes.</summary>
    public const int MinPhrases = 100;

    /// <summary>Enough for three rounds with a full table.</summary>
    public const int MinRules = 20;
    public const int MaxPhrase = 30;
    public const int MaxRule = 50;

    public int Count => Family.Count + Mature.Count + Rules.Count;

    public IReadOnlyList<string> For(ContentRating rating) => rating == ContentRating.Family ? Family : Mature;

    public IEnumerable<string> Problems() =>
    [
        .. Problems("family", Family, MinPhrases, MaxPhrase), .. Problems("mature", Mature, MinPhrases, MaxPhrase), .. Problems("rules", Rules, MinRules, MaxRule),
        .. DeckChecks.ForFamilies(Family.Concat(Rules)),
    ];

    private static IEnumerable<string> Problems(string name, IReadOnlyList<string> deck, int min, int max) =>
    [
        .. deck.Count < min ? [$"the {name} deck needs at least {min}, and has {deck.Count}"] : Array.Empty<string>(),
        .. DeckChecks.Lengths(deck, max), .. DeckChecks.Twice($"the {name} deck", deck),
    ];
}

/// <summary>Mind the Butler's words, one for each door. A grown-up party is dealt both lists: a harmless word is as good there.</summary>
public sealed record WordDeck : IParlorDeck
{
    public IReadOnlyList<string> Family { get; init; } = [];

    /// <summary>Extra words for grown-ups.</summary>
    public IReadOnlyList<string> Mature { get; init; } = [];

    public const int WordsPerBoard = 20;

    /// <summary>Fifteen boards before a word comes back.</summary>
    public const int MinWords = 15 * WordsPerBoard;

    /// <summary>It has to fit on a door, readable from the sofa.</summary>
    public const int MaxLength = 16;

    public int Count => Family.Count + Mature.Count;

    public IReadOnlyList<string> For(ContentRating rating) => rating == ContentRating.Family ? Family : [.. Family, .. Mature];

    public IEnumerable<string> Problems()
    {
        var all = For(ContentRating.Mature);
        return
        [
            .. Family.Count < MinWords ? [$"the family deck needs at least {MinWords} words, and has {Family.Count}"] : Array.Empty<string>(),
            .. DeckChecks.Lengths(all, MaxLength), .. DeckChecks.SameWords("the deck", all), .. DeckChecks.ForFamilies(Family),
        ];
    }
}

/// <summary>Ring for Service's questions.</summary>
public sealed record TriviaDeck : IParlorDeck
{
    public IReadOnlyList<TriviaCard> Family { get; init; } = [];
    public IReadOnlyList<TriviaCard> Mature { get; init; } = [];

    /// <summary>Eight rounds. A question can only be asked once: the second time, everybody knows it.</summary>
    public const int MinQuestions = 80;

    public int Count => Family.Count + Mature.Count;

    public IReadOnlyList<TriviaCard> For(ContentRating rating) => rating == ContentRating.Family ? Family : Mature;

    public IEnumerable<string> Problems() => [.. Problems("family", Family), .. Problems("mature", Mature), .. DeckChecks.ForFamilies(Family.SelectMany(q => q.Texts))];

    private static IEnumerable<string> Problems(string name, IReadOnlyList<TriviaCard> deck) =>
    [
        .. deck.Count < MinQuestions ? [$"the {name} deck needs at least {MinQuestions} questions, and has {deck.Count}"] : Array.Empty<string>(),
        .. DeckChecks.Twice($"the {name} deck", deck.Select(q => q.Question)), .. deck.SelectMany(q => q.Problems()),
    ];
}

/// <param name="Wrong">Three that somebody might believe.</param>
/// <param name="Note">A line to go with the answer: why, or what else is true. Can be left out.</param>
public record TriviaCard(string Question, string Answer, IReadOnlyList<string> Wrong, string? Note = null)
{
    public const int WrongAnswers = 3;

    /// <summary>Somebody has to want to ring before the end of it.</summary>
    public const int MaxQuestion = 120;

    /// <summary>It has to fit on a button, on a phone.</summary>
    public const int MaxAnswer = 40;
    public const int MaxNote = 140;

    internal IEnumerable<string> Texts => [Question, Answer, .. Wrong, Note ?? ""];

    public virtual IEnumerable<string> Problems()
    {
        foreach (var p in DeckChecks.Lengths([Question], MaxQuestion).Concat(DeckChecks.Lengths([Answer, .. Wrong], MaxAnswer))) yield return p;
        if (Note is not null) foreach (var p in DeckChecks.Lengths([Note], MaxNote)) yield return p;
        if (Wrong.Count != WrongAnswers) yield return $"“{Question}” needs {WrongAnswers} wrong answers, and has {Wrong.Count}";
        foreach (var p in DeckChecks.SameWords($"“{Question}”", [Answer, .. Wrong])) yield return p;
    }
}

/// <summary>A Pinch of Truth's questions: their answers are true, and hard to believe.</summary>
public sealed record TruthDeck : IParlorDeck
{
    public IReadOnlyList<TruthCard> Family { get; init; } = [];

    /// <summary>Extra ones for grown-ups.</summary>
    public IReadOnlyList<TruthCard> Mature { get; init; } = [];

    /// <summary>A dozen rounds. Like trivia, a question only works once.</summary>
    public const int MinQuestions = 60;

    public int Count => Family.Count + Mature.Count;

    public IReadOnlyList<TruthCard> For(ContentRating rating) => rating == ContentRating.Family ? Family : [.. Family, .. Mature];

    public IEnumerable<string> Problems()
    {
        var all = For(ContentRating.Mature);
        return
        [
            .. Family.Count < MinQuestions ? [$"the family deck needs at least {MinQuestions} questions, and has {Family.Count}"] : Array.Empty<string>(),
            .. DeckChecks.Twice("the deck", all.Select(c => c.Question)), .. all.SelectMany(c => c.Problems()),
            .. all.Where(c => string.IsNullOrWhiteSpace(c.Source)).Select(c => $"“{c.Question}” needs a source: is it true?"),
            .. DeckChecks.ForFamilies(Family.SelectMany(c => c.Texts)),
        ];
    }
}

/// <param name="Also">Other ways to say the answer. Somebody who writes one of these knows it.</param>
/// <param name="Source">Where it can be looked up. For whoever keeps the deck: no screen shows it.</param>
public sealed record TruthCard(string Question, string Answer, IReadOnlyList<string> Wrong, string? Note = null, IReadOnlyList<string>? Also = null, string? Source = null)
    : TriviaCard(Question, Answer, Wrong, Note)
{
    public override IEnumerable<string> Problems() =>
        [.. base.Problems(), .. Wrong.Where(w => (Also ?? []).Any(a => LooseText.SameThing(a, w))).Select(w => $"“{w}” is both true and false in “{Question}”")];
}

/// <summary>Somewhere Between's lines, each written as its two ends: "Cold / Hot".</summary>
public sealed record ScaleDeck : IParlorDeck
{
    public IReadOnlyList<string> Family { get; init; } = [];

    /// <summary>Extra ones for grown-ups.</summary>
    public IReadOnlyList<string> Mature { get; init; } = [];

    /// <summary>A dozen people use up twelve a round.</summary>
    public const int MinScales = 90;

    public int Count => Family.Count + Mature.Count;

    public IReadOnlyList<string> For(ContentRating rating) => rating == ContentRating.Family ? Family : [.. Family, .. Mature];

    public IEnumerable<string> Problems()
    {
        var all = For(ContentRating.Mature);
        return
        [
            .. Family.Count < MinScales ? [$"the family deck needs at least {MinScales} lines, and has {Family.Count}"] : Array.Empty<string>(),
            .. DeckChecks.Twice("the deck", all), .. Scale.Problems(all), .. DeckChecks.ForFamilies(Family),
        ];
    }
}

/// <summary>Two opposites, with everything else somewhere between them.</summary>
public sealed record Scale(string Left, string Right)
{
    public const string Slash = " / ";

    /// <summary>It stands at the end of a line on the TV, and on a phone.</summary>
    public const int MaxEnd = 24;

    public const int MaxLength = 2 * MaxEnd + 3;

    public override string ToString() => Left + Slash + Right;

    /// <summary>Its two ends, or null when it isn't two different ones of the right length.</summary>
    public static Scale? TryRead(string line) =>
        line.Split(Slash) is [var left, var right] && !DeckChecks.Lengths([left, right], MaxEnd).Any() && !LooseText.SameThing(left, right) ? new(left, right) : null;

    public static Scale Read(string line) => TryRead(line) ?? throw new InvalidOperationException($"“{line}” isn't a line between two opposites.");

    public static IEnumerable<string> Problems(IEnumerable<string> lines) =>
        lines.Where(l => TryRead(l) is null).Select(l => $"“{l}” must be two opposites with a slash between them, like “Cold / Hot”, each 1–{MaxEnd} characters");

    /// <summary>
    /// Words that may stand at one end and still give nothing away: a clue shouldn't be sent back over a "the". Words of one
    /// or two letters never count. "Not" isn't one of these: for "Not a sport / A sport" it says it all.
    /// </summary>
    private static readonly HashSet<string> SayNothing = ["all", "and", "can", "for", "its", "just", "much", "one", "that", "the", "this", "too", "very", "way", "when", "with", "you", "your"];

    /// <summary>A word of the text that one end has and the other hasn't: for "A bad gift / A great gift" that's "bad" and "great".</summary>
    public string? WordIn(string text)
    {
        static string[] Words(string t) => t.Split([' ', '-', ',', '.', '!', '?', '/', '“', '”', '"'], StringSplitOptions.RemoveEmptyEntries);
        var (left, right) = (Words(Left), Words(Right));
        var telling = left.Where(w => !right.Any(x => LooseText.SameThing(w, x))).Concat(right.Where(w => !left.Any(x => LooseText.SameThing(w, x)))).Where(w => w.Length >= 3 && !SayNothing.Contains(LooseText.Normalize(w))).ToList();
        return Words(text).FirstOrDefault(w => telling.Any(t => LooseText.SameThing(t, w)));
    }
}

/// <summary>Nobody Leaves This House: the houses, what goes missing in them, and how the TV tells the morning's news.</summary>
public sealed record HouseDeck : IParlorDeck
{
    public IReadOnlyList<House> Houses { get; init; } = [];

    /// <summary>Somebody was locked up in the night. Each has <c>{name}</c> in it.</summary>
    public IReadOnlyList<string> Found { get; init; } = [];

    /// <summary>Nobody was.</summary>
    public IReadOnlyList<string> Quiet { get; init; } = [];

    /// <summary>Things that go missing, as they'd be in a list: "the silver teapot".</summary>
    public IReadOnlyList<string> Family { get; init; } = [];

    /// <summary>Extra things for grown-ups.</summary>
    public IReadOnlyList<string> Mature { get; init; } = [];

    public const int MinHouses = 20;
    public const int MinLines = 12;

    /// <summary>A dozen games at a full table.</summary>
    public const int MinLoot = 60;
    public const int MaxLoot = 40;
    private const int MaxName = 30;
    private const int MaxLine = 140;

    public int Count => Houses.Count + Found.Count + Quiet.Count + Family.Count + Mature.Count;

    public IReadOnlyList<string> For(ContentRating rating) => rating == ContentRating.Family ? Family : [.. Family, .. Mature];

    public IEnumerable<string> Problems() =>
    [
        .. AtLeast("houses", Houses.Count, MinHouses), .. AtLeast("found lines", Found.Count, MinLines), .. AtLeast("quiet lines", Quiet.Count, MinLines), .. AtLeast("family list", Family.Count, MinLoot),
        .. DeckChecks.Lengths(Houses.Select(h => h.Name), MaxName), .. DeckChecks.Lengths([.. Houses.Select(h => h.Why), .. Found, .. Quiet], MaxLine), .. DeckChecks.Lengths(For(ContentRating.Mature), MaxLoot),
        .. DeckChecks.Twice("the houses", Houses.Select(h => h.Name)), .. DeckChecks.Twice("the lines", Found.Concat(Quiet)), .. DeckChecks.Twice("the lists", For(ContentRating.Mature)),
        .. Found.Where(x => !x.Contains("{name}")).Select(x => $"“{x}” doesn't say who, with {{name}}"),
        .. DeckChecks.ForFamilies([.. Houses.SelectMany(h => new[] { h.Name, h.Why }), .. Found, .. Quiet, .. Family]),
    ];

    private static IEnumerable<string> AtLeast(string what, int count, int min) => count < min ? [$"the {what} need at least {min}, and there are {count}"] : [];
}

/// <param name="Why">Why nobody can leave it tonight.</param>
public sealed record House(string Name, string Why);
