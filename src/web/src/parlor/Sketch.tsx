import { memo } from 'react'
import type { Drawing, Stroke } from '../lib/types'
import { INKS, NIBS, PAGE, PAPER, pathOf, replay } from './ink'

const line = (s: Stroke) => ({ d: pathOf(s.points), stroke: INKS[s.color].hex, strokeWidth: NIBS[s.width].size })

/** The lines of a drawing, without the paper. Memoized: while someone draws, only the line under their finger changes. */
export const Lines = memo(function Lines({ strokes, seconds = 0 }: { strokes: Stroke[]; seconds?: number }) {
  const times = seconds > 0 ? replay(strokes, seconds) : null
  return (
    <g fill="none" strokeLinecap="round" strokeLinejoin="round">
      {strokes.map((s, i) => (
        <path
          key={i}
          {...line(s)}
          {...(times && { pathLength: 1, className: 'draw-line', style: { animationDelay: `${times[i].delay}s`, animationDuration: `${times[i].duration}s` } })}
        />
      ))}
    </g>
  )
})

/** A finished drawing on its paper. `seconds` draws it again, line by line, over that long (the TV's reveal). */
export function Sketch({ drawing, by, seconds = 0, className = '' }: { drawing: Drawing; by?: string; seconds?: number; className?: string }) {
  return (
    <svg
      viewBox={`0 0 ${PAGE} ${PAGE}`}
      role="img"
      aria-label={by ? `${by}'s drawing` : 'The drawing to guess'}
      data-testid="sketch"
      className={`aspect-square rounded-xl shadow-lg ${className}`}
      style={{ background: PAPER }}
    >
      <Lines strokes={drawing.strokes} seconds={seconds} />
    </svg>
  )
}
