import type { BetweenView } from '../lib/types'
import { PlacesTable } from './PlacesTable'
import { mostOf } from './placesText'

/** How a round of Somewhere Between ended. Two people played it together, so for them it's how much of it they found. */
export function BetweenResult({ between, me }: { between: BetweenView; me?: string }) {
  const rows = between.seats.map((s) => ({ ...s, count: s.marks }))
  const { best } = between
  const marks = rows[0]?.count ?? 0
  return (
    <section className="mb-8 space-y-4" data-testid="between-result">
      <h2 className="font-display text-3xl">{best === null ? mostOf(rows, 'marks', 'Nobody was anywhere near!') : 4 * marks >= 3 * best ? 'You read each other’s minds!' : 2 * marks >= best ? 'You know each other well!' : 'You’re full of surprises!'}</h2>
      {between.cutShort && <p className="text-muted">Nobody was left to look for the next one, so it stopped there.</p>}
      {best === null ? (
        <PlacesTable rows={rows} icon="🎯" unit={['mark', 'marks']} me={me} />
      ) : (
        <>
          <p className="rounded-xl border border-line bg-surface px-4 py-4 text-2xl">
            🎯 {marks} of {best} together <span className="ml-3 text-accent">+{rows[0]?.points ?? 0} each</span>
          </p>
          <p className="text-sm text-muted">Three quarters of the marks are worth 3 points each, half of them 2, and a quarter 1.</p>
        </>
      )}
    </section>
  )
}
