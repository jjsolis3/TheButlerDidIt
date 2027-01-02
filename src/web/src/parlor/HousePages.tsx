import type { HouseSeatView, HouseView } from '../lib/types'
import { listOf, PARTS } from './houseText'
import { RemovePlayer, type Act } from './RemovePlayer'

/** A few lines, each with a picture and a few words in bold. */
export function Points({ items, className = '' }: { items: { icon: string; title: string; text: string }[]; className?: string }) {
  return (
    <ul className={`space-y-3 ${className}`}>
      {items.map((x) => (
        <li key={x.title} className="flex gap-3">
          <span aria-hidden>{x.icon}</span>
          <span>
            <strong>{x.title}</strong> <span className="text-muted">{x.text}</span>
          </span>
        </li>
      ))}
    </ul>
  )
}

/** Who's upstairs, and who's in the cellar: what they were, and whom they're knocking for. */
export function WhoIsWhere({ house, act }: { house: HouseView; act?: Act }) {
  const [up, down] = [house.seats.filter((s) => !s.inCellar), house.seats.filter((s) => s.inCellar)]
  return (
    <div className="grid gap-8 lg:grid-cols-[2fr_1fr]">
      <section aria-label="Upstairs">
        <h2 className="text-sm font-semibold tracking-widest text-muted uppercase">Upstairs</h2>
        <ul className="mt-3 flex flex-wrap gap-3 text-xl">
          {up.map((s) => (
            <li key={s.seatId} className={`rounded-full border px-5 py-2 transition ${s.voted || s.ready ? 'border-accent bg-accent/15' : 'border-line bg-surface'}`}>
              {s.name}
              {s.voted && ' 🗳️'}
              {s.ready && ' ✅'}
              {s.vote && <span className="text-muted"> → {s.vote}</span>}
              <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
            </li>
          ))}
        </ul>
      </section>
      {down.length > 0 && (
        <section aria-label="In the cellar">
          <h2 className="text-sm font-semibold tracking-widest text-muted uppercase">In the cellar</h2>
          <ul className="mt-3 space-y-2 text-xl">
            {down.map((s) => (
              <li key={s.seatId}>
                <Was seat={s} />
                {s.vote && <span className="text-muted"> → {s.vote}</span>}
                {s.knock && <span className="text-accent"> ✊ knocks for {s.knock}</span>}
                <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
              </li>
            ))}
          </ul>
        </section>
      )}
    </div>
  )
}

function Was({ seat }: { seat: HouseSeatView }) {
  if (!seat.part) return <>{seat.name}</>
  const { icon, name } = PARTS[seat.part]
  return (
    <>
      <span aria-hidden>{icon}</span> {seat.name} <span className="text-base text-muted">({name})</span>
    </>
  )
}

/** How a game of Nobody Leaves This House ended, with what everybody was. */
export function HouseResult({ house, me }: { house: HouseView; me?: string }) {
  const culprits = house.seats.filter((s) => s.part === 'culprit').map((s) => s.name)
  const did = culprits.length === 1 ? `It was ${culprits[0]}` : `It was ${listOf(culprits)}`
  return (
    <section className="mb-8 space-y-4" data-testid="house-result">
      <h2 className="font-display text-3xl">{did}!</h2>
      <p className="text-muted">
        {house.outcome === 'calledOff'
          ? 'Somebody had to go home, and that would have decided it. Nobody takes points from this one.'
          : house.outcome === 'caught'
            ? `Caught at ${house.house} on day ${house.night}. The guests win!`
            : `They got away with ${listOf(house.loot)}.`}
      </p>
      <ul className="divide-y divide-line rounded-xl border border-line bg-surface text-lg">
        {house.seats.map((s) => (
          <li key={s.seatId} className="flex items-baseline justify-between gap-4 px-4 py-2.5">
            <span className="min-w-0 truncate">
              <Was seat={s} />
              {s.seatId === me && ' (you)'}
            </span>
            <span className={`shrink-0 tabular-nums ${s.points ? 'text-accent' : 'text-muted'}`}>+{s.points ?? 0}</span>
          </li>
        ))}
      </ul>
      {house.outcome !== 'calledOff' && (
        <p className="text-sm text-muted">{house.outcome === 'caught' ? 'Everyone who isn’t a culprit takes 2 points, and 1 more for the right name at the end.' : `${culprits.length === 1 ? 'The culprit takes' : 'The culprits take'} 3 points${culprits.length === 1 ? '' : ' each'}, from the cellar too.`}</p>
      )}
    </section>
  )
}

