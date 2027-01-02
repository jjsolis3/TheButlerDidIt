import { RemovePlayer, type Act } from './RemovePlayer'

/** Everyone in the round while they work on their phones, and who's done. */
export function SeatsDone({ seats, act }: { seats: { seatId: string; name: string; done: boolean }[]; act: Act }) {
  return (
    <ul className="mt-8 flex flex-wrap gap-3 text-xl">
      {seats.map((s) => (
        <li key={s.seatId} data-done={s.done} className={`rounded-full border px-5 py-2 transition ${s.done ? 'border-accent bg-accent/15' : 'border-line bg-surface text-muted'}`}>
          {s.done ? '✅' : '💭'} {s.name}
          <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
        </li>
      ))}
    </ul>
  )
}
