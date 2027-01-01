import type { BlendClueView, BlendResultView } from '../lib/types'

/** What a clue says on any screen: the word, or why there isn't one. */
export const clueText = (c: BlendClueView) => (c.hidden ? '🙈 Hidden' : (c.text ?? 'ran out of time'))

/** How it ended, in a sentence. Before the impostor's last try, only who it was. */
export function outcomeText({ outcome, impostorName, guess }: BlendResultView) {
  switch (outcome) {
    case 'gotAway':
      return `${impostorName} was the impostor, and got away with it!`
    case 'namedIt':
      return `${impostorName} was the impostor. Caught, but they knew the word!`
    case 'caught':
      return guess ? `${impostorName} was the impostor, and thought it was “${guess}”.` : `${impostorName} was the impostor. Caught!`
    case 'calledOff':
      return `The round was called off. ${impostorName} was the impostor.`
    default:
      return `It was ${impostorName}!`
  }
}
