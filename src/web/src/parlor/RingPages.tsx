import type { RingView } from '../lib/types'
import { useWordsUp } from './useWordsUp'

/** The question, as far as it's up. The words to come have their place already, so the ones before them never move. */
export function RingQuestion({ ring, serverNow, className = '' }: { ring: RingView; serverNow: string; className?: string }) {
  const up = useWordsUp(ring, serverNow)
  return (
    <p className={`font-display leading-tight text-balance ${className}`} data-testid="ring-question">
      {ring.question?.split(' ').map((word, i) => (
        <span key={i} className={i < up ? '' : 'invisible'}>
          {i > 0 && ' '}
          {word}
        </span>
      ))}
      {ring.cut && <span className="text-accent">…</span>}
    </p>
  )
}

/** What it isn't, and who thought so. */
export function RingTries({ ring, className = '' }: { ring: RingView; className?: string }) {
  if (ring.tries.length === 0) return null
  return (
    <ul className={`flex flex-wrap gap-x-6 gap-y-1 text-muted ${className}`} aria-label="Not the answer">
      {ring.tries.map((t) => (
        <li key={t.name}>
          <span aria-hidden>❌ </span>
          {t.answer ? (
            <>
              <span className="line-through">{t.answer}</span> ({t.name})
            </>
          ) : (
            `${t.name} ran out of time`
          )}
        </li>
      ))}
    </ul>
  )
}

/** How a round of Ring for Service ended. */
export function RingResult({ ring, me }: { ring: RingView; me?: string }) {
  const seats = [...ring.seats].sort((a, b) => b.tips - a.tips || a.name.localeCompare(b.name))
  const best = seats.filter((s) => s.tips > 0 && s.tips === seats[0].tips)
  return (
    <section className="mb-8 space-y-4" data-testid="ring-result">
      <h2 className="font-display text-3xl">{best.length === 0 ? 'Nobody earned a tip!' : best.length > 1 ? 'A draw!' : `${best[0].name} gets the most tips!`}</h2>
      {ring.cutShort && <p className="text-muted">Too few people were left to play on, so it stopped there.</p>}
      <ul className="divide-y divide-line rounded-xl border border-line bg-surface text-lg">
        {seats.map((s) => (
          <li key={s.seatId} className="flex items-baseline justify-between gap-4 px-4 py-2.5">
            <span className="min-w-0 truncate">
              {s.name}
              {s.seatId === me && ' (you)'}
            </span>
            <span className="shrink-0 tabular-nums">
              <span aria-label={`${s.tips} ${s.tips === 1 ? 'tip' : 'tips'}`}>🪙 {s.tips}</span>
              <span className={`ml-4 ${s.points ? 'text-accent' : 'text-muted'}`}>+{s.points ?? 0}</span>
            </span>
          </li>
        ))}
      </ul>
      <p className="text-sm text-muted">Most tips is worth 3 points, then 2, then 1.</p>
    </section>
  )
}
