import type { RingView } from '../lib/types'
import { PlacesTable } from './PlacesTable'
import { mostOf } from './placesText'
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
  const rows = ring.seats.map((s) => ({ ...s, count: s.tips }))
  return (
    <section className="mb-8 space-y-4" data-testid="ring-result">
      <h2 className="font-display text-3xl">{mostOf(rows, 'tips', 'Nobody earned a tip!')}</h2>
      {ring.cutShort && <p className="text-muted">Too few people were left to play on, so it stopped there.</p>}
      <PlacesTable rows={rows} icon="🪙" unit={['tip', 'tips']} me={me} />
    </section>
  )
}
