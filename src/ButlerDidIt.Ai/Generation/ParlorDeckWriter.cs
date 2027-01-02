using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Decks;
using Microsoft.Extensions.AI;

namespace ButlerDidIt.Ai.Generation;

/// <param name="About">What the evening is about, in the host's own words: "our trip to Mexico", "Grandma's 70th, she loves roses and bingo".</param>
public sealed record ParlorDeckRequest(string About, ContentRating ContentRating);

/// <param name="Warnings">What the host should know about it, e.g. that one game got few cards.</param>
public sealed record ParlorDeckResult(PersonalDeck Deck, IReadOnlyList<string> Warnings);

/// <summary>
/// Writes one host's own deck for every parlor game (#164), in a single call: short lines, so it's quick and cheap.
///
/// A mystery with one broken clue can't be solved, so the other writers start over until everything is right. A deck is
/// different: its cards don't depend on each other. So the good ones are kept (<see cref="PersonalDeck.Tidied"/>), and
/// only what's missing is asked for again. And since our own deck carries on where a personal one ends, a deck that's
/// still a little short after that is worth having, with a warning.
/// </summary>
public sealed class ParlorDeckWriter(AiGateway ai)
{
    public const string WriteTask = "parlor-deck-write";
    public const int MaxAbout = 400;
    public const int MaxRepairs = 2;

    /// <summary>One game's share: how many cards to ask for, and the fewest worth having without asking again.</summary>
    private sealed record Share(ParlorGame Game, string Key, int Ask, int Fewest, string What, Func<PersonalDeck, int> Count);

    private static readonly IReadOnlyList<Share> Shares =
    [
        // Two rounds at a full table of twelve, so the third round isn't somebody else's deck.
        new(ParlorGames.DoodleRelay, "doodleRelay", 40, 24, "phrases to draw", d => d.DoodleRelay.Count),
        new(ParlorGames.FlockTogether, "flockTogether", 24, 12, "questions", d => d.FlockTogether.Count),
        new(ParlorGames.BlendIn, "blendIn", 8, 4, "boards", d => d.BlendIn.Count),
        new(ParlorGames.SlipUp, "slipUp", 50, 30, "phrases to describe", d => d.SlipUp.Count),
        // Ten go on each board, next to ten of ours.
        new(ParlorGames.MindTheButler, "mindTheButler", 40, 20, "words for doors", d => d.MindTheButler.Count),
        // Two rounds of ten.
        new(ParlorGames.RingForService, "ringForService", 20, 10, "trivia questions", d => d.RingForService.Count),
        // A round for six. Everyone hears every one of them, so they're used up fast.
        new(ParlorGames.BestServedWitty, "bestServedWitty", 18, 8, "prompts for funny answers", d => d.BestServedWitty.Count),
        // One goes missing every night, so that's a few games.
        new(ParlorGames.NobodyLeaves, "nobodyLeaves", 15, 6, "things that go missing", d => d.NobodyLeaves.Count),
        // Two rounds of five.
        new(ParlorGames.PinchOfTruth, "pinchOfTruth", 10, 5, "questions with a hard to believe answer", d => d.PinchOfTruth.Count),
        // Two rounds for four, and more for a full table.
        new(ParlorGames.SomewhereBetween, "somewhereBetween", 20, 10, "pairs of opposites", d => d.SomewhereBetween.Count),
    ];

    public async Task<ParlorDeckResult> WriteAsync(ParlorDeckRequest request, AiCallContext context, IProgress<string>? progress, CancellationToken ct)
    {
        var conversation = new List<ChatMessage> { new(ChatRole.User, Instructions(request)) };
        var deck = new PersonalDeck { Rating = request.ContentRating };

        progress?.Report("Writing cards about your evening…");
        for (var attempt = 0; ; attempt++)
        {
            string text;
            try
            {
                text = await ai.CompleteAsync(AiRole.Storyteller, System(request.ContentRating), conversation,
                    context with { Purpose = attempt == 0 ? "generate-parlor-deck" : "repair-parlor-deck" }, maxOutputTokens: 12_000, jsonOutput: true, ct);
            }
            catch (AiException) when (deck.Count > 0)
            {
                break; // the cards there are beat no cards at all
            }

            string complaint;
            try
            {
                deck = Add(deck, JsonExtraction.Parse<PersonalDeck>(text));
                var missing = Short(deck).ToList();
                if (missing.Count == 0) break;
                complaint = "Some cards couldn't be used: too long, there twice, without 16 different words, or not right for this party. I kept the rest. " +
                    "Write these new ones, different from everything above:\n- " +
                    string.Join("\n- ", missing.Select(s => $"\"{s.Key}\": {s.Ask - s.Count(deck)} more {s.What}"));
            }
            catch (AiCallFailedException ex)
            {
                complaint = ex.Message + " Write the whole deck again.";
            }

            if (attempt == MaxRepairs) break;
            progress?.Report("Replacing the cards that don't work…");
            conversation.Add(new ChatMessage(ChatRole.Assistant, text.Length > 20_000 ? text[..20_000] : text));
            conversation.Add(new ChatMessage(ChatRole.User, $"TASK: {WriteTask}\n{complaint}\n\nReply with a single JSON object in the same format, and nothing else."));
        }

        if (deck.Count == 0) throw new AiCallFailedException("The Storyteller couldn't write a usable deck this time. Please try again, or describe the evening differently.");
        if (deck.Title.Length == 0) deck = deck with { Title = TitleFrom(request.About) };
        return new(deck, Short(deck).Select(s => s.Count(deck) == 0
            ? $"{s.Game.Title} got no cards of its own, so it will play with our deck."
            : $"{s.Game.Title} got only {s.Count(deck)}. Our own deck carries on when they're used up.").ToList());
    }

    private static IEnumerable<Share> Short(PersonalDeck deck) => Shares.Where(s => s.Count(deck) < s.Fewest);

    /// <summary>What's usable of the new cards, after the ones already kept: a repeat is dropped, never the original.</summary>
    private static PersonalDeck Add(PersonalDeck deck, PersonalDeck more) => (deck with
    {
        Title = deck.Title.Length > 0 ? deck.Title : more.Title,
        DoodleRelay = [.. deck.DoodleRelay, .. more.DoodleRelay ?? []], FlockTogether = [.. deck.FlockTogether, .. more.FlockTogether ?? []],
        BlendIn = [.. deck.BlendIn, .. more.BlendIn ?? []], SlipUp = [.. deck.SlipUp, .. more.SlipUp ?? []],
        MindTheButler = [.. deck.MindTheButler, .. more.MindTheButler ?? []], RingForService = [.. deck.RingForService, .. more.RingForService ?? []],
        BestServedWitty = [.. deck.BestServedWitty, .. more.BestServedWitty ?? []], NobodyLeaves = [.. deck.NobodyLeaves, .. more.NobodyLeaves ?? []], PinchOfTruth = [.. deck.PinchOfTruth, .. more.PinchOfTruth ?? []], SomewhereBetween = [.. deck.SomewhereBetween, .. more.SomewhereBetween ?? []],
    }).Tidied();

    private static string TitleFrom(string about)
    {
        var words = about.Trim().ReplaceLineEndings(" ");
        return words.Length <= 40 ? words : words[..40].TrimEnd() + "…";
    }

    private static string System(ContentRating rating) => $"""
        You write the cards for an evening of quick party games about one group's own theme: a trip, a birthday, a family,
        a hobby. A TV shows the game and everybody plays on their phone. The people the evening is about are in the room.

        For every card:
        - About the host's theme. Take about half straight from what the host wrote, and half from what anyone connects with it.
        - Anybody at the table can play it, also someone who wasn't there.
        - About real people, use only what the host wrote. Never make up facts about them. Putting them somewhere impossible
          is fine, and funny: "Grandma racing a camel".
        - Tease kindly. Never make fun of anybody's body, health, money, love life, religion or politics, even if the host
          does, and write nothing that would hurt to see on a big screen with the family watching.
        - No brands, no characters from films, books or games, no famous people, and no lines from other games' cards.
        - In the language the host wrote in.
        {(rating == ContentRating.Family
            ? "- Children are playing: silly and warm. No violence, weapons, romance, swearing or alcohol."
            : "- Grown-ups who know each other well are playing: cheeky is welcome (bad dates, office gossip, one drink too many). Nothing sexually explicit, no slurs, and nothing about hurting people.")}
        """;

    private static string Instructions(ParlorDeckRequest r) => $$$"""
        TASK: {{{WriteTask}}}
        What the evening is about, in the host's words: "{{{r.About.Trim()}}}"

        Write {{{string.Join(", ", Shares.Select(s => $"{s.Ask} {s.What}"))}}}.
        Reply with a single JSON object in exactly this format, and nothing else:
        {
          "title": "a short name for the deck, at most 40 characters",
          "doodleRelay": ["a phrase to draw, at most {{{PromptDeck.MaxLength}}} characters"],
          "flockTogether": ["a question, at most {{{PromptDeck.MaxLength}}} characters"],
          "blendIn": [{"topic": "at most {{{TopicDeck.MaxLength}}} characters", "words": ["exactly {{{TopicDeck.WordsPerTopic}}} words, at most {{{TopicDeck.MaxLength}}} characters each"]}],
          "slipUp": ["a phrase to describe, at most {{{SlipDeck.MaxPhrase}}} characters"],
          "mindTheButler": ["a word for a door, at most {{{WordDeck.MaxLength}}} characters"],
          "ringForService": [{"question": "at most {{{TriviaCard.MaxQuestion}}} characters", "answer": "at most {{{TriviaCard.MaxAnswer}}} characters", "wrong": ["exactly {{{TriviaCard.WrongAnswers}}}, at most {{{TriviaCard.MaxAnswer}}} characters each"], "note": "one more true thing about it, at most {{{TriviaCard.MaxNote}}} characters"}],
          "bestServedWitty": ["a prompt for a funny answer, at most {{{WitDeck.MaxLength}}} characters"],
          "nobodyLeaves": ["something that goes missing, at most {{{HouseDeck.MaxLoot}}} characters"],
          "pinchOfTruth": [the same fields as ringForService],
          "somewhereBetween": ["one end / the other end, with a space on both sides of the slash, at most {{{Scale.MaxEnd}}} characters each"]
        }

        - doodleRelay: people draw these badly, and others guess. Something you can see, and two things that don't belong
          together: "A cow on a trampoline" works, "Regret" doesn't.
        - flockTogether: everyone tries to give the same answer as the others. Three to eight likely answers, each a word or
          two, and never a fact somebody has to know: "Name something we always forget to pack".
        - blendIn: one word on each board is the secret, and people give one-word clues about it. Words that share clues, so
          a clue fits several of them, and words everybody knows. All {{{TopicDeck.WordsPerTopic}}} different, one or two words each.
        - slipUp: people describe these out loud without saying them. Things that take a sentence or two: "Trampoline" works,
          "Blue" is over at once.
        - mindTheButler: people give one-word clues that fit several of these at once. Things and places, one word each if you
          can, and the more a word can mean the better: "Wave", "Key", "Port". All different things: "Beach" or "Seaside", not both.
        - ringForService: trivia with one right answer, which the host checks before playing. Ask only what you're sure of, and
          what doesn't change from year to year: how things work, where they come from, what words mean. About the places, food,
          animals and hobbies of the evening, or about what the host wrote, and never a guess about the people. The wrong
          answers are the kind somebody would believe, and clearly wrong. Nobody has to be an expert: half the room should know it.
        - bestServedWitty: two people each write a short answer, and the others vote for the funnier one. The prompt sets up
          the joke and leaves the punch line to them, so it must have a hundred answers and never be funny all by itself:
          "The worst thing to hear from your tour guide". Never ask for a joke about one of the people.
        - nobodyLeaves: a whodunit in a locked house, where something goes missing every night. Things a thief could really
          carry off and somebody would really miss, the sillier the better, as they'd be in a list: "the last clean towel",
          "Dad's car keys". Never money, medicine or anything that would worry somebody.
        - pinchOfTruth: a question whose true answer nobody would believe. Everyone makes up another, and then looks for the true
          one. Only two kinds: odd facts that are well known to be true, about the places, food, animals or hobbies of the
          evening, and things the host wrote down about the people, in the host's own words. Never make up anything about them:
          with nothing to go on, write only the first kind, and fewer if you aren't sure. The answer is a word or a few, and
          the question doesn't give it away. The wrong answers are as odd as the true one, and not true.
        - somewhereBetween: two opposites, and people name something that belongs at a point between them. Matters of opinion,
          where a hundred things fit anywhere on the line: "Useless on a beach / Vital on a beach", "Dad would hate it / Dad
          would love it". Never a yes or no, and never a judgment about how somebody looks or is.
        """;
}
