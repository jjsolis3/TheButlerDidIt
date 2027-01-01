/** "Ana gets the most tips!", for the top of a round's table. */
export function mostOf(rows: { name: string; count: number }[], what: string, nobody: string) {
  const most = Math.max(0, ...rows.map((r) => r.count))
  const best = rows.filter((r) => r.count === most)
  return most === 0 ? nobody : best.length > 1 ? 'A draw!' : `${best[0].name} gets the most ${what}!`
}
