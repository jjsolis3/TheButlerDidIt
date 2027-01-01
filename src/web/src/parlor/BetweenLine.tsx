import type { HTMLAttributes } from 'react'
import type { BetweenMarkerView } from '../lib/types'

/**
 * The line of Somewhere Between (#180), with an end on either side. With a point it has rings around it, the closer the
 * brighter. On the TV everybody's markers stand on it with their names above, each in the first row where it doesn't touch
 * another one. A phone has only its own, which can be moved when `bar` listens for a finger.
 */
export function BetweenLine({ left, right, point, near = [], markers = [], own, bar, large = false }: { left: string; right: string; point?: number | null; near?: number[]; markers?: BetweenMarkerView[]; own?: number | null; bar?: HTMLAttributes<HTMLDivElement>; large?: boolean }) {
  const rows = inRows(markers)
  return (
    <div data-testid="between-line" data-point={point ?? undefined}>
      {markers.length > 0 && (
        <ul className="relative mb-2" style={{ height: `${(Math.max(...rows) + 1) * ROW}rem` }} aria-label="Markers">
          {markers.map((m, i) => (
            // Shifted by as much as it's along, so the names at the ends stay on the line.
            <li
              key={m.seatId}
              className={`fade-in absolute max-w-56 truncate rounded-full border px-3 py-0.5 text-xl ${m.marks > 0 ? 'border-accent bg-accent/15' : 'border-line bg-surface text-muted'}`}
              style={{ left: `${m.at}%`, bottom: `${rows[i] * ROW}rem`, translate: `-${m.at}% 0` }}
            >
              {m.name} <span aria-label={`${m.marks} ${m.marks === 1 ? 'mark' : 'marks'}`}>+{m.marks}</span>
            </li>
          ))}
        </ul>
      )}
      {/* Its room is there from the start, so the line stays under the finger. */}
      {(bar || own != null) && (
        <p className="relative mb-1 h-5 text-sm font-semibold" aria-hidden>
          {own != null && (
            <span className="absolute" style={{ left: `${own}%`, translate: `-${own}% 0` }}>
              You
            </span>
          )}
        </p>
      )}
      <div {...bar} data-testid="line-bar" className={`relative overflow-hidden rounded-full border border-line bg-gradient-to-r from-sky-900/60 via-surface to-orange-800/60 ${large ? 'h-20' : 'h-16'} ${bar?.className ?? ''}`}>
        {point != null && [...near].reverse().map((far) => <span key={far} className="fade-in absolute inset-y-0 bg-accent/20" style={{ left: `${point - far}%`, width: `${2 * far}%` }} aria-hidden />)}
        {markers.map((m) => (
          <span key={m.seatId} className="absolute inset-y-0 w-1 -translate-x-1/2 bg-ink/60" style={{ left: `${m.at}%` }} aria-hidden />
        ))}
        {point != null && <span className={`fade-in absolute inset-y-0 -translate-x-1/2 bg-accent ${large ? 'w-2.5' : 'w-1.5'}`} style={{ left: `${point}%` }} role="img" aria-label={`The point, ${point} of 100 from ${left} to ${right}`} />}
        {own != null && <span className="absolute inset-y-1 w-2 -translate-x-1/2 rounded-full bg-ink" style={{ left: `${own}%` }} aria-hidden />}
      </div>
      <p className={`font-display mt-3 flex justify-between gap-6 ${large ? 'text-3xl xl:text-4xl' : 'text-lg'}`}>
        <span>{left}</span>
        <span className="text-right">{right}</span>
      </p>
    </div>
  )
}

/** How high a row of names is, in rem. */
const ROW = 2.9

/** Which row each marker's name goes in, from the line up. Widths are a guess from the letters, and on the safe side. */
function inRows(markers: BetweenMarkerView[]) {
  const row: number[] = []
  const ends: number[] = []
  for (const [i, m] of [...markers.entries()].sort((a, b) => a[1].at - b[1].at)) {
    const width = Math.min(m.name.length + 5, 18) * 1.1 // in percent of the line
    const start = m.at - (width * m.at) / 100
    let r = ends.findIndex((end) => end < start)
    if (r < 0) r = ends.length
    ends[r] = start + width
    row[i] = r
  }
  return row
}
