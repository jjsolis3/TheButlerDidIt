# Parlor games: decks, and adding a game

Parlor games are quick games for the whole room (#156). Everyone joins once, and the host starts rounds from the TV. How they work inside is in [the architecture notes](architecture.md), section 14.

## The decks

Blackjack and Poker (#165), Crazy Eights and Cheat (#181) play with ordinary cards, so they have no deck to write. Each of the others has one file in `content/parlor/`, named after the game's id:

```jsonc
// content/parlor/doodle-relay.json
{ "family": ["A penguin directing traffic", "…"],
  "mature": ["Replying all by accident", "…"] }

// content/parlor/flock-together.json
{ "family": ["Name a pizza topping", "…"],
  "mature": ["Name a reason to leave a party early", "…"] }

// content/parlor/blend-in.json: a topic and the 16 words on its board
{ "family": [{ "topic": "On the farm", "words": ["Tractor", "Cow", "…"] }],
  "mature": [{ "topic": "At a wedding", "words": ["Bouquet", "Prenup", "…"] }] }

// content/parlor/slip-up.json: phrases to describe, and the rules to do it by (one list for everybody)
{ "family": ["Roller coaster", "…"],
  "mature": ["Passive-aggressive note", "…"],
  "rules": ["Never say “it”", "…"] }

// content/parlor/mind-the-butler.json: one word for each door. An Adults party is dealt both lists
{ "family": ["Bridge", "Honey", "…"],
  "mature": ["Alibi", "Karaoke", "…"] }

// content/parlor/ring-for-service.json: a question, its answer, three wrong ones, and if you like, one more true thing
{ "family": [{ "question": "What is a prune before it's dried?", "answer": "A plum",
               "wrong": ["A grape", "A fig", "A date"], "note": "And a raisin used to be a grape." }],
  "mature": [{ "…": "…" }] }

// content/parlor/best-served-witty.json
{ "family": ["A terrible name for a hamster", "…"],
  "mature": ["The worst thing to say at the start of a wedding speech", "…"] }

// content/parlor/nobody-leaves-this-house.json: the houses and the morning's news (for everybody), and what goes missing
{ "houses": [{ "name": "Snowdrop Lodge", "why": "It has snowed up to the second floor, and the shovel is outside." }],
  "found": ["{name}'s bed hasn't been slept in. The cellar has.", "…"],
  "quiet": ["All the chairs are taken at breakfast. One of you is counting them again.", "…"],
  "family": ["the silver teapot", "…"],
  "mature": ["the corkscrew", "…"] }

// content/parlor/a-pinch-of-truth.json: questions with a true answer that's hard to believe
{ "family": [{ "question": "What does the Eiffel Tower do every summer?", "answer": "It gets taller", "also": ["It grows", "Gets taller"],
    "wrong": ["It changes color", "It hums in the wind", "It closes for a nap at noon"], "note": "The iron gets longer in the heat, by up to six inches.",
    "source": "The Eiffel Tower's own website" }],
  "mature": [ … ] }

// content/parlor/somewhere-between.json: lines between two opposites, with a space on both sides of the slash
{ "family": ["Cold / Hot", "A bad gift / A great gift", "…"],
  "mature": [ … ] }
```

The app checks every deck when it starts, and won't start with a broken one:
- enough in each:
  - Doodle Relay and Flock Together: 60 prompts of up to 60 characters (five rounds of Doodle Relay with a full table, or ten of Flock Together);
  - Blend In: 20 topics, each with exactly 16 different words of up to 20 characters;
  - Slip-Up: 100 phrases of up to 30 characters, and 20 rules of up to 50;
  - Mind the Butler: 300 words of up to 16 characters for everyone, which is fifteen boards, and no two the same ("Star" and "Stars" are). Adults get extra words on top;
  - Ring for Service: 80 questions of up to 120 characters in each deck, which is eight rounds. The answers can be 40 characters, and the note 140;
  - Best Served Witty: 60 prompts of up to 100 characters;
  - Nobody Leaves This House: 20 houses, 12 lines for a morning when somebody was locked up (each with `{name}` in it) and 12 for when nobody was, all up to 140 characters, and 60 things to go missing of up to 40;
  - A Pinch of Truth: 60 family questions, which is a dozen rounds, as long as the ones for Ring for Service. Each has a `source`, and none of its false answers is also true;
  - Somewhere Between: 90 family lines. Each has two different ends of up to 24 characters;
- nothing empty, no spaces around anything, and none twice;
- nothing gruesome, rude or boozy in the Family deck (a short word list: still read them through yourself).

**Writing good phrases for Doodle Relay:**
- **Something you can draw badly and still recognize.** "A cow on a trampoline" works; "Regret" doesn't.
- **Two things that don't belong together** go wrong in the funniest ways.
- **Short.** It's read on a phone, against the clock.

**Writing good questions for Flock Together:**
- **Three to eight likely answers.** With one ("Name the color of grass") everybody flocks every time; with a hundred ("Name a number") nobody does.
- **Answered in a word or two,** so that the same idea is usually the same word.
- **No right answer.** It's about what everyone else will say, never about knowing something.

**Writing good boards for Blend In:**
- **Words that share clues.** "Hot" fits half the kitchen, so it doesn't give the word away, and the impostor can hide behind it. A board of things with nothing in common is over after one clue.
- **Known to everyone at the table.** Someone who has never heard of the secret word looks just like the impostor.
- **One or two words each.** They're read from the sofa.

**Writing good phrases and rules for Slip-Up:**
- **Phrases people say out loud,** that take a sentence or two to get to. "Trampoline" works; "Blue" is over at once, and "Photosynthesis" is a test.
- **Rules you can hear or see being broken.** "Never say “it”" works; "Be interesting" starts an argument.
- **Rules anyone can follow.** Nobody should have to stand, hop or see well to play.

**Writing good words for Mind the Butler:**
- **The more a word can mean, the better.** "Wave" goes with the sea, with hair and with saying goodbye, so a clue can join it to something unlikely.
- **Things and places,** in one word if you can. They're on a door, read from the sofa.
- **All sorts.** A board mixes twenty of them, and the fun is in joining two that have nothing to do with each other.

**Writing good questions for Ring for Service:**
- **Check every fact,** the note's too. One wrong answer on the TV and nobody trusts the rest.
- **Nothing that changes.** "The tallest building" is wrong in two years; "what makes popcorn pop" never is.
- **Short.** When everybody answers, the answers open after there's been time to read it, and a long one is a long wait.
- **The point comes late.** With first to ring, "Which bird's eye is bigger than its brain?" makes people ring at "bird" and be sorry.
- **Wrong answers somebody would believe,** and that are clearly wrong. If an expert could argue for one, pick another.
- **About half the room knows it.** When nobody does, it's a lecture.
- **More is better.** A question can only be asked once, because the second time everybody knows it. Ours are enough for 23 Family rounds and 18 for Adults.

**Writing good prompts for Best Served Witty:**
- **Leave the punch line to them.** "A terrible name for a hamster" makes people funny. A prompt that's a joke already has nothing left to add.
- **A hundred possible answers,** and no fact to know.
- **Never about somebody in the room.** People go for the easy joke, and it's read out loud.

**Writing for Nobody Leaves This House:**
- **Nobody is ever hurt.** People are locked in a cellar with the jam, and complain about it.
- **Silly, and a little bit spooky.** It's read out loud, so read it out loud yourself first.
- **Nobody is he or she.** `{name}` can be anyone: write "they".
- **What goes missing is written as in a list:** "the silver teapot", with "the", and no capital.

**Writing questions for A Pinch of Truth:**
- **It has to be true.** Somebody will look it up before the party is over. Say where you found it in `source`, and if it's only a story, say so in the question ("there's an oak that's said to…").
- **A false answer isn't a joke about the true one.** It's just as odd, just as short, and somebody might believe it.
- **Put every other way to say the answer in `also`.** Somebody who writes "bunnies" when it's rabbits would otherwise have the truth up there twice.
- **The question doesn't give it away.** If half the room knows it, it belongs in Ring for Service.
- **No names of people.** "One French king" is enough, and nobody has to know which.
- **Write numbers out,** and no quotes or full stop. Otherwise the true answer is the one that looks different.

**Writing lines for Somewhere Between:**
- **A matter of opinion.** "Useless / Useful" starts an argument. "Short / Long" needs a ruler.
- **Anything fits somewhere.** If only ten things belong on the line, people run out of clues.
- **The middle means something.** "On land / Under water" has no middle, and "A snack / A feast" has lots of it.

**For all of them:**
- **Our own, always.** No lines from other games' cards, and no brands, famous characters or real people.
- **Adults means cheeky, not crude.** Nothing about hurting people, and nothing you'd be sorry to see on a TV in front of the in-laws.

An evening never deals the same prompt, board or phrase twice until the deck runs out, and each new evening of a host starts with the ones their parties haven't had.

## A host's own decks

A host can write a deck of their own, or have the AI write one about their evening (**My decks** in the account menu, or *Which cards?* on the new party page, #164). One deck serves every game, and it can leave any of them out. It's kept in the database, not in `content/`, and only its owner sees it.

| | Written by the AI | By hand |
|---|---|---|
| Doodle Relay, phrases to draw | asks for 40, happy with 24 | up to 200 |
| Flock Together, questions | asks for 24, happy with 12 | up to 200 |
| Blend In, boards of 16 words | asks for 8, happy with 4 | up to 30 |
| Slip-Up, phrases to describe | asks for 50, happy with 30 | up to 200 |
| Mind the Butler, words for doors | asks for 40, happy with 20 | up to 200 |
| Ring for Service, questions | asks for 20, happy with 10 | up to 100 |
| Best Served Witty, prompts | asks for 18, happy with 8 | up to 200 |
| Nobody Leaves This House, things that go missing | asks for 15, happy with 6 | up to 200 |
| A Pinch of Truth, questions | asks for 10, happy with 5 | up to 100 |
| Somewhere Between, pairs of opposites | asks for 20, happy with 10 | up to 200 |

The lengths are the same as above. Slip-Up's rules are always ours: they're about how people talk, not what about. In Mind the Butler at most ten of a board's twenty words are the host's, and the rest are ours. Trivia an AI wrote can be wrong, so the editor asks hosts to read it through first. To try the AI's side without a real one, the Fake provider always writes *The Fake Vacation* (`FakeParlorDeck.json`).

## Names

A game's name, icon and summary are in one place, `src/ButlerDidIt.Parlor/ParlorGames.cs`, and every screen takes them from there. Renaming a game is a change to that file. Its **id** is saved in parties and names its deck, so it never changes.

The mechanics of a game can be reused, but names, card text and artwork belong to their makers. So every game gets a name of its own, and it's worth a trademark search before launch (#149).

## Adding a game

1. **The name:** add it to `ParlorGames`, with how many can play, and `AdultsOnly` if it has no place at a Family party.
2. **The rules:** a round class that is an `IParlorRound`, a property for it on `ParlorState` (and in `Current`), the commands, and a static class with the rules, like `FlockTogether`. Add it to `ClearRound` too. Wire it into `ParlorEngine`: starting it, its commands, what happens when its time is up or someone leaves, and which late taps to ignore. Somebody leaves when the host goes on without a phone that's away, too: add the game to `SitOutTests`, which does that at every moment. The clock, calling time and the scores between rounds work from `IParlorRound`.
3. **The deck,** if it has one: a file in `content/parlor/` and a property on `ParlorDecks`, added to its `All` so it's checked at startup. Plain prompts can use `PromptDeck`; anything else gets a record of its own that is an `IParlorDeck`, like `TopicDeck`.
4. **Hosts' own decks:** a list for it on `PersonalDeck` (and in its `Problems`, `Tidied` and `Trimmed`), a target in `ParlorDeckWriter`, its count in `ParlorDeckShelf`, and a field in `DeckEditor.tsx`. Pass it to `Prompts` before ours.
5. **The views:** records in `ParlorViews.cs`, copied field by field in `ParlorProjector`, and mirrored in `src/web/src/lib/types.ts`. Anything secret needs a test that looks for it on every screen. If the secret is on show anyway (a word on a board), compare the screens with what they'd be had the secret been another, as `BlendInTests` does.
6. **The live actions** in `PartyHub.Parlor.cs`: a player's take no party code (the seat token says who), and the host's take it first, so the isolation tests find them.
7. **The recap:** what's worth telling afterwards, in `Diary.Write`. Moments are for names, scores and our own cards, and they're also what the AI host is told about the round (#168). Anything a guest wrote or drew is a `Keepsake`, and never one the host has hidden.
8. **What's worth a title:** something people do in it that can be counted, in `Feats.cs`, with a title for whoever does it most and what the record is called. Read it from the finished round in `Feats.Read`, or, if the round won't remember by then, count it on the way in `ParlorState.Tally`. Its id is saved with a group's evenings, so it never changes.
9. **In a programme:** its `Mood` in `ParlorGames`, `BreaksTheIce` if anybody can play it at once without being put on the spot, and about how many minutes a round takes in `WhatsNext.MinutesFor`. Votes come by themselves.
10. **The screens:** a part for the TV (like `FlockTv`, shown by `ParlorStage`) and one for the phones (`FlockPhone`, shown by `ParlorPhone`) in `src/web/src/parlor/`, and its times in `PACES`. Say what to do now, on the TV and on the phones, at every moment: people play these without having read the rules.
11. **How it goes:** what to aim for in one sentence, and at most four steps, in `HowItGoes.cs`. It's shown before the game's first round of the evening, and no clock runs yet. Write what each person *does* ("Answer it secretly on your phone"), not how the game is built. It has to fit a small TV: `how-it-goes.spec.ts` checks that.

Joining, coming back on another phone, latecomers, the picker, votes, rounds, scores, seasons and their records, watching and cheers come with the evening. So do its card on the `/parlor` page, its row in **Admin hub → Games** with plays and stars, and the stars on everyone's phone when the evening is over.

**A card game** has no deck, so steps 3 and 4 fall away, and a few things come with it instead. Its round is an `ICardGame`, which gives it a number of hands, "last hand", a break and the host's choice of table. `CardPlaces.Award` turns how it ended into points. For hints and bots, write a class that says what's sensible from what one player sees (like `EightsSeen`, never the round itself), call it from `CardHints`, and set `HasBots`. The seats come from `Bots.Table`. `BotTests` and the privacy tests then need a case for it: swap the cards a bot can't see, and it has to do the same.
