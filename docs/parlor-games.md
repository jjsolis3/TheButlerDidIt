# Parlor games: decks, and adding a game

Parlor games are quick games for the whole room (#156). Everyone joins once, and the host starts rounds from the TV. How they work inside is in [the architecture notes](architecture.md), section 14.

## The decks

Each game has one file in `content/parlor/`, named after the game's id:

```jsonc
// content/parlor/doodle-relay.json
{ "family": ["A penguin directing traffic", "…"],
  "mature": ["Replying all by accident", "…"] }
```

The app checks every deck when it starts, and won't start with a broken one:
- at least 60 phrases in each (five rounds with a full table);
- each 1 to 60 characters, with no spaces around it, and none twice;
- nothing gruesome, rude or boozy in the Family deck (a short word list: still read them through yourself).

**Writing good phrases for Doodle Relay:**
- **Something you can draw badly and still recognize.** "A cow on a trampoline" works; "Regret" doesn't.
- **Two things that don't belong together** go wrong in the funniest ways.
- **Short.** It's read on a phone, against the clock.
- **Our own, always.** No lines from other games' cards, and no brands, famous characters or real people.
- **Adults means cheeky, not crude.** Nothing about hurting people, and nothing you'd be sorry to see on a TV in front of the in-laws.

An evening never deals the same phrase twice until the deck runs out.

## Names

A game's name, icon and summary are in one place, `src/ButlerDidIt.Parlor/ParlorGames.cs`, and every screen takes them from there. Renaming a game is a change to that file. Its **id** is saved in parties and names its deck, so it never changes.

The mechanics of a game can be reused, but names, card text and artwork belong to their makers. So every game gets a name of its own, and it's worth a trademark search before launch (#149).

## Adding a game

1. **The name:** add it to `ParlorGames`, with how many can play.
2. **The rules:** a round class and a property for it on `ParlorState`, the commands, and a static class with the rules, like `DoodleRelay`. Wire it into `ParlorEngine`: starting it, its commands, when its clock runs out (`NextDueAt`), when a round of it is over (`BetweenRounds`), what happens when someone leaves, and which late taps to ignore.
3. **The deck:** a file in `content/parlor/`, a property on `ParlorDecks`, and its checks in `Problems()`.
4. **The views:** records in `ParlorViews.cs`, copied field by field in `ParlorProjector`, and mirrored in `src/web/src/lib/types.ts`. Anything secret needs a test that searches every screen for it.
5. **The live actions** in `PartyHub.Parlor.cs`: a player's take no party code (the seat token says who), and the host's take it first, so the isolation tests find them.
6. **The screens:** a part for the TV (`ParlorStage`) and one for the phones (`ParlorPhone`) in `src/web/src/parlor/`.

Joining, latecomers, the picker, rounds, scores, watching and cheers come with the evening.
