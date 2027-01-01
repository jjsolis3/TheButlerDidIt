import type { SeasonView } from '../lib/types'

/** As many as fit beside the evening's own scores. The rest are on the host's page. */
const ROWS = 8

/** The season's standings (#167): everyone's points over all its evenings, and what tonight added to them. */
export function SeasonTable({ season, me, large = false }: { season: SeasonView; me?: string; large?: boolean }) {
  // Everyone ahead of you, and one: equal points share a place.
  const rows = season.players.map((p) => ({ ...p, place: 1 + season.players.filter((x) => x.points > p.points).length }))
  const shown = rows.slice(0, ROWS)
  // Your own place is the one you look for, wherever it is.
  const mine = rows.slice(ROWS).find((p) => p.name === me)
  return (
    <section data-testid="season">
      <h2 className={`font-display mb-3 ${large ? 'text-3xl' : 'text-xl'}`}>
        📅 {season.title} <span className="text-muted">· season {season.number}</span>
      </h2>
      {rows.length === 0 && <p className="text-sm text-muted">Everyone starts from nothing. Tonight's scores are the first.</p>}
      <ol className={`divide-y divide-line rounded-xl border border-line bg-surface px-4 ${large ? 'text-xl' : 'text-sm'} ${rows.length === 0 ? 'hidden' : ''}`}>
        {[...shown, ...(mine ? [mine] : [])].map((p) => (
          <li key={p.name} className="flex items-baseline gap-3 py-2">
            <span className="w-6 shrink-0 text-right text-muted tabular-nums">{p.place}</span>
            <span className={`min-w-0 flex-1 truncate ${p.tonight === null ? 'text-muted' : ''}`}>
              {p.name}
              {p.name === me && <span className="text-muted"> (you)</span>}
            </span>
            {p.tonight !== null && p.tonight > 0 && <span className="text-sm text-accent tabular-nums">+{p.tonight}</span>}
            <span className="font-display tabular-nums">{p.points}</span>
          </li>
        ))}
      </ol>
      {rows.length > shown.length && <p className="mt-2 text-sm text-muted">{rows.length} players in all.</p>}
    </section>
  )
}
