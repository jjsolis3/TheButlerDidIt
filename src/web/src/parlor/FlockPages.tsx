import type { FlockView } from '../lib/types'

/** A feather, drawn here because the emoji for one is missing on older TVs and laptops. */
export function Feather({ className = 'size-5' }: { className?: string }) {
  return (
    <svg viewBox="0 0 24 24" className={`inline-block text-accent ${className}`} aria-hidden>
      <path d="M21 3C13 3 7 7 6 14.5L3 21l1.6.7L7.3 16C15 16 20.5 11 21 3Z" fill="currentColor" />
      <path d="M7 16 16.5 7.5" stroke="var(--theme-bg)" strokeWidth="1.3" strokeLinecap="round" />
    </svg>
  )
}

/** How a round of Flock Together ended: feathers, and what they were worth. */
export function FlockResult({ flock, me }: { flock: FlockView; me?: string }) {
  const seats = [...flock.seats].sort((a, b) => (b.points ?? 0) - (a.points ?? 0) || b.feathers - a.feathers)
  return (
    <section className="mb-8" data-testid="flock-result">
      <h2 className="font-display mb-3 text-3xl">This round</h2>
      <ul className="space-y-1 text-lg">
        {seats.map((s) => (
          <li key={s.seatId} className="flex items-center gap-3">
            <span className="min-w-0 flex-1 truncate">
              {s.name}
              {s.seatId === me && <span className="text-muted"> (you)</span>}
            </span>
            <span className="tabular-nums" aria-label={`${s.feathers} ${s.feathers === 1 ? 'feather' : 'feathers'}`}>
              {s.feathers} <Feather />
            </span>
            <span className={`w-32 text-right whitespace-nowrap ${s.points ? 'text-accent' : 'text-muted'}`}>{s.duck ? '🦆 Odd Duck' : `+${s.points ?? 0}`}</span>
          </li>
        ))}
      </ul>
      <p className="mt-2 text-sm text-muted">Most feathers takes 3 points, then 2, then 1. Whoever's stuck with the Odd Duck takes none.</p>
    </section>
  )
}
