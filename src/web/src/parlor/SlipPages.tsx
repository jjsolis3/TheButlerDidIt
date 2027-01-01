import type { SlipCardResult, SlipSideView, SlipView } from '../lib/types'

const RESULTS: Record<SlipCardResult, { icon: string; label: string }> = {
  guessed: { icon: '✅', label: 'guessed' },
  slipped: { icon: '🚨', label: 'a slip' },
  skipped: { icon: '⏭️', label: 'skipped' },
  outOfTime: { icon: '⌛', label: 'out of time' },
}

/** Phrases that are done with, and what became of them. */
export function SlipCards({ cards }: { cards: SlipView['cards'] }) {
  return (
    <ul className="flex flex-wrap gap-2" aria-label="Phrases so far">
      {cards.map((c, i) => (
        <li key={i} className={`fade-in rounded-full border px-4 py-1.5 ${c.result === 'guessed' ? 'border-accent bg-accent/15' : 'border-line bg-surface text-muted'}`}>
          <span aria-hidden>{RESULTS[c.result].icon}</span> {c.phrase}
          <span className="sr-only">, {RESULTS[c.result].label}</span>
        </li>
      ))}
    </ul>
  )
}

const ICONS: Record<string, string> = { Foxes: '🦊', Owls: '🦉' }

/** A team with its animal, or a player on their own. */
export const SideName = ({ side }: { side: Pick<SlipSideView, 'name' | 'team'> }) => (
  <>
    {side.team && <span aria-hidden>{ICONS[side.name]} </span>}
    {side.name}
  </>
)

/** How a round of Slip-Up ended. */
export function SlipResult({ slip, me }: { slip: SlipView; me?: string }) {
  const sides = [...slip.sides].sort((a, b) => b.points - a.points)
  const winners = sides.filter((s) => s.points > 0 && s.points === sides[0].points)
  return (
    <section className="mb-8 space-y-4" data-testid="slip-result">
      <h2 className="font-display text-3xl">{winners.length === 0 ? 'Nobody scored!' : winners.length > 1 ? 'A draw!' : winners[0].team ? `The ${winners[0].name} win!` : `${winners[0].name} wins the round!`}</h2>
      {slip.cutShort && <p className="text-muted">Too few people were left to play on, so it stopped there.</p>}
      <ul className="space-y-3 text-lg">
        {sides.map((side) => (
          <li key={side.name} className="rounded-xl border border-line bg-surface px-4 py-3">
            <span className="flex justify-between gap-3">
              <span className="font-display min-w-0 truncate text-2xl">
                <SideName side={side} />
              </span>
              <span className="font-display text-2xl tabular-nums">{side.points}</span>
            </span>
            {side.seats.map((s) => (
              <span key={s.seatId} className="flex justify-between gap-3 text-base text-muted">
                <span className="min-w-0 truncate">
                  {side.team ? s.name : 'To the evening'}
                  {s.seatId === me && ' (you)'}
                </span>
                <span className={`tabular-nums ${s.points ? 'text-accent' : ''}`}>+{s.points ?? 0}</span>
              </span>
            ))}
          </li>
        ))}
      </ul>
      {slip.cards.length > 0 && (
        <div className="space-y-2">
          <p className="text-sm text-muted">{slip.cardsBy ? `${slip.cardsBy}'s last turn` : 'The last turn'}</p>
          <SlipCards cards={slip.cards} />
        </div>
      )}
      <p className="text-sm text-muted">Winning is worth 3 points each. Anyone else whose side scored takes 1.</p>
    </section>
  )
}
