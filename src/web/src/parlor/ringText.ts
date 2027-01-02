import type { RingStyle } from '../lib/types'

/** The answers' letters, the same on the TV and on every phone, so people can talk about them. */
export const LETTERS = ['A', 'B', 'C', 'D']

/** "2.4 seconds". */
export const inSeconds = (ms: number) => `${(ms / 1000).toFixed(1)} s`

export const tipsOf = (n: number) => `${n} ${n === 1 ? 'tip' : 'tips'}`

/** How it's played (#186), for before the first question: on the TV, and shorter on a phone. */
export const HOW_IT_GOES: Record<RingStyle, { title: string; tv: string[]; phone: string }> = {
  everyone: {
    title: '🛎️ Everybody answers!',
    tv: [
      'A question goes up here. Read it: nobody can answer yet.',
      'Then the bell rings, and four answers appear, here and on your phone. Tap yours. Your first tap counts.',
      'The fastest right answer earns 3 tips, the next one 2, every other right one 1. A wrong one costs nothing.',
    ],
    phone: 'Read the question first. When the bell rings, four answers appear here: tap yours, once. The fastest right answer earns 3 tips, the next 2, every other right one 1. A wrong one costs nothing.',
  },
  firstToRing: {
    title: '🔔 Bells at the ready!',
    tv: ['The questions go up here, word by word. Know it? Ring on your phone, and pick the answer there.', 'Right earns 2 tips. Wrong costs 1, and the others can ring.'],
    phone: 'The first to ring picks the answer, here on their phone. Right earns 2 tips, wrong costs 1.',
  },
}
