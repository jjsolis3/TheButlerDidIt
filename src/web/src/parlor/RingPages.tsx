import type { RingView } from '../lib/types'
import { PlacesTable } from './PlacesTable'
import { mostOf } from './placesText'
import { inSeconds, LETTERS, tipsOf } from './ringText'
import { useWordsUp } from './useWordsUp'

/**
 * The question. When it's a race to ring, it goes up word by word, and the words to come have their place already, so the
 * ones before them never move. When everyone answers, it's all there at once, to be read.
 */
export function RingQuestion({ ring, serverNow, className = '' }: { ring: RingView; serverNow: string; className?: string }) {
  const words = useWordsUp(ring, serverNow)
  const up = ring.style === 'everyone' ? Infinity : words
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

/**
 * The answers on the TV, when everyone answers (#186): only their letters while there's the question to read. Once it's
 * told, which one is right, and who picked what, the fastest first.
 */
export function RingAnswers({ ring, open }: { ring: RingView; open: boolean }) {
  return (
    <ol className="grid gap-4 lg:grid-cols-2" aria-label="Answers" data-open={open}>
      {ring.answers.map((a) => (
        <li key={a.number} data-right={a.right} className={`rounded-2xl border-2 p-4 transition ${a.right ? 'border-accent bg-accent/15' : 'border-line bg-surface'} ${a.right === false ? 'opacity-60' : ''}`}>
          <div className="flex items-baseline gap-4">
            <span className="font-display text-4xl text-accent">{LETTERS[a.number]}</span>
            <span className={`font-display text-3xl xl:text-4xl ${open ? 'fade-in' : 'invisible'}`}>{a.text}</span>
            {a.right && <span className="ml-auto text-3xl">✅</span>}
          </div>
          {a.picks.length > 0 && (
            <ul className="mt-2 flex flex-wrap gap-x-5 gap-y-1 text-xl">
              {a.picks.map((p) => (
                <li key={p.seatId}>
                  {p.name} <span className="text-base text-muted">{inSeconds(p.ms)}</span>
                  {p.tips > 0 && (
                    <span className="text-accent" aria-label={tipsOf(p.tips)}>
                      {' '}
                      +{p.tips} 🪙
                    </span>
                  )}
                </li>
              ))}
            </ul>
          )}
        </li>
      ))}
    </ol>
  )
}

/** How long there is to read before the answers open. Nobody can be quicker than this, so nobody has to hurry. */
export function ReadingTime({ wait, className = '' }: { wait: number; className?: string }) {
  return (
    <div className={className}>
      <p className="text-muted">👀 Read it first. The answers open when the bell rings.</p>
      <div className="mt-2 h-1.5 overflow-hidden rounded-full bg-line" aria-hidden>
        <div className="reading-time h-full origin-left bg-accent" style={{ animationDuration: `${wait}ms` }} />
      </div>
    </div>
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
