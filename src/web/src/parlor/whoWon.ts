/** The evening in one line: whoever has the most points, or nobody in particular when nobody has any. */
export function whoWon(players: { name: string; score: number }[]) {
  const best = Math.max(0, ...players.map((p) => p.score))
  const names = players.filter((p) => p.score === best).map((p) => p.name)
  if (best === 0 || names.length === 0) return 'What an evening!'
  return names.length === 1 ? `${names[0]} wins!` : `${names.slice(0, -1).join(', ')} and ${names.at(-1)} win!`
}
