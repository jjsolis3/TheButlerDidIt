import type { Stroke } from '../lib/types'

/** A page is this many units across, on every screen. Mirrors Drawing.Size on the server, like the limits below. */
export const PAGE = 1000
export const MAX_STROKES = 500
export const MAX_POINTS = 3000

/** The pens, by the color number a stroke carries. Chosen to be told apart on the paper, by color-blind players too. */
export const INKS = [
  { name: 'black', hex: '#1f1a17' },
  { name: 'red', hex: '#d0213a' },
  { name: 'orange', hex: '#ef7d22' },
  { name: 'yellow', hex: '#e8b21a' },
  { name: 'green', hex: '#2b8a3e' },
  { name: 'blue', hex: '#1b6fb8' },
  { name: 'purple', hex: '#7a3f9d' },
  { name: 'brown', hex: '#85552f' },
]
export const NIBS = [
  { name: 'thin', size: 7 },
  { name: 'medium', size: 16 },
  { name: 'thick', size: 40 },
]
export const PAPER = '#fbf6ea'

export const pointCount = (strokes: Stroke[]) => strokes.reduce((n, s) => n + s.points.length / 2, 0)

/** A stroke as an SVG path. A tap is one point: a line too short to see, which the round pen turns into a dot. */
export function pathOf(points: number[]): string {
  if (points.length <= 2) return `M${points[0]} ${points[1]}h.01`
  let d = `M${points[0]} ${points[1]}L`
  for (let i = 2; i < points.length; i += 2) d += `${points[i]} ${points[i + 1]} `
  return d
}

const lengthOf = (points: number[]) => {
  let total = 1
  for (let i = 2; i < points.length; i += 2) total += Math.hypot(points[i] - points[i - 2], points[i + 1] - points[i - 1])
  return total
}

/** When each stroke starts and how long it takes, to draw the whole picture again in `seconds`. */
export function replay(strokes: Stroke[], seconds: number): { delay: number; duration: number }[] {
  const lengths = strokes.map((s) => lengthOf(s.points))
  const total = lengths.reduce((a, b) => a + b, 0)
  let before = 0
  return lengths.map((length) => {
    const delay = (before / total) * seconds
    before += length
    return { delay, duration: (length / total) * seconds }
  })
}

/**
 * Fewer points for the same line (Ramer–Douglas–Peucker): keep the two ends, find the point furthest from the straight
 * line between them, and if it's further than `tolerance`, keep it and do the same on each side. A finger leaves a point
 * every few milliseconds, most of them on a line between their neighbors.
 */
export function simplify(points: number[], tolerance = 2.5): number[] {
  const count = points.length / 2
  if (count <= 2) return points
  const keep = new Set([0, count - 1])
  const stack: [number, number][] = [[0, count - 1]]
  while (stack.length > 0) {
    const [from, to] = stack.pop()!
    const [ax, ay, bx, by] = [points[from * 2], points[from * 2 + 1], points[to * 2], points[to * 2 + 1]]
    const length = Math.hypot(bx - ax, by - ay)
    let [furthest, distance] = [-1, tolerance]
    for (let i = from + 1; i < to; i++) {
      const [x, y] = [points[i * 2], points[i * 2 + 1]]
      // A line that ends where it began has no direction: measure from the point itself.
      const d = length === 0 ? Math.hypot(x - ax, y - ay) : Math.abs((bx - ax) * (ay - y) - (ax - x) * (by - ay)) / length
      if (d > distance) [furthest, distance] = [i, d]
    }
    if (furthest < 0) continue
    keep.add(furthest)
    stack.push([from, furthest], [furthest, to])
  }
  return [...keep].sort((a, b) => a - b).flatMap((i) => [points[i * 2], points[i * 2 + 1]])
}
