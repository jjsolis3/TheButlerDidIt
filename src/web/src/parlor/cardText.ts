import type { BlackjackHandView, BlackjackMove, BlackjackResultName, BlackjackView, CardCode, CheatView, EightsView, ParlorDefaults, PokerSeatView, PokerView, SuitCode } from '../lib/types'

const RANKS: Record<string, string> = { '2': 'two', '3': 'three', '4': 'four', '5': 'five', '6': 'six', '7': 'seven', '8': 'eight', '9': 'nine', T: 'ten', J: 'jack', Q: 'queen', K: 'king', A: 'ace' }

// Drawn on a 20 × 20 square. As text, every phone would take them from another font, or make them emoji, each its own size.
const SUITS: Record<string, { shape: string; name: string; red: boolean }> = {
  S: { shape: 'M10 1C8 5 1.5 8 1.5 12.5a4 4 0 0 0 7.3 2.3C8.7 16.7 8 18 6.5 19h7C12 18 11.3 16.7 11.2 14.8a4 4 0 0 0 7.3-2.3C18.5 8 12 5 10 1Z', name: 'spades', red: false },
  H: { shape: 'M10 18.5C7 14.5 1.5 11.5 1.5 6.7A4.7 4.7 0 0 1 10 4.2a4.7 4.7 0 0 1 8.5 2.5C18.5 11.5 13 14.5 10 18.5Z', name: 'hearts', red: true },
  D: { shape: 'M10 1 17 10 10 19 3 10Z', name: 'diamonds', red: true },
  C: { shape: 'M10 1.5a4 4 0 0 1 3.3 6.3 4 4 0 1 1-2.1 7C11.3 16.7 12 18 13.5 19h-7C8 18 8.7 16.7 8.8 14.8a4 4 0 1 1-2.1-7A4 4 0 0 1 10 1.5Z', name: 'clubs', red: false },
}

/** "QS": what to print on it, and what to call it out loud. */
export function cardFace(card: CardCode) {
  const suit = SUITS[card[1]]
  return { rank: card[0] === 'T' ? '10' : card[0], ...suit, name: `${RANKS[card[0]]} of ${suit.name}` }
}

/** The suits in the order people sort them, black and red in turn. */
export const SUIT_CODES: SuitCode[] = ['S', 'H', 'C', 'D']
export const suitFace = (suit: SuitCode) => SUITS[suit]

const NUMBERS = ['no', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight']

/** "K": "kings". */
export const rankNames = (rank: string) => (rank === '6' ? 'sixes' : `${RANKS[rank]}s`)

/** "two kings". */
export const countOf = (n: number, rank: string) => `${NUMBERS[n] ?? n} ${n === 1 ? RANKS[rank] : rankNames(rank)}`

/** "1 card", "12 cards". */
export const cardCount = (n: number) => `${n} ${n === 1 ? 'card' : 'cards'}`

export const capital = (text: string) => text.charAt(0).toUpperCase() + text.slice(1)

/** "1st", "2nd", "11th". Nobody has more than a dozen chairs. */
export const ordinal = (n: number) => `${n}${{ 1: 'st', 2: 'nd', 3: 'rd' }[n] ?? 'th'}`

/** 1200 as "1,200", in the reader's own way of writing it. */
export const count = (chips: number) => chips.toLocaleString()

/** "Ana", "Ana and Ben", "Ana, Ben and Cy". */
export const listNames = (names: string[]) => (names.length < 2 ? (names[0] ?? '') : `${names.slice(0, -1).join(', ')} and ${names.at(-1)}`)

/** "Hand 3 of 10", or just "Hand 3" while there's no end in sight. One hand isn't the last of anything. */
export const handTitle = ({ hand, hands, last }: { hand: number; hands: number | null; last: boolean }) => (hands === 1 ? 'One hand' : last ? 'The last hand' : hands === null ? `Hand ${hand}` : `Hand ${hand} of ${hands}`)

/** What the host can pick for a card game (#173). Null is "until I say so". */
export interface CardTable {
  hands: number | null
  decks: number
  /** Phones can say what to do next (#175) */
  hints: boolean
  /** How many empty chairs the app plays for (#181) */
  bots: number
  /** The whole night (#196): a poker tournament, or blackjack that keeps going. Then the number of hands doesn't matter */
  night: boolean
  /** A poker night: about how long it should take */
  minutes: number
  /** A poker night: whoever is out early can come back, once */
  secondChance: boolean
}

/** What a whole night of it is called, and how it differs from a short game. */
export const NIGHTS: Record<string, { title: string; short: string; body: string }> = {
  blackjack: { title: '🌙 Blackjack night', short: '🃏 A short game', body: 'It keeps going until you stop it. Every ten hands, whoever won the most gets points. People can sit down and step away when they like.' },
  poker: { title: '🏆 Poker night', short: '🃏 A short game', body: 'A tournament. The blinds go up with the clock until one of you has every chip: 10, 6 and 3 points, and one for everybody you knock out.' },
}

/** How long a poker night can take: the server's PokerNight.MinutesToChoose. */
export const NIGHT_MINUTES = [
  { id: 30, title: 'Half an hour' },
  { id: 60, title: 'An hour' },
  { id: 120, title: 'Two hours' },
]

/** A hand of Cheat takes as long as ten of Blackjack. */
const MANY = [3, 6, 10, 15, 20, 30]
const FEW = [1, 2, 3, 5, 10]
export const HANDS: Record<string, number[]> = { blackjack: MANY, poker: MANY, 'crazy-eights': FEW, cheat: FEW }
export const DECKS = [4, 6, 8]

/** What "no end in sight" is called in this game. Poker ends by itself, when one of them has won all the chips. */
export const noEnd = (game: string) => (game === 'poker' ? 'Until one of you has it all' : 'Keep playing until I stop it')

const USUAL_TABLE = { decks: 6, hints: true, bots: 0, night: false, minutes: 60, secondChance: true }

/** The card games, and how each is played when nobody picks anything else. */
export const USUAL_TABLES: Record<string, CardTable> = {
  blackjack: { ...USUAL_TABLE, hands: 6 },
  poker: { ...USUAL_TABLE, hands: 10 },
  'crazy-eights': { ...USUAL_TABLE, hands: 3 },
  cheat: { ...USUAL_TABLE, hands: 1 },
}

/** How a host usually plays them (#194): their party settings, or the above without. */
export const usualTables = (mine: ParlorDefaults | null): Record<string, CardTable> =>
  mine
    ? Object.fromEntries(
        Object.entries(USUAL_TABLES).map(([game, table]) => [
          game,
          {
            ...table,
            hints: mine.hints,
            ...(game === 'blackjack' && { hands: mine.blackjackHands, decks: mine.blackjackDecks, night: mine.blackjackNight }),
            ...(game === 'poker' && { hands: mine.pokerHands, night: mine.pokerNight, minutes: mine.pokerNightMinutes, secondChance: mine.pokerSecondChance }),
          },
        ]),
      )
    : USUAL_TABLES

// ---- Blackjack

export const BLACKJACK_MOVES: Record<BlackjackMove, string> = { hit: 'Hit', stand: 'Stand', double: 'Double', split: 'Split' }

export const BLACKJACK_RESULTS: Record<BlackjackResultName, string> = { won: 'Won', lost: 'Lost', bust: 'Too many', push: 'Bet back', blackjack: 'Blackjack!' }

/** "17", or "7 or 17" while an ace can still be either. */
export const handTotal = (h: BlackjackHandView) => (h.soft && h.total < 21 && !h.done ? `${h.total - 10} or ${h.total}` : `${h.total}`)

/** 21 with the first two cards. */
export const isBlackjack = (hands: BlackjackHandView[]) => hands.length === 1 && hands[0].cards.length === 2 && hands[0].total === 21

/** How the house did, for the top of the screen once a hand is settled. */
export function houseTitle({ house, houseTotal, players }: BlackjackView) {
  const hands = players.flatMap((p) => p.hands)
  if (hands.length > 0 && hands.every((h) => h.result === 'bust')) return 'Everyone went over!'
  if (hands.length === 0) return 'Nobody is playing'
  if (houseTotal === null) return ''
  if (houseTotal > 21) return `The house went over, with ${houseTotal}!`
  return houseTotal === 21 && house.length === 2 ? 'Blackjack for the house!' : `The house has ${houseTotal}`
}

export const signed = (n: number) => (n > 0 ? `+${count(n)}` : n < 0 ? `−${count(-n)}` : '±0')

// ---- Poker

/** Who won a finished hand, and with what. With side pots there's a line for each. */
export function pokerOutcome({ pots, players }: PokerView): { title: string; lines: string[] } {
  const names = (seats: string[]) => listNames(seats.map((id) => players.find((p) => p.seatId === id)?.name ?? 'Someone'))
  const winners = [...new Set(pots.flatMap((p) => p.winners))]
  if (pots.length === 1) {
    const [{ chips, hand }] = pots
    return { title: winners.length > 1 ? `${names(winners)} share ${count(chips)}` : `${names(winners)} wins ${count(chips)}`, lines: [hand ? `With ${hand}` : 'Everyone else folded'] }
  }
  return {
    title: `${names(winners)} ${winners.length > 1 ? 'win' : 'wins'}!`,
    lines: pots.map((p, i) => `${i === 0 ? 'Main pot' : 'Side pot'}, ${count(p.chips)}: ${names(p.winners)}${p.hand ? ` with ${p.hand}` : ''}`),
  }
}

/** What a player is up to in this betting round, in a word or two. */
export function pokerStatus(p: PokerSeatView) {
  if (p.out && !p.inHand) return p.place === null ? 'Out' : `Out, ${ordinal(p.place)}`
  if (p.resting) return 'Stepped away'
  if (!p.inHand) return ''
  if (p.folded) return 'Folded'
  if (p.allIn) return 'All in'
  return { fold: 'Folded', check: 'Checked', call: 'Called', raise: 'Raised', none: '' }[p.lastMove ?? 'none']
}

/** "Ana and Ben knocked out Cy." */
export const knockoutLine = ({ name, by }: { name: string; by: string[] }) => (by.length > 0 ? `${listNames(by)} knocked out ${name}!` : `${name} is out!`)

// ---- Crazy Eights and Cheat

const nameIn = ({ players }: EightsView | CheatView, seatId: string | null) => players.find((p) => p.seatId === seatId)?.name ?? 'Someone'

/** How a hand of Crazy Eights ended. */
export const eightsOutcome = (game: EightsView) => (game.wentOut ? `${nameIn(game, game.wentOut)} is out of cards!` : 'Nobody can go on!')

/** What happened last, for those who were looking elsewhere. */
export function eightsNews(game: EightsView) {
  const { lastPlay: last, asked } = game
  if (!last) return 'Same suit, same rank, or an eight.'
  const name = nameIn(game, last.seatId)
  if (last.move === 'laid') return `${name} laid the ${cardFace(last.card!).name}${asked ? `, and asks for ${suitFace(asked).name}` : ''}.`
  return last.move === 'drew' ? `${name} drew a card.` : `${name} had nothing to lay, and there's nothing to draw.`
}

/** The headline in Cheat, and the line under it. */
export function cheatNews(game: CheatView): { title: string; line: string } {
  const { claim } = game
  if (game.stage === 'handOver') return { title: game.wentOut ? `${nameIn(game, game.wentOut)} is out of cards!` : "That's long enough!", line: 'Everyone counts what they have left.' }
  if (claim && game.stage === 'turned')
    return claim.true
      ? { title: "It's the truth!", line: `${claim.by} was wrong, and takes ${cardCount(claim.tookCards)}.` }
      : { title: 'Cheat!', line: `${claim.by} saw through it. ${claim.took} takes ${cardCount(claim.tookCards)}.` }
  if (claim && game.stage === 'doubting') return { title: `${claim.name}: “${capital(countOf(claim.count, claim.rank))}.”`, line: 'Do you believe it?' }
  return { title: `${nameIn(game, game.up)} puts down ${rankNames(game.rank)}`, line: 'Or says so.' }
}
