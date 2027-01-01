import type { PinchView } from '../lib/types'
import { PlacesTable } from './PlacesTable'
import { mostOf } from './placesText'

/** How a round of A Pinch of Truth ended. */
export function PinchResult({ pinch, me }: { pinch: PinchView; me?: string }) {
  const rows = pinch.seats.map((s) => ({ ...s, count: s.pinches }))
  return (
    <section className="mb-8 space-y-4" data-testid="pinch-result">
      <h2 className="font-display text-3xl">{mostOf(rows, 'salt', 'Nobody believed a thing!')}</h2>
      {pinch.cutShort && <p className="text-muted">Too few people were left to fool, so it stopped there.</p>}
      <PlacesTable rows={rows} icon="🧂" unit={['pinch of salt', 'pinches of salt']} me={me} />
    </section>
  )
}
