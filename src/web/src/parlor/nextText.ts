import type { NextBy } from '../lib/types'

/** Who picks what's next (#196). */
export const NEXT_BY: { id: NextBy; title: string; body: string }[] = [
  { id: 'host', title: '🎩 The host picks', body: 'You choose every game on the TV.' },
  { id: 'vote', title: '❤️ Everybody votes', body: 'After every round each phone gives up to three hearts, and the most wins.' },
  { id: 'programme', title: '🗓️ A programme', body: 'Say how long you have, and there’s a line-up for the whole evening.' },
]

/** How long a programme can be for: the server's WhatsNext.MinutesToChoose. */
export const PLAN_MINUTES = [30, 60, 90, 120, 180]
