# Writing an escape room

An escape room is one JSON file in `content/escape/`. The app checks every room when it starts, and in the tests: a broken room, or one that can't be escaped, stops the app with a list of what's wrong. See `the-workshop.json` for a complete example (walked through below, in *Worked example*).

## The shape

```jsonc
{
  "id": "the-workshop",              // also the file name
  "title": "The Workshop",
  "synopsis": "Shown on the shelf and in the lobby.",
  "contentRating": "mature",         // "mature" (Adults) or "family"
  "timeLimitMinutes": 45,
  "hintPenaltySeconds": 120,         // each hint takes this off the clock
  "minPlayers": 2, "maxPlayers": 6,
  "intro": "The villain's welcome, shown on the TV as the clock starts.",
  "escapedText": "Shown when the group gets out.",
  "failedText": "Shown when time runs out.",
  "gameMaster": {                    // optional: who the AI plays (default "The Game Master")
    "name": "The Tinkerer",
    "persona": "How it talks, in a sentence or two (under 400 characters).",
    "voice": { "accent": "en-US", "pitch": 0.7, "rate": 0.85, "style": "low, slow, measured" }
  },
  "stages":  [ { "id": "chains", "title": "The Chains", "description": "…", "puzzles": ["tape", "shackles"] } ],
  "puzzles": [ … ],
  "items":   [ { "id": "rusty-key", "name": "Rusty key", "description": "…" } ]
}
```

A stage opens when every puzzle in the stage before it is solved, including the ones the group had to find (see *Locks to find, and a final lock*). Solving the last stage is the escape.

## Puzzles

| Field | Meaning |
|---|---|
| `kind` | `code` (digits only), `text` (a word or phrase), `use` (no answer: use the items it needs), `search` (no answer: solved by itself once every spot in `finds` has been searched) or `switches` (a light panel, set by a `switches` generator). |
| `prompt` | What everyone sees on the TV and the phones. |
| `answers` | Accepted answers, for `code` and `text`. Matching ignores case, spaces, punctuation and a leading "a", "an" or "the", so list real alternatives ("footsteps", "footprints"), not spellings. |
| `requires` | Items the group must hold first. They're used up when the puzzle is solved. |
| `rewards` | Items the group gets when it's solved. Each item comes from exactly one puzzle. |
| `pieces` | Clue pieces dealt round the table when the clock starts. Each phone sees only its own, so the group has to talk. |
| `hints` | Revealed one at a time, each costing time. Every puzzle needs at least one. |
| `solvedText` | Shown when it's solved. Good for pointing at what just appeared. |
| `finds` | For `search` puzzles: the ids of the scene spots, in the same stage, that must all be searched. |
| `revealedBy` | What brings it into sight: `"spot:<id>"`, `"puzzle:<id>"` or `"item:<id>"`. Left out, it's there when the stage opens (see *Locks to find* below). |
| `minMinutes`, `minDifficulty` | Only played in games at least this long, or at least this hard (see below). |

## Scenes: spots to search, items to look at, things to put together

A real escape room is searched, not just solved. A stage can have a **scene**: a picture on a 1000 × 600 canvas with spots on it that players tap to search. What a spot holds stays on the server until someone searches it.

```jsonc
"scene": {
  "backdrop": "workshop",
  "objects": [
    { "id": "crate", "prop": "crate", "x": 40, "y": 380, "w": 160, "h": 160, "label": "crate",
      "look": "Straw, and a glass bulb.", "gives": "bulb" },
    { "id": "poster", "prop": "poster", "x": 440, "y": 60, "w": 160, "h": 220, "label": "poster",
      "look": "Glowing letters appear!", "clue": "On the poster, in UV ink: LOOK TWICE.",
      "requires": "uv-lamp", "lockedText": "Just a faded poster. Maybe in a different light?" },
    { "id": "plant", "prop": "plant", "x": 880, "y": 380, "w": 100, "h": 180, "label": "plant", "look": "A thirsty plant." },
    { "id": "rug", "prop": "rug", "x": 420, "y": 500, "w": 260, "h": 90, "label": "rug", "look": "Dust.", "hidesPieces": true }
  ]
}
```

| Spot field | Meaning |
|---|---|
| `id` | Unique in the whole room. |
| `prop` | What the screens draw: rug, painting, crate, pipe, bookshelf, clock, chest, barrel, lamp, window, desk, vent, poster, door, safe, plant, mirror, shelf, box, table, cabinet, statue, drawer, bed, sign or machine; and for themed rooms, tree, rock, screen, arcade, robot, speaker, microphone, trophy, portal, water, lava, animal, clothes, food, vehicle or lever. A new prop needs a drawing in `src/web/src/escape/props.tsx` too (a test checks the two lists match). |
| `x`, `y`, `w`, `h` | Where it is on the canvas. It must fit inside. |
| `label` | What everyone sees ("the rug"). |
| `look` | What the searcher finds. Only shown once searched. |
| `gives` | An item found there. |
| `clue` | A line written into the group's shared **notebook**. |
| `requires` | A tool needed to find anything (the UV lamp). Without it, the player sees `lockedText` and can come back later. Tools are never used up. |
| `hidesPieces` | A hiding place for clue pieces (see *Playing solo* below). |
| `minDifficulty` | Only in the scene at this difficulty or harder: `"hard"` adds decoys and red herrings for experts. |

A spot with only a `look` is a **decoy**: searching it turns up nothing, which costs 10 seconds on Normal and 20 on Hard (Easy is free). So put anything useful in `gives` or `clue`, not only in the look.

**Who finds what (#132).** When the host has the group take puzzles (or deals them), a puzzle's own things turn up only for the player holding it: its hidden clue pieces, and the writing on any spot with `{key:<that puzzle>}` (real or decoy). Anyone else who searches such a spot finds nothing, and the spot stays unsearched for its holder. Items (`gives`) and plain clues are first come, first served. Keys written in an earlier stage, for a later puzzle, are never held back. So a key spot is best kept to that key: an item on it would wait for the cipher's holder too.

**Items** can hide more:
- `inspect` is what a closer look shows ("Numbers are scratched inside the lid"). It goes into the notebook.
- `inspectRequires` is a tool needed for the closer look (a magnifying glass).
- `inspectGives` is an item found that way (the photo inside the locket).

**Recipes** (on the room) put two items together, and both are used up:

```jsonc
"recipes": [ { "items": ["bulb", "lamp-body"], "makes": "uv-lamp", "text": "The bulb screws in and the lamp glows violet." } ]
```

Each item comes from exactly one place: a puzzle's rewards, a spot, a closer look or a recipe. An item is either **used up**, by one puzzle or one recipe, or it's a **tool**, needed to search a spot or look at an item. It can't be both. That way no order of play can leave the group stuck, and the validator's play-through is exact.

## Locks to find, and a final lock (#134)

A real room doesn't hand you a list of locks: you find them. A puzzle with **`revealedBy`** starts out of sight, and turns up when:
- **`"spot:<id>"`**: someone searches that spot in its stage. Searching the mast finds the flag locker. This works whoever searches it, and a search that finds a lock costs no time.
- **`"puzzle:<id>"`**: another puzzle in its stage is solved. The knot board opens and a bottle rolls out.
- **`"item:<id>"`**: the group holds that item, from wherever it came. An item already held when the stage opens means the lock is simply there.

Until then nothing on any screen mentions it: not its title, its prompt or its clue pieces, and its hidden pieces stay where they are even if someone searches their spot. It can't be answered, taken, hinted or dealt, and trying gives the same "That isn't in this part of the room" as a lock that doesn't exist. The TV and phones say how many locks the group has found ("🔓 4 locks found here"), never how many are left. When every lock found is open and the stage still hasn't, they tell the group to keep searching. The game master's prompts only ever count what's been found.

A spot or puzzle that a shorter or easier game leaves out can't hide anything, so its lock is in sight from the start in that game. Every stage has to start with at least one lock in sight, so the group knows where to begin.

**A final lock** is a `code` puzzle with a `final` generator. It appears once every other puzzle in its stage is solved, and each of those leaves a **mark** when it opens: an emoji and a digit ("⚓ 7"), shown as a badge on its card. The code is those digits in an order the room writes somewhere the group has to find, with **`{order:<final lock's id>}`** in a spot's look or clue, an item's description or closer look, or a puzzle's prompt. It reads as the marks in order: "🐚, then ⚓, then 🦜". The marks, digits and order are picked fresh for every puzzle set, so a replay has a new code (#133), and the lock is built from the puzzles this game actually plays, so a longer or harder game has a longer code. Its prompt and hints can use `{count}` (how many digits, as a word) and `{answer}`.

```jsonc
{ "id": "gangplank", "title": "The Gangplank", "kind": "code", "requires": ["gangplank-key"],
  "prompt": "The gangplank needs its key AND a {count}-digit code. 'Every lock on my deck left ye a mark…'",
  "hints": ["The order is painted somewhere on deck.", "Search the lifeboat.", "The code is {answer}."],
  "generator": { "type": "final", "marks": ["⚓", "🦜", "🐚", "⭐", "🦀", "🌊"] } }
// …and on the lifeboat: "look": "Painted on its side, in the captain's curly writing: {order:gangplank}."
```

The validator checks that:
- every `revealedBy` points into the lock's own stage (or at an item that exists), and the play-through finds each lock before anything needs it;
- a final lock has no `answers`, `pieces` or `revealedBy` of its own, there's at most one per stage, and it has a mark for every other puzzle in its stage (the default marks are ⭐ 🌙 ☀️ ❤️ 🍀 ⚡ 🔔 💎);
- every game of it builds from at least three other puzzles, so the code can't simply be guessed;
- its order is written somewhere every game can reach in time (a Hard-only spot isn't enough).

The **Pirate Ship** (edition 4) is the showcase. In the galley, the cook's pots turn up behind the stove and the spice chest behind the spice rack. In the cabin, the letter box is found on the letters wall, the lanterns' switches on the lanterns, and the desk drawer from a note in the letter box. On the deck, only the knot board is in sight: it opens to a bottle, the mast hides the flag locker, and on Hard, the crow's nest spots the lighthouse. Then the gangplank appears, built from all of them, with its order painted on the lifeboat.

**Every built-in room** works this way since edition 4 (#143). The old exits, which asked the group to count three things around the room, are now final locks. The content tests (`ContentBarTests`) hold every room to this, at every length and difficulty: at least two locks to find, and a final lock.

| Room | Locks to find (found by) | Final lock: order written on |
|---|---|---|
| The Pirate Ship | the cook's pots (stove), spice chest (spice rack), letter box (letters wall), lanterns, desk (the letters), flag locker (mast), bottle (the knot board), lighthouse on Hard (crow's nest) | the gangplank: the lifeboat |
| The Workshop | the oil drums, tall cabinet, fuse box, trapdoor (doormat) | the steel door: the monitor |
| The Asylum | the scratched wall (peeling paint), wheelchairs, light board (nurses' desk), staff locker, case file (the patient numbers) | the exit gate: the card index |
| The Bunker | the decontamination log (clipboard), ration crate, tin labels, footlocker, countdown (the standing orders), switchboard | the blast door: the map table |
| The Funhouse | the mirror line-up (wobbly mirror), balloon darts, fortune machine, carousel, ticket machine (holding the golden ticket) | the big gate: the costume trunk |
| The Toy Factory | the tin soldiers (conveyor belt), colour lights, coat rack, parrot crate, delivery note (mail sack) | the loading door: the stacked crates |
| The Wizard's Tower | the floating candles, Quill's code (spellbook stand), potion labels, rune stones, back-to-front stars (star chart) | the tower door: the star log |
| The Night Shift | the camera log (supply locker), breaker panel (door buttons), band line-up (show stage), parts cabinet (workbench) | the front doors: the paint cans |
| The Hologram Concert | the drum machine, light-up jacket (costume rack), glow sticks (crew locker), hit song (microphone stand) | curtain up: the floor marks |
| The Hero Exam | the hero motto (trophy cabinet), siren (fire station door), team scoreboard, DO NOT PULL lever | the roof hatch: the blueprints |
| The Last Round | the mystery box (item shop), generator 1's wires, generator 3's switch panel, the hunter's scribbles (old well), lost pet (notice board), gate lever, scribbled sign | the exit gate: the watchtower |
| The Blocklands | the trading chest (trader's stall), ore wall (miners' vault), storeroom door, glow lamps | the portal: the armour stand |
| The Black Notebook | the Scribe's diary (top drawer), lift footage, CCTV wall, victims' files, Sable's riddle (water tank), the railing, the true name (holding the notebook) | the stairwell door, in the incident room, so the true name stays the climax: the whiteboard |
| The Graveyard Shift | table six, the missing posters, parts log (parts cage), spare suit, supervisor's locker (staff lockers), Walt's last tape (tape deck), office window | the service exit: the calendar |
| The Last Login | the still avatars, leaderboard, generators one and two, ranger's logbook, README (admin console), error log | the exit gate: the wall of screens |

A lock in brackets is found by searching that spot unless it says otherwise; one with no brackets is found on the spot of the same name. Some only play in longer games: a 30-minute game has two to four of them (five on the Pirate Ship on Hard).

## Handouts and the escape kit (#153)

A puzzle can come with a **handout**: a letter, a map, a note or a carving to read. Players see it on the puzzle's card, on the TV and the phones. Or, when the host ticks **📩 Print the escape kit** on the create page, it's printed, sealed in a numbered envelope, and opened when the screens say so.

```jsonc
{ "id": "apple-barrel", "kind": "text",
  "prompt": "One barrel has a word lock, and the cook has carved a riddle into the lid. The lock wants the answer.",
  "handout": {
    "title": "The cook's riddle",                       // on the envelope: 1 to 60 characters
    "text": "Carved into the lid of the barrel:\n\n'…'",   // up to 2,000 characters; line breaks are kept
    "picture": "An apple barrel with a riddle carved into its lid" // optional
  },
  "variants": [ { "answers": ["comb"], "handoutText": "Carved into the lid of the barrel:\n\n'I'm full of teeth…'" } ] }
```

- **The text** can use the puzzle's placeholders, so it changes with every puzzle set: `{cipher}` (a coded message), `{key:<id>}` (a cipher's key), `{order:<final lock>}` (a final lock's order). It can never use `{answer}`. A variant's `handoutText` replaces the text for that variant, the way its `prompt` replaces the prompt; it needs a `handout` to replace.
- **A placeholder can live in the handout instead of the prompt.** A cipher needs `{cipher}` in its prompt *or* its handout. Moving it to the handout is what makes the printed version worth opening: the screens say "the message is in envelope 3", not the message.
- **The picture** is a description, not a file. The AI paints it (in a game with the AI on), and players who can't see it read the description instead. An admin or the room's owner can upload their own in **Pictures, video & sound**, where each handout picture has its own place in its stage. **Never put anything the puzzle needs only in the picture**: the validator can't look at pictures, so the text must carry it.
- **Privacy is the same as everything else in the room:** nothing about a handout reaches a screen until its puzzle is in sight (a lock still to be found keeps its handout hidden too). With the kit printed, the screens get only the title and the envelope number. The number of handouts isn't on the shelf, because it would tell players how many puzzles are still to find: the host's kit panel asks the server for it.

**How the printed kit plays:**
- **The host chooses it** on the create page. It's off by default, offered only for a room with handouts, and never for a video call (nobody shares the paper). In the TV's lobby the host can change their mind both ways, and download the PDF.
- **The kit** (`/api/parties/{code}/escape-kit.pdf`, host only) is made for that party's own puzzle set, length and difficulty: so a coded note on paper matches the code the game checks. Page 1 explains what to do and has a label to cut out for each envelope; then one page per handout, with its picture and text.
- **Envelopes are numbered in the order the game plays them**: stage by stage, each stage's puzzles in order, counting only the puzzles that game keeps. So a 30-minute game has no gaps where the 60-minute puzzles would be.
- **When a puzzle with a handout comes into sight** (its stage opens, or it's found), its card says "📩 Open envelope 2: The captain's newest letter", and so does the ticker.
- **An envelope gone missing?** While the clock runs, the host can press **📄 Handouts on the screens**, and every handout shows on its card from then on. It can't go back to paper: the group may have read them by then.

The validator checks every handout at every length, difficulty and puzzle set: a title of 1 to 60 characters, some text or a picture, text within 2,000 characters, a picture description within 400, and no `{answer}`.

The **Pirate Ship** has three: the cook's riddle in the galley, the captain's newest letter (a symbol cipher, signed by Captain Salty Sal) in the cabin, and the message in the bottle (back-to-front alphabet) on the deck.

## Replays: variants and generators

A room plays differently every time. When a party is created, the server picks a **puzzle set**, a number used as the seed. `RoomVariants.Build(room, seed)` then fixes every puzzle for that game:
- The same room and seed always build exactly the same puzzles.
- Every game ends by showing its puzzle-set number, so a group can replay it or challenge friends with it.
- "Today's challenge" gives every group the same set that day.

There are two ways to make a puzzle vary:

**Variants** are hand-written alternatives. One is picked per game, and fields a variant leaves out keep the puzzle's own values. `{}` means "the puzzle as written".

```jsonc
"variants": [
  {},
  { "prompt": "…'The more you take away from me, the bigger I get.'", "answers": ["hole"], "hints": ["Think about digging.", "You dig one in the ground."] }
]
```

**Generators** build the clue pieces and the answer from the seed. The prompt, the hints and the solved text can use `{order}`, `{facts}`, `{count}` and `{answer}`, and the newer generators add their own placeholders.

`{count}` is how many digits or words a `digitFacts`, `colorDigits` or `wordSequence` puzzle deals in this game, as a word. Easy deals one fewer and Hard one more, so never write the number yourself: "a {count}-digit lock" reads "a four-digit lock" on Hard (#139). A test checks no shipped room does.

| `type` | Kind | Makes | Needs |
|---|---|---|---|
| `digitFacts` | code | A code whose digits are everyday facts ("the number of days in a week"), one fact per phone. The facts come from `FactBank`. | A piece template with `{ordinal}` and `{fact}` |
| `colorDigits` | code | A code read from coloured objects in the order a sign gives (`{order}`). | A piece template with `{color}` and `{digit}`, and a `thing` ("gem" makes `{order}` read "Red gem, then Blue gem"; left out, just the colours) |
| `wordSequence` | text | A password of words in order, one word per phone. | `words`, and a piece template with `{ordinal}` and `{word}` |
| `cipher` | text | A word from `words` in code, shown with `{cipher}` in the prompt. `cipher` is `shift`, `symbols`, `morse`, `numbers` (A=1…Z=26) or `mirror` (A↔Z). | For `shift`, `symbols` and `morse`, write `{key:<puzzle id>}` somewhere the group has to find it: a spot's look or clue, an item's description or closer look, or another puzzle's prompt or piece. The validator checks it can be found in time. |
| `sequence` | code | A number pattern, shown with `{sequence}` ("3, 7, 11, 15, 19, ?"). The code is the next number. | Nothing else |
| `deduction` | code | A logic puzzle: the things in `words` stand in a row, and each clue piece says something about where they are ("The red jar is right next to the gold jar"). There's exactly one arrangement, and every clue is needed. The code is each thing's spot (1 = far left), in the order `{items}` lists them. | `{items}` in the prompt, at least 3 `words`, and a piece template with `{clue}` (optional) |
| `switches` | switches | A light panel: pressing a light flips it and its neighbours, and every light must be on. It's made by pressing lights from all-on, so it can always be solved. `{answer}` names the lights to press, for a last hint. | Nothing else |
| `final` | code | A stage's final lock: the digits the stage's other puzzles leave, in the order written with `{order:<puzzle id>}` (see *Locks to find, and a final lock*). | `{order:<puzzle id>}` somewhere the group can read it, and optionally `marks` |

```jsonc
"generator": { "type": "digitFacts", "count": 4, "pieceTemplate": "Written on your palm: the {ordinal} digit is {fact}." },
"hints": ["Every phone holds one digit. Read them out in order.", "In order: {facts}."]
```

The validator builds a templated room from 200 puzzle sets and checks each one, including that it can be escaped. The tests check 1,000 more, and prove every generator fair over 1,000 seeds: each cipher decodes with its key as written, each pattern follows its rule, each logic puzzle has exactly one answer, and each light panel can be solved.

## How it plays

What players see and tap for each of the newer pieces:
- **A scene** is the stage's picture on the TV and on every phone, with each spot drawn from its `prop` over the stage's painted art (or a backdrop for `backdrop`). On a phone, tapping a spot searches it, and the phone says what was there. A spot that needs a tool shows the room's `lockedText`, and a search that turns up nothing shows what it cost. Any spot can be searched again, and costs again if there's nothing new. Phones can zoom the picture 2× or 3×. The TV lists what has been found under the picture.
- **Items** are buttons in "The group is carrying". Tap one to read it, **Look closer** (when there's more to see), or try it with each of the other items. Dragging one item onto another does the same.
- **The notebook** shows on the TV and the phones, newest first.
- **Search** puzzles show how many of their spots have been searched. **Light panels** are a grid of buttons on the phones, and the TV shows the lights as they are.
- **Ciphers** get a decoder on the phones once their key has been found: a letter wheel for `shift` (turn it by the number the group found), a key card for `symbols` and `morse`, and an alphabet strip for `mirror` and `numbers`. The shift amount itself is never sent: finding it is the puzzle.
- **Logic puzzles** get a grid to mark ✓ and ✗, and a line-up that turns an order into the code. Both are a scratch pad on that phone only.
- **Number patterns** show their terms large above the keypad.
- **Hidden clue pieces:** the TV counts the ones still hidden, and a found piece says where it was found.
- **Locks to find** appear on the TV and phones as they're found, with a ticker line ("🔓 Ada found a new lock: The Flag Locker"). A **final lock** has a 🏁 banner, and shows the marks found so far in the room's order (never the code's). Each opened lock shows its mark as a badge.

## Difficulty

A host picks **Easy, Normal or Hard**, and each has its own leaderboard. **Normal plays the room exactly as written.**

| | Easy | Hard |
|---|---|---|
| `digitFacts`, `colorDigits`, `wordSequence` | One piece fewer (never below 2) | One piece more (while there's enough to choose from) |
| `cipher` | The shorter half of `words` | The longer half of `words` |
| `sequence` | Steady steps | Growing steps, two patterns woven together, or each term the sum of the two before |
| `deduction` | 3 things | 5 things (Normal: 4) |
| `switches` | 3 × 3, two presses away | 4 × 4, six presses away (Normal: 3 × 3, four) |
| Hints | Cost half the time | The last step of every ladder with two or more is dropped, so hints only nudge |
| Empty searches | Free | Cost 20 seconds (Normal: 10) |

**`minDifficulty`** on a puzzle keeps it only at that difficulty or harder: `"hard"` makes it an extra for experts. The validator plays every length at every difficulty.

## Playing solo: hiding spots

With fewer players than a puzzle has pieces, pieces used to double up on phones: a solo player held them all. Now, if the puzzle's stage has spots marked `hidesPieces`, the pieces nobody would have held are **hidden in those spots** instead, one piece per spot, and the seed picks which. Whoever searches the spot gets the piece on their phone, and the TV shows how many are still hidden.

The validator checks there are enough hiding spots for a solo player: at least one per piece beyond the first, for every puzzle in the stage (remember Hard adds a piece). A stage with no hiding spots deals every piece to a phone, as before.

## Lengths and seasons

- **`lengths`** lists the game lengths a host can pick: `[30, 45, 60]`, or any of those that include the room's `timeLimitMinutes` (its standard game). Leave it out and the room has one length.
- **`minMinutes`** on a puzzle keeps it only for games at least that long. For example, `45` leaves it out of a 30-minute game, and `60` makes it an extra for the extended cut. A shorter game is a shorter room, with the clock set to its length. A stage left with no puzzles is skipped.
- **The validator plays every length through**, 200 puzzle sets each. So a quicker game can never need a key that only a left-out puzzle gives. Cut puzzles in pairs, with the puzzle that gives an item and the one that uses it. The shortest game must keep at least 4 puzzles.
- Each length has its own leaderboard, because a 30-minute game plays fewer puzzles.
- **`seasons`**: `["halloween"]` puts the room under the 🎃 Halloween filter on its shelf (Adults or Family, from `contentRating`), just like a mystery theme's `seasons`.
- Don't mention the clock in the room's texts ("you have forty-five minutes"): the length is the host's choice.

## Sound and pictures

- **`soundscape`** (on the room, and optionally on a stage) sets the background sound on the TV: `drone` (the default), `workshop`, `carnival`, `sea`, `space`, `haunted`, `manor` (a clock and a fire), `storm`, `train`, `night` (crickets), `lounge` (a murmur and soft chords), `arcade` (a games hall after hours), `concert` (a waiting crowd and the beat through the wall), `stadium` (a cheering crowd), `meadow` (birdsong and soft piano), `cave` (echoing drips), `tension` (a slow pulse and distant footsteps) or `silence`. A scene's `backdrop` takes the same names, for the colour behind its spots. The sound is made live in the browser, so there are no audio files to add. The TV also plays short sounds when a lock opens, a new room opens, a code is wrong or a hint is bought, then a gong and a heartbeat in the final minute.
- **`artStyle`** describes the look. With an image model set up, the room's cover and each stage are painted once, from the title, synopsis and stage descriptions only. With the Filmmaker role set up too, each stage's picture is brought to life as a short clip for its reveal, from the same words. So write stage descriptions that paint a picture, and never put an answer in them unless you mean it to be hidden in plain sight.

## The AI game master

When the host keeps **Use the AI game master** on (and an admin has set up the AI), the room's `gameMaster` comes alive:
- It **reacts out loud on the TV** to the start, solves, new rooms, a run of wrong answers, the last five minutes, and the ending. It speaks in its own voice if a Voice model is set up; otherwise the TV's browser reads the line.
- It **writes the hints**. It sees the puzzle, the clue pieces on the group's phones, the spots they've searched and what they found, the items they've looked at closely, their notebook and their wrong tries (never an unsearched spot or a hidden piece), plus your written hint for that step as the direction to nudge in. It never sees the answer. The app also checks every AI hint, and shows your written hint instead if the AI's one gives the answer away or doesn't arrive. So keep writing a good hint ladder: it is both the AI's guide and the fallback.

The AI only writes words. It never changes a puzzle, an answer or the clock.

## Rooms written by AI

With a Storyteller model set up, a host can type a theme on the escape shelf ("a haunted lighthouse") and get a new room in this same format, on their own shelf only. The AI writes the story, the riddles and the villain, and it picks which generators fill the codes and passwords. So every code comes from the same proven templates as yours, and nothing it writes is saved unless the validator passes. A tester AI also has to crack each riddle from its prompt and pieces alone. A good hand-written room is still the best model: the AI is shown this format and follows the same rules, and every kind of puzzle here. Its rooms must have a scene in every stage, a search, something to look at or put together, a cipher, a logic puzzle, something for Hard, and few one-tap steps, and it never places the spots itself: the server lays them out. The tester also has to crack each logic puzzle from its clues, and each riddle from everything its part of the room shows. AI rooms come in one length, the one the host asked for.

AI rooms have **locks to find and a final lock** too (#143). The AI must hide at least two locks with `revealedBy`, and end the last stage on a final lock with its own themed marks and its order written on a spot there. The validator proves they can all be found in time. The tester then gets each final lock as a Normal group would: the mark and digit every other lock in its stage leaves, listed in the stage's order rather than the code's, and everything that stage shows. It has to work out the code. If it can't, the AI is asked to write the order plainly on a spot and say so in the lock's prompt, the same single repair a missed riddle gets.

## Decoy keys

A cipher with only one key has nothing to figure out: find the key, read the word. To make the group think, write the same `{key:<puzzle id>}` in two or three places. Each game picks one place for the real key, and a different one each puzzle set, so "the sill is always right" can't be learned. The other places get **decoy keys**:
- **Symbols and Morse:** a key card that maps the same symbols (or codes) to the letters of a *decoy word* of the same shape: the same length, with repeated letters in the same places. Every card reads as a real word, and only one fits the clue. The decoy words come from the generator's `decoyWords`: real words that the prompt's clue rules out.
- **Shift:** a different amount, which reads as gibberish. A shifted real word almost never lands on another real word, so shift decoys don't use `decoyWords`.

Put one place in every game and the others at `"minDifficulty": "normal"` and `"hard"`: Easy then has 1 key, Normal 2 and Hard 3. Phones list each key found, labelled by where it was found ("From the barred window"), and never say which one is real. Answering with a decoy's word is simply a wrong answer.

```jsonc
"prompt": "A card on the wall reads {cipher}. It names the one thing every patient here is made to swallow.",
"generator": { "type": "cipher", "cipher": "symbols", "words": ["tonic", "pills"], "decoyWords": ["laugh", "dream", "bread", "stars"] }
// …and {key:orders} in the looks of three spots: one plain, one with "minDifficulty": "normal", one with "hard".
```

The validator checks, at every length and difficulty:
- the group can reach every key before the cipher is needed, so it can compare them;
- a game shows at most 3 keys;
- exactly one key reads the answer;
- every symbols or Morse decoy reads a word from `decoyWords`.

If none of your `decoyWords` fits a cipher word's shape, it says so ("add more decoyWords shaped like X"). Decoy words mustn't also be in `words`.

## Editions

`edition` (default 1) says which version of the room this is. When you rebuild a room so that old times no longer compare (new puzzles, a different number of them), bump it: each edition gets its own leaderboards. Old results stay in the database; they just drop off the boards and the shelf's best time. Small fixes (a typo, a better hint) don't need a new edition.

## Worked example: the Workshop, rebuilt

The Workshop (edition 2) keeps its story, villain and riddles, and wraps them in things to search, look at and put together. Here's its first stage, step by step:

1. **A kept riddle** (the tape recorder, with its variants) gives a **rusty key**. It's rusted solid.
2. **A search puzzle**, *The Floor*, needs the drain, the loose tiles and the crate searched. It gives an **oil can**.
3. **A recipe** puts the rusty key and the oil can together: the **oiled key**.
4. **The shackles** are the stage's one `use` step, gated on the oiled key, so they're never a one-tap freebie.
5. **A logic puzzle**, *The Oil Drums* (`deduction`), deals its clues to the phones, or hides them in the stage's `hidesPieces` spots when fewer players join. It gives a **UV torch**, a tool that's never used up.
6. **A shift cipher**, *The Tape Label* (`minMinutes: 45`), has its key on the cassette recorder: `"look": "…'Wind me back {key:rewind}.'"`.

The torch comes back later. In stage 2, the photo halves from the workbench and the drawer make a photograph, and its closer look (`inspectRequires: "uv-torch"`) holds the key to the symbols cipher. On Hard, a notebook spot that only appears on Hard (`minDifficulty: "hard"`, `requires: "uv-torch"`) holds the key to an extra Morse puzzle. A Hard-only coat hook holds a broken key that fits nothing: a red herring.

The scene is laid out on the 1000 × 600 canvas with spots that don't overlap:
- two decoys, the pipes and the bare bulb, whose looks add atmosphere;
- five hiding places, enough for a solo player's extra clue pieces at every difficulty;
- the spots that matter.

Across lengths and difficulties it plays 10 puzzles at 30 minutes, 14 at 45 and 16 at 60, plus Hard's extra. (Edition 4 also hides four of its locks and makes the steel door a final lock: see *Locks to find, and a final lock*.) The validator plays every one of those through, 200 puzzle sets each, and the content tests check the room clears the bar for shipped rooms (`ContentBarTests`), including that no cipher word is already written somewhere in the room.

The Family rooms (edition 2) follow the same shape with gentler parts: the Pirate Ship's apple-barrel riddle gives a ladle, the ladle fishes the galley key out of the stew pot, and a spyglass put together from a lens (a logic puzzle about the cook's pots) and a tube (a search) reads the shift cipher's key off a buoy far out at sea. Their ciphers are numbers (A = 1), mirror and shift with short words; symbols and Morse only turn up on Hard. Easy deals smaller logic puzzles and number patterns.

## Themed rooms

The themed rooms (#137), five for Families and three for Adults, show how to make every puzzle belong to its world, rather than a riddle that could sit in any room. Each generator becomes something the world already has:

| Room | Number pattern | Colours | Logic | Lights | Words across phones | Crafting |
|---|---|---|---|---|---|---|
| The Night Shift (🎃) | the security camera log | prize tickets | the animatronic band's line-up | the breaker panel | the music box's lullaby | a winding key from two halves |
| The Hologram Concert | the drum machine's beat | the fans' glow sticks | the instruments on the riser | the light-up stage jacket | the hit song's chorus | the hologram crystal |
| The Hero Exam | the rescue siren | the rescue teams' scoreboard | the class roll call | the gadget charging dock | the Hero Oath | the power-down gadget |
| The Last Round (🎃) | a generator's fuel gauge | a generator's wires | the survivors on their spawn pads | a generator's switch panel | the server password | the exit gate's fuse |
| The Blocklands | the mine's depth sign | the ore wall | the crafting table's block shelf | the ruin's glow lamps | the portal spell | a pickaxe, a torch, flint and steel |
| The Black Notebook (Adults, 🎃) | the Scribe's numbers by the TV | evidence tags | the passengers in the lift footage | the CCTV wall | the Scribe's true name | a torn black page |
| The Graveyard Shift (Adults, 🎃) | the Maestro's parts log | table six's balloons | table six's seating plan | the relays | Walt's last tape | a hand crank for the Maestro's chest |
| The Last Login (Adults, 🎃) | Nil's leaderboard | generator fuel cans | the still avatars on their pads | the generator breakers | the admin password | an admin keycard |

The tools are the world's tools too: the night guard's flashlight for the dark vent, a UV hairclip for glow-in-the-dark writing, power gloves and X-ray goggles, a wrench for the server box, and a pickaxe and bucket (water on lava makes obsidian). The Adult rooms use a kettle for a key frozen in ice, a torch for under the water tank, a crowbar for boarded hatches and a wireframe lens that sees inside a game's walls. Each room's way out needs something carried from every stage.

**Adults, not gore.** The Adult cuts keep the tone of the Asylum and the Bunker: dread, suspense and death on the table, but nothing graphic. Family rooms can't mention death at all (the validator refuses it), which is why the notebook thriller is Adults only.

**Inspired by, never the real names.** The built-in shelf is public, so a room can borrow a genre and its moods (an animatronic pizzeria, a virtual pop idol, a hero academy, a survivors' game, a world of blocks, a killer's notebook) but never another company's characters, names, logos or catchphrases. A host who wants the real names for their own family night can type the theme into *Write a room with AI*, or use the room editor: those rooms stay on their own shelf.

## Leaderboards

When a game ends, its result is saved in the same step that ends the game. The **score** is the time taken plus the time each hint cost, and lower is better. The ending screen shows where the group ranked, all time or on today's challenge. Times are public. Team names only ever appear on the host's own escapes.

## Tips

- **Keep cipher words out of the room's own text.** If "shelter" is in the synopsis, a cipher that spells SHELTER is answered before it's decoded (and the AI's prompts would carry it too). The content tests catch this.
- **Keep number words out of descriptions.** The picture prompts (title, synopsis, art style and stage descriptions) are checked against every dealt code, digits and number words alike, so "two generators" and "one night" can spell a code by accident. And a cipher's or riddle's answer can't be a word the game master's prompts always use ("clock", "watch"), a field name in the views ("name", "notebook"), or a word in the fixed picture-prompt lines ("Family friendly").
- **Keep answers out of the screens' words.** A riddle whose answer is "clock" can't have a spot drawn as a `clock` prop, and one answered "table" collides with the `"table"` a cipher's view carries. Nor can a hint repeat a prompt word for word. The privacy tests catch all three.
- **Make them search.** A scene with a few decoys, a tool that reveals something, and a key written somewhere unexpected feels like a real room. Codes the group has to work out (a cipher, a pattern, a logic puzzle) beat codes read off a phone.
- **Make the phones matter.** Put at least one puzzle with 3–4 `pieces` in each room. Write every piece so it only makes sense together with the others, for example "the SECOND digit is…".
- **Chain the rooms with items.** A key found in stage 1 opens something in stage 2 or 3. The validator proves no item is needed before it can be found.
- **Keep riddles fair.** They should have one clear answer. List every sensible alternative in `answers`.
- **Write hints as a ladder:** first a nudge, then something close to the answer.
- **Family rooms can be spooky, not gruesome.** The validator refuses words like "blood", "dead" or "kill".
