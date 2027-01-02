import type { ParlorDeckSummary } from '../lib/types'

/** The wrong answers a question needs (TriviaCard.WrongAnswers). */
export const TRIVIA_WRONG = 3

/** What's in a deck, in a few words: "26 to draw · 14 questions · 5 word boards · 32 to describe · 12 trivia questions · 10 funny prompts · 8 things to steal · 6 true stories · 12 pairs of opposites". A game without any is left out. */
export function deckContents(cards: ParlorDeckSummary['cards']) {
  const parts: [string, (n: number) => string][] = [
    ['doodle-relay', (n) => `${n} to draw`],
    ['flock-together', (n) => `${n} question${n === 1 ? '' : 's'}`],
    ['blend-in', (n) => `${n} word board${n === 1 ? '' : 's'}`],
    ['slip-up', (n) => `${n} to describe`],
    ['mind-the-butler', (n) => `${n} door word${n === 1 ? '' : 's'}`],
    ['ring-for-service', (n) => `${n} trivia question${n === 1 ? '' : 's'}`],
    ['best-served-witty', (n) => `${n} funny prompt${n === 1 ? '' : 's'}`],
    ['nobody-leaves-this-house', (n) => `${n} thing${n === 1 ? '' : 's'} to steal`],
    ['a-pinch-of-truth', (n) => `${n} true stor${n === 1 ? 'y' : 'ies'}`],
    ['somewhere-between', (n) => `${n} pair${n === 1 ? '' : 's'} of opposites`],
  ]
  return parts.flatMap(([game, say]) => (cards[game] > 0 ? [say(cards[game])] : [])).join(' · ')
}
