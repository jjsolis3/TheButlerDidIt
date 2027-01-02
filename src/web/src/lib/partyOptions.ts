import type { AnswerRule, ContentRating, EscapeDifficulty, Pace, PartyMode, RingStyle, Tone } from './types'

/**
 * The choices a new party offers, worded once: the host page (NewParty, NewEscapeParty) and the party settings page
 * (Settings, #102) show the same options with the same words.
 */
export const MODES: { id: PartyMode; title: string; body: string }[] = [
  { id: 'sharedScreen', title: 'Dinner party', body: 'Put the stage on a TV or laptop. Guests use their own phones for secrets and clues.' },
  { id: 'remote', title: 'Video call', body: 'Screen-share the stage on Zoom, Meet or Teams (share tab audio). Guests join on their own devices.' },
  { id: 'passAndPlay', title: 'Pass & play', body: 'One device for everyone. Each guest takes a turn to read their private dossier.' },
]

/**
 * The tones on offer depend on the shelf. The mystery's rating sets the limits (a Family story
 * is always Family); the tone only changes how the AI game master speaks within them.
 */
export const TONES: Record<ContentRating, { id: Tone; title: string; body: string }[]> = {
  mature: [
    { id: 'standard', title: '🍷 Mature', body: 'The full adult experience: scandal, dark humour, the odd risqué remark.' },
    { id: 'clean', title: '👔 Normal', body: 'For mixed company, like work friends or the in-laws: scandal yes, crude no.' },
  ],
  family: [
    { id: 'standard', title: '🧸 Normal', body: 'A proper mystery for all ages: spooky, never scary.' },
    { id: 'playful', title: '😂 Funny', body: 'Silly and over the top: puns, big reactions and jokes for kids.' },
  ],
}

/** How an escape room is played: together around a TV, or on a video call. Pass & play isn't offered: it's a race. */
export const ESCAPE_MODES: { id: PartyMode; title: string; body: string }[] = [
  { id: 'sharedScreen', title: '📺 Together', body: 'A TV or laptop shows the room and the clock; everyone uses their phone.' },
  { id: 'remote', title: '💻 On a video call', body: 'Share the room tab on the call; everyone joins on their own device.' },
]

/** How an evening of parlor games is played. Everyone draws and guesses at once, so there's no pass & play. */
export const PARLOR_MODES: { id: PartyMode; title: string; body: string }[] = [
  { id: 'sharedScreen', title: '📺 Together', body: 'A TV or laptop shows the game; everyone plays on their own phone.' },
  { id: 'remote', title: '💻 On a video call', body: 'Share the game tab on the call; everyone joins on their own device.' },
]

/** How long everyone gets each time (#156), in each game. The times are the server's (each game's TimeFor). */
export const PACES: { id: Pace; title: string; body: Record<string, string> }[] = [
  { id: 'normal', title: '🙂 Normal', body: { 'doodle-relay': '75 seconds to draw, 40 to guess', 'flock-together': '35 seconds to answer', 'blend-in': '40 seconds a clue, 2 minutes to vote', 'slip-up': 'A minute a turn', 'mind-the-butler': '2 minutes a clue, and 2 to open doors', 'ring-for-service': '12 seconds to answer',
      'best-served-witty': '45 seconds a prompt, 20 to vote', 'nobody-leaves-this-house': '90 seconds to read your card, 30 a night, 2½ minutes a day', 'a-pinch-of-truth': '55 seconds to write, about 30 to pick', 'somewhere-between': '55 seconds a clue, 30 to place it', blackjack: '20 seconds to bet, 45 to play', poker: '30 seconds a turn', 'crazy-eights': '25 seconds a turn', cheat: '30 seconds a turn, 10 to doubt it' } },
  { id: 'quick', title: '⚡ Quick', body: { 'doodle-relay': '45 seconds to draw, 25 to guess', 'flock-together': '20 seconds to answer', 'blend-in': '20 seconds a clue, a minute to vote', 'slip-up': '40 seconds a turn', 'mind-the-butler': 'A minute a clue, and one to open doors', 'ring-for-service': '7 seconds to answer',
      'best-served-witty': '30 seconds a prompt, 12 to vote', 'nobody-leaves-this-house': '45 seconds to read your card, 20 a night, 90 a day', 'a-pinch-of-truth': '35 seconds to write, about 15 to pick', 'somewhere-between': '35 seconds a clue, 18 to place it', blackjack: '12 seconds to bet, 25 to play', poker: '15 seconds a turn', 'crazy-eights': '12 seconds a turn', cheat: '15 seconds a turn, 6 to doubt it' } },
  { id: 'relaxed', title: '🛋️ Relaxed', body: { 'doodle-relay': '2 minutes to draw, 1 to guess', 'flock-together': 'A minute to answer', 'blend-in': '75 seconds a clue, 4 minutes to vote', 'slip-up': '90 seconds a turn', 'mind-the-butler': '4 minutes a clue, and 4 to open doors', 'ring-for-service': '20 seconds to answer',
      'best-served-witty': '75 seconds a prompt, 30 to vote', 'nobody-leaves-this-house': '3 minutes to read your card, 1 a night, 5 a day', 'a-pinch-of-truth': '90 seconds to write, about 45 to pick', 'somewhere-between': '90 seconds a clue, 50 to place it', blackjack: '40 seconds to bet, 75 to play', poker: 'A minute a turn', 'crazy-eights': '50 seconds a turn', cheat: 'A minute a turn, 20 to doubt it' } },
  {
    id: 'noClock',
    title: '🧸 No clock',
    body: {
      'doodle-relay': 'Moves on when everyone’s done: good with little ones',
      'flock-together': 'Moves on when everyone’s done: good with little ones',
      'blend-in': 'Take all the time you like over each clue, and the vote',
      'slip-up': 'Five phrases a turn, however long they take',
      'mind-the-butler': 'Take all the time you like over clues and doors',
      'ring-for-service': 'Until everyone has answered: go on when you’re ready',
      'best-served-witty': 'Until everyone has written something',
      'nobody-leaves-this-house': 'Talk for as long as you like before you vote',
      'a-pinch-of-truth': 'Until everyone has written something, and picked',
      'somewhere-between': 'Take all the time you like over clues and markers',
      blackjack: 'Moves on when everyone has bet, and played',
      poker: 'Take all the time you like over each turn',
      'crazy-eights': 'Take all the time you like over each turn',
      cheat: 'Goes on when everyone has doubted it, or let it go',
    },
  },
]

/** Who gets to answer in Ring for Service (#186). */
export const BELLS: { id: RingStyle; title: string; body: string }[] = [
  { id: 'everyone', title: '🙋 Everybody answers', body: 'Everyone has time to read the question, and then picks an answer. The fastest right answers earn most.' },
  { id: 'firstToRing', title: '🔔 First to ring', body: 'Whoever rings first answers alone. Right earns 2 tips, wrong costs 1. For a few quick people in one room.' },
]

export const DIFFICULTIES: { id: EscapeDifficulty; title: string }[] = [
  { id: 'easy', title: '🙂 Easy' },
  { id: 'normal', title: '😐 Normal' },
  { id: 'hard', title: '😈 Hard' },
]

/**
 * Who answers an escape room's puzzles (#132). Taking turns shares the room out: one keen player can't do it all, and
 * whoever holds a puzzle is the one who searches for what it needs.
 */
export const ANSWER_RULES: { id: AnswerRule; title: string; body: string }[] = [
  { id: 'takeIt', title: '🙋 Take a puzzle', body: 'Each player takes one puzzle at a time and only they can answer it. Stuck? Hand it back, or someone takes over after a while.' },
  { id: 'dealt', title: '🃏 Dealt at random', body: 'Each room’s puzzles are dealt round the table as it opens. Pass yours on if you’re stuck.' },
  { id: 'anyone', title: '👐 Anyone, any time', body: 'Everyone can answer everything, as in a small group of two.' },
]
