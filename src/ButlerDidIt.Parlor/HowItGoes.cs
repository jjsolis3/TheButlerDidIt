using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor;

/// <summary>
/// What everybody reads before a game they haven't played tonight (#191): what they're after, and what to do, in about
/// three steps. Nobody should have to guess what a game wants from them while its clock is running.
///
/// Write it for somebody who has never heard of the game: what they'll see, and what they do with it. Scoring only as far
/// as it changes what you'd do.
/// </summary>
/// <param name="Key">Which explanation it is. A game that's played in two ways has two, and they're read once each.</param>
/// <param name="Aim">One sentence: what winning looks like.</param>
public sealed record HowItGoes(string Key, string Aim, IReadOnlyList<string> Steps)
{
    /// <summary>The most steps that fit the TV, and that anybody will read.</summary>
    public const int MaxSteps = 4;

    /// <summary>
    /// For reading at leisure, before there's a party (#194): every game the usual way, with a good few people. The one that
    /// explains itself at the table is explained here too.
    /// </summary>
    public static HowItGoes ForThePage(ParlorGame game) => For(game, people: 6) ?? new(game.Id, "Find out who did it before the storm is over. If it was you, don't get caught.",
    [
        "Your phone gives you a secret card: guest, culprit, inspector or housekeeper. It says what you can do and how you win.",
        "At night everybody taps a name, whoever they are. In the morning the TV says what has been stolen, and who was locked in the cellar.",
        "By day you talk it over, out loud, and vote. Most votes goes to the cellar too, and the TV says who they were.",
    ]);

    /// <summary>
    /// The explanation for a game with this many people, or null for one that explains itself. Nobody Leaves This House
    /// does: everybody has to read the card on their phone anyway, and only then does the first night begin.
    /// </summary>
    /// <param name="night">Blackjack or Poker, for a whole night of it (#196).</param>
    public static HowItGoes? For(ParlorGame game, int people, RingStyle bells = RingStyle.Everyone, bool night = false) => game.Id switch
    {
        "doodle-relay" => new(game.Id, "Make every drawing easy to guess, and guess what you're shown.",
        [
            "Draw the secret phrase on your phone. No letters or numbers!",
            "The pads are passed on. Write what you think the drawing is, and the next player draws your guess.",
            "Then every pad is opened on the TV. Each right guess is a star for whoever guessed it and for whoever drew it, and you give one more to the page you like best in your own pad.",
        ]),
        "flock-together" => new(game.Id, "Give the answer you think most of the others will give.",
        [
            "A question goes up, like “Name a pizza topping”. Answer it secretly on your phone.",
            "The TV puts the same answers together. Everybody in the biggest flock gets a feather.",
            "If you're the only one alone with your answer, you get the Odd Duck. You can't win while you have it, so get rid of it!",
        ]),
        "blend-in" => new(game.Id, "Find the impostor. If that's you, don't get found.",
        [
            "Sixteen words go up on the TV, and one of them is the secret one. Your phone tells you which, so keep it to yourself. One of you isn't told: that's the impostor.",
            "In turn, give one word that goes with it. Too clear, and you hand the impostor the word. Too vague, and they'll think it's you.",
            "Then talk it over, and vote for who's bluffing. An impostor who's caught can still save a little by guessing the word.",
        ]),
        "slip-up" => new(game.Id, people <= 3 ? "Get your phrases guessed without slipping, and catch the others when they do." : "Get your team to guess as many phrases as you can, without slipping.",
        [
            people <= 3
                ? "One of you describes the phrase on their phone, one guesses out loud, and one has the buzzer. Then you change places."
                : "One of you describes the phrase on their phone, and your team guesses out loud. Then it's the other team's turn.",
            "No “um”, no long pauses, none of the words in the phrase, and never break the rule on the TV.",
            people <= 3
                ? "On the buzzer? Press it when you catch a slip. It's a point for you, but a false alarm gives them more time."
                : "The other team has the buzzer, and presses it when they catch a slip. It's their point then, but a false alarm gives you more time.",
        ]),
        "mind-the-butler" when people <= MindTheButler.LargestTogether => new($"{game.Id}/together", "Find all of each other's doors together, before you run out of clues or meet the butler.",
        [
            "Everyone has a few doors of their own on their phone, and knows one with the butler behind it.",
            "In turn, give a clue for yours: one word, and how many doors it's about. “Sea, for 2” could be Wave and Fish.",
            "The others point at a door on their phones, and it opens when they agree. An empty one ends the turn. The butler ends the game!",
        ]),
        "mind-the-butler" => new(game.Id, "Find all of your team's doors before the other team finds theirs.",
        [
            "One of each team sees the floor plan on their phone, and gives a clue: one word, and how many doors it's about. “Sea, for 2” could be Wave and Fish.",
            "The rest of the team points at a door on their phones, and it opens when they agree. Keep going for as long as you find your own.",
            "An empty door ends your turn, and so does one of theirs. Behind one door is the butler: open it, and you've lost on the spot.",
        ]),
        "ring-for-service" when bells == RingStyle.FirstToRing => new($"{game.Id}/first", "Be the first to ring, and be right.",
        [
            "The question goes up on the TV word by word. Press the bell on your phone as soon as you know it, even halfway.",
            "Whoever rings first picks one of four answers. Right is two tips. Wrong costs one, and the others can ring.",
            "Early is brave: you're guessing what it was going to ask.",
        ]),
        "ring-for-service" => new(game.Id, "Pick the right answer, faster than the others.",
        [
            "Read the question on the TV. Your phone waits until everybody has had time to.",
            "The bell rings, and four answers appear on your phone. Tap one. You have one try.",
            "The fastest right answer gets three tips, the next one two, and every other right one gets one. A wrong one costs nothing, so always have a go.",
        ]),
        "best-served-witty" => new(game.Id, "Write the answer that makes the room laugh.",
        [
            people == 3 ? "You all get the same silly prompts on your phone. Write something funny for each." : "You get two silly prompts on your phone. Somebody else has the same ones. Write something funny for each.",
            "The answers meet on the TV, without names.",
            "Vote for the one that made you laugh. Every vote is a laugh for whoever wrote it, and nothing to say gives your laughs away.",
        ]),
        "a-pinch-of-truth" => new(game.Id, "Spot the true answer, and make the others fall for yours.",
        [
            "A question goes up with a true answer that nobody would believe. Make up another one on your phone: it should sound just as true.",
            "All the answers go up on the TV, with the true one among them. Tap the one you believe.",
            "Two points for finding the truth, and one for everybody who falls for yours.",
        ]),
        "somewhere-between" => new(game.Id, "Give a clue that puts the others right on your hidden point.",
        [
            "Your phone shows a line between two opposites, like Cold and Hot, with a hidden point on it. Write something that belongs just there. “A cup of tea you forgot about” is a little past the middle.",
            "Then everyone's clues come to the TV, one by one. Put your marker where you think the point is.",
            "The closer, the more marks. Whoever gave the clue gets what the others got on average, so it pays to be understood.",
        ]),
        "crazy-eights" => new(game.Id, "Be the first to get rid of your cards.",
        [
            "When it's your turn, lay a card of the same suit or the same number as the one on the TV.",
            "An eight goes on anything, and you say which suit is next.",
            "Nothing that fits? Draw one. What you have left when somebody goes out counts against you, and eights are the worst: 50 each.",
        ]),
        "cheat" => new(game.Id, "Be the first to get rid of your cards, and don't get caught lying.",
        [
            "Aces, then twos, then threes: every turn has its number. Put one or more cards face down, and the TV says that's what they are. If you have none, lie.",
            "When somebody else puts cards down, say “Cheat!” on your phone if you don't believe it, or let it go.",
            "The cards are turned over. If it was a lie, they take the whole pile. If it was true, you do.",
        ]),
        "blackjack" when night => new($"{game.Id}/night", "Win more from the house than the others do, ten hands at a time.",
        [
            "Put down your bet, and everyone gets two cards. Hit for another, or stand. Closer to 21 than the house wins, and over 21 loses.",
            "Every ten hands, the three who won the most get points for the evening. Then it starts again from nothing, so it's never too late to join.",
            "It goes on until the host says so. Step away whenever you like: your chair and your chips will be there when you're back.",
        ]),
        "poker" when night => new($"{game.Id}/night", "Be the last one with chips.",
        [
            "Two cards are on your phone, five more come to the TV, and in between you bet: stay in, raise, or fold. The best five cards take the pot.",
            "Every few minutes the blinds go up, and that's what everybody has to put in. Waiting for the perfect hand gets expensive.",
            "No chips left? Then you're out. The last three get the most points, and there's one for everybody you knock out. Your phone says whether you can still come back.",
        ]),
        "blackjack" => new(game.Id, "Get closer to 21 than the house, without going over.",
        [
            "Put down your bet, and everyone gets two cards. Pictures are 10, and an ace is 11, or 1 when that's too much.",
            "Hit for another card, or stand when it's good enough. Over 21 and the bet is gone.",
            "Then the house draws up to 17. If you're closer, you win what you bet. The chips are only a score.",
        ]),
        "poker" => new(game.Id, "Win the others' chips, with the best hand or by making them believe you have it.",
        [
            "Two cards are on your phone, for your eyes only. Five more come to the TV: three, then one, then one.",
            "Before each of those, and at the end, there's a round of betting: stay in with what's asked, raise it, or fold.",
            "The best five of the seven cards win the pot, or the last one who hasn't folded. Your phone says what you have.",
        ]),
        _ => null,
    };
}
