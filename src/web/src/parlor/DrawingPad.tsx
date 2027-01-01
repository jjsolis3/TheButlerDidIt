import { useRef, useState, type PointerEvent } from 'react'
import type { Stroke } from '../lib/types'
import { INKS, MAX_POINTS, MAX_STROKES, NIBS, PAGE, PAPER, pathOf, pointCount, simplify } from './ink'
import { Lines } from './Sketch'

/**
 * Paper to draw on with a finger, a pen or a mouse. Lines are kept on a page of 1000 × 1000 whatever the phone's size, so
 * a drawing looks the same on every screen. `strokes` are the finished lines; the one being drawn is added when the
 * finger lifts, with the points it doesn't need taken out. `onLive` hears about it before that, so time running out in
 * the middle of a line doesn't lose the line.
 */
export function DrawingPad({ strokes, onChange, onLive }: { strokes: Stroke[]; onChange: (strokes: Stroke[]) => void; onLive: (strokes: Stroke[]) => void }) {
  const [color, setColor] = useState(0)
  const [width, setWidth] = useState(1)
  const [live, setLive] = useState<number[] | null>(null)
  // Which finger is drawing: a second one resting on the screen doesn't count.
  const pointer = useRef<number | null>(null)
  const outOfInk = strokes.length >= MAX_STROKES || pointCount(strokes) >= MAX_POINTS

  const at = (e: PointerEvent<SVGSVGElement>) => {
    const box = e.currentTarget.getBoundingClientRect()
    const unit = (v: number) => Math.round(Math.min(1, Math.max(0, v)) * PAGE)
    return [unit((e.clientX - box.left) / box.width), unit((e.clientY - box.top) / box.height)]
  }
  // What's left of the pen: a very long scribble is cut short rather than refused when it's handed in.
  const inked = (line: number[]): Stroke[] => [...strokes, { color, width, points: simplify(line).slice(0, Math.max(1, MAX_POINTS - pointCount(strokes)) * 2) }]
  const draw = (line: number[]) => {
    setLive(line)
    onLive(inked(line))
  }
  const down = (e: PointerEvent<SVGSVGElement>) => {
    if (pointer.current !== null || outOfInk || e.button > 0) return
    pointer.current = e.pointerId
    e.currentTarget.setPointerCapture(e.pointerId) // keep the line when the finger slides off the edge
    draw(at(e))
  }
  const move = (e: PointerEvent<SVGSVGElement>) => {
    if (e.pointerId !== pointer.current || !live) return
    const [x, y] = at(e)
    if (Math.hypot(x - live[live.length - 2], y - live[live.length - 1]) >= 3) draw([...live, x, y])
  }
  const up = (e: PointerEvent<SVGSVGElement>) => {
    if (e.pointerId !== pointer.current) return
    pointer.current = null
    if (live) onChange(inked(live))
    setLive(null)
  }

  return (
    <div className="space-y-3" data-testid="drawing-pad">
      <svg
        viewBox={`0 0 ${PAGE} ${PAGE}`}
        role="application"
        aria-label="Draw here"
        data-testid="paper"
        className="aspect-square w-full cursor-crosshair touch-none rounded-xl shadow-lg select-none"
        style={{ background: PAPER }}
        onPointerDown={down}
        onPointerMove={move}
        onPointerUp={up}
        onPointerCancel={up}
      >
        <Lines strokes={strokes} />
        {live && <path d={pathOf(live)} fill="none" stroke={INKS[color].hex} strokeWidth={NIBS[width].size} strokeLinecap="round" strokeLinejoin="round" />}
      </svg>
      <div className="flex justify-between gap-1" role="radiogroup" aria-label="Color">
        {INKS.map((ink, i) => (
          <button
            key={ink.name}
            role="radio"
            aria-checked={color === i}
            aria-label={ink.name}
            onClick={() => setColor(i)}
            className={`size-10 rounded-full border-4 transition ${color === i ? 'scale-110 border-accent' : 'border-line'}`}
            style={{ background: ink.hex }}
          />
        ))}
      </div>
      <div className="flex items-center gap-2">
        <div className="flex gap-1" role="radiogroup" aria-label="Pen">
          {NIBS.map((nib, i) => (
            <button
              key={nib.name}
              role="radio"
              aria-checked={width === i}
              aria-label={`${nib.name} pen`}
              onClick={() => setWidth(i)}
              className={`grid size-11 place-items-center rounded-lg border ${width === i ? 'border-accent bg-accent/15' : 'border-line bg-surface'}`}
            >
              <span className="rounded-full bg-ink" style={{ width: 4 + nib.size / 2.2, height: 4 + nib.size / 2.2 }} />
            </button>
          ))}
        </div>
        <button onClick={() => onChange(strokes.slice(0, -1))} disabled={strokes.length === 0} className="ml-auto min-h-11 rounded-lg border border-line bg-surface px-3 text-sm disabled:opacity-40">
          ↩️ Undo
        </button>
        <button
          onClick={() => confirm('Start again on a clean page?') && onChange([])}
          disabled={strokes.length === 0}
          className="min-h-11 rounded-lg border border-line bg-surface px-3 text-sm disabled:opacity-40"
        >
          🗑️ Clear
        </button>
      </div>
      {outOfInk && <p className="text-sm text-accent">Your pen is out of ink! Undo something to draw more.</p>}
    </div>
  )
}
