import { useState } from 'react'
import type { CardCode } from '../lib/types'
import { PlayingCard } from './PlayingCard'

/**
 * A player's own cards on their phone (#181), held up like real ones: face up, and turned over with one tap when somebody
 * leans in. With `onTap` they can be picked, and then `fits` says which ones. Picked by their place, because with two packs
 * there can be two of the same.
 */
export function HandOfCards({ cards, picked = [], fits, onTap }: { cards: CardCode[]; picked?: number[]; fits?: (card: CardCode) => boolean; onTap?: (i: number) => void }) {
  const [hidden, setHidden] = useState(false)
  // Somebody who takes the whole pile still has to see it all without scrolling for long.
  const size = cards.length <= 8 ? 'text-3xl' : cards.length <= 18 ? 'text-2xl' : 'text-lg'
  return (
    <div data-testid="hand" data-count={cards.length}>
      <div className={`flex flex-wrap gap-2 pt-2 ${size}`} role="group" aria-label="Your cards">
        {cards.map((c, i) => {
          const can = !hidden && !!onTap && (fits?.(c) ?? true)
          const up = picked.includes(i) && !hidden
          return (
            <button
              key={i}
              disabled={!can}
              aria-pressed={onTap ? up : undefined}
              onClick={() => onTap?.(i)}
              className={`rounded-[0.3em] transition ${up ? '-translate-y-2 outline-3 outline-offset-2 outline-accent' : ''} ${onTap && !can && !hidden ? 'opacity-40' : ''}`}
            >
              <PlayingCard card={hidden ? null : c} className="align-top" />
            </button>
          )
        })}
      </div>
      <button className="mt-2 min-h-11 text-sm text-muted hover:text-ink" aria-pressed={hidden} onClick={() => setHidden(!hidden)}>
        {hidden ? '👀 Show my cards' : '🙈 Hide my cards'}
      </button>
    </div>
  )
}
