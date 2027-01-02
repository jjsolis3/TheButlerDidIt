import type { CardHolderView } from '../lib/types'
import { BotMark } from './CardPages'
import { PlayingCard } from './PlayingCard'
import { RemovePlayer, type Act } from './RemovePlayer'

/** Everyone at the table in Crazy Eights and Cheat (#181): how many cards they have, and once the hand is over, which ones. */
export function CardSeats({ players, up, first, unit, status, act }: { players: CardHolderView[]; up: string | null; first: string | null; unit: 'card' | 'point'; status: (p: CardHolderView) => string; act: Act }) {
  const few = players.length <= 6
  return (
    <ul className={`mt-5 grid gap-3 ${few ? 'grid-cols-2 lg:grid-cols-3' : 'grid-cols-2 lg:grid-cols-4'}`} aria-label="Players">
      {players.map((p) => {
        const lit = p.seatId === up || p.seatId === first
        return (
          <li key={p.seatId} data-testid="card-seat" data-up={p.seatId === up} className={`rounded-xl border px-4 py-3 ${lit ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
            <div className="flex items-center justify-between gap-3">
              <p className="flex min-w-0 items-baseline text-xl">
                <span className="truncate">{p.name}</span>
                {p.bot ? <BotMark /> : <RemovePlayer name={p.name} seatId={p.seatId} act={act} />}
              </p>
              {p.cards === null && (
                <p className="flex shrink-0 items-center gap-2" aria-label={`${p.count} ${p.count === 1 ? 'card' : 'cards'}`}>
                  <span className={`font-display lining-nums ${few ? 'text-4xl' : 'text-3xl'} ${p.count === 1 ? 'text-accent' : ''}`}>{p.count}</span>
                  <PlayingCard card={null} className="text-sm" />
                </p>
              )}
            </div>
            {p.cards && p.cards.length > 0 && (
              // Spread out like a fan: with twenty of them only the corners show, and that's where it says what they are.
              <div className={`mt-2 flex pr-[1.4em] ${few ? 'text-2xl' : 'text-lg'}`}>
                {p.cards.map((c, i) => (
                  <span key={i} className={i === p.cards!.length - 1 ? 'shrink-0' : 'w-[1.5em] min-w-0 shrink'}>
                    <PlayingCard card={c} className="fade-in" />
                  </span>
                ))}
              </div>
            )}
            <p className="min-h-7 truncate text-lg text-muted">
              {p.added !== null ? (
                <>
                  <span className={p.added === 0 ? 'text-accent' : 'text-ink'}>+{p.added}</span>
                  {p.against !== p.added && ` · ${p.against} ${unit}s in all`}
                </>
              ) : (
                <>
                  {status(p) || (p.against > 0 ? `${p.against} ${p.against === 1 ? unit : `${unit}s`} so far` : '')}
                  {p.away && ' 💤'}
                </>
              )}
            </p>
          </li>
        )
      })}
    </ul>
  )
}
