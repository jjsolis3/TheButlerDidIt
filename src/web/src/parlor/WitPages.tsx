import type { WitView } from '../lib/types'
import { PlacesTable } from './PlacesTable'
import { mostOf } from './placesText'

/** How a round of Best Served Witty ended. */
export function WitResult({ wit, me }: { wit: WitView; me?: string }) {
  const rows = wit.seats.map((s) => ({ ...s, count: s.laughs }))
  return (
    <section className="mb-8 space-y-4" data-testid="wit-result">
      <h2 className="font-display text-3xl">{mostOf(rows, 'laughs', 'Nobody laughed!')}</h2>
      {wit.cutShort && <p className="text-muted">Too few people were left to vote, so it stopped there.</p>}
      <PlacesTable rows={rows} icon="😂" unit={['laugh', 'laughs']} me={me} />
    </section>
  )
}
