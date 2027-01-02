import type { CloseView } from '../lib/types'
import { Portrait } from './Portrait'

/**
 * "How close were we?" (#184): whom each guest suspected when each act ended, and whom they accused in the end. A table
 * of faces rather than a chart, because every cell is a person. Where somebody had the killer, a ring and a tick say so:
 * never colour alone. Shown on the TV at the end of the reveal, and on the recap page.
 */
export function CloseTable({
  close,
  cast,
  killerId,
  compact = false,
}: {
  close: CloseView
  cast: { characterId: string; name: string; portrait: string | null }[]
  killerId: string | null
  compact?: boolean
}) {
  // Saying whom you suspect is optional. At a table where nobody did, there's only the end of the story to show.
  const acts = close.rows.some((r) => r.suspects.some(Boolean)) ? close.acts : 0
  const face = (id: string | null) => {
    const c = cast.find((x) => x.characterId === id)
    if (!c) return <span className="text-muted">Nobody</span>
    const right = c.characterId === killerId
    return (
      <span className={`inline-flex items-center gap-2 rounded-lg ${right ? 'font-semibold text-accent ring-2 ring-accent' : ''} ${compact ? 'px-1.5 py-0.5' : 'px-2 py-1'}`}>
        <Portrait id={c.characterId} name="" src={c.portrait} size={compact ? 20 : 28} />
        <span>
          {c.name}
          {right && (
            <>
              {' ✓'}
              <span className="sr-only"> (the killer)</span>
            </>
          )}
        </span>
      </span>
    )
  }
  const pad = compact ? 'py-1 pr-3' : 'py-2 pr-4'
  return (
    <div className="overflow-x-auto">
      <table className={`w-full text-left ${compact && acts > 0 ? 'text-xs' : 'text-sm'}`}>
        <thead>
          <tr className="text-xs tracking-wider text-muted uppercase">
            <th className={`${pad} font-normal`}>Guest</th>
            {Array.from({ length: acts }, (_, i) => (
              <th key={i} className={`${pad} font-normal`}>
                After act {i + 1}
              </th>
            ))}
            <th className={`${pad} font-normal`}>Accused</th>
          </tr>
        </thead>
        <tbody>
          {close.rows.map((row) => (
            <tr key={row.playerName} className="border-t border-line/60">
              <th scope="row" className={`${pad} font-semibold whitespace-nowrap`}>
                {row.playerName}
                {row.isKiller && <span className="block text-xs font-normal text-red-200">the killer</span>}
              </th>
              {[...row.suspects.slice(0, acts), row.accused].map((id, i) => (
                <td key={i} className={pad}>
                  {face(id)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
