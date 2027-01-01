export type Place = { seatId: string; name: string; count: number; points: number | null }

/** What everybody collected in a round, the most first, and the points it was worth: for the games that end that way. */
export function PlacesTable({ rows, icon, unit, me }: { rows: Place[]; icon: string; unit: [one: string, more: string]; me?: string }) {
  const sorted = [...rows].sort((a, b) => b.count - a.count || a.name.localeCompare(b.name))
  return (
    <>
      <ul className="divide-y divide-line rounded-xl border border-line bg-surface text-lg">
        {sorted.map((s) => (
          <li key={s.seatId} className="flex items-baseline justify-between gap-4 px-4 py-2.5">
            <span className="min-w-0 truncate">
              {s.name}
              {s.seatId === me && ' (you)'}
            </span>
            <span className="shrink-0 tabular-nums">
              <span aria-label={`${s.count} ${unit[s.count === 1 ? 0 : 1]}`}>
                {icon} {s.count}
              </span>
              <span className={`ml-4 ${s.points ? 'text-accent' : 'text-muted'}`}>+{s.points ?? 0}</span>
            </span>
          </li>
        ))}
      </ul>
      <p className="text-sm text-muted">The most {unit[1]} is worth 3 points, then 2, then 1.</p>
    </>
  )
}
