import { useState } from 'react'
import { ErrorText } from '../components/ui'
import { api } from '../lib/api'
import type { KeepsakeView } from '../lib/types'
import { KeepsakeCard } from './KeepsakeCard'

/** The host's choice of what's on the recap (#167), one drawing or answer at a time. Saved as they're switched. */
export function Keepsakes({ code, all }: { code: string; all: KeepsakeView[] }) {
  const [shown, setShown] = useState(() => new Set(all.filter((k) => k.shown).map((k) => k.id)))
  const [error, setError] = useState<string | null>(null)
  if (all.length === 0) return <p className="text-sm text-muted">No drawings or answers tonight: this page is the scores and the best moments.</p>

  const put = (id: number, on: boolean) =>
    setShown((before) => {
      const next = new Set(before)
      if (on) next.add(id)
      else next.delete(id)
      return next
    })
  const flip = (id: number, on: boolean) => {
    setError(null)
    put(id, on)
    // If it couldn't be saved, the switch goes back to what the page really shows.
    api.showKeepsake(code, id, on).catch((e: Error) => {
      put(id, !on)
      setError(e.message)
    })
  }

  return (
    <div>
      <h3 className="font-semibold">
        On the page: {shown.size} of {all.length}
      </h3>
      <ul className="mt-3 grid gap-3 sm:grid-cols-2" aria-label="Drawings and answers">
        {all.map((k) => (
          <li key={k.id} className={`flex flex-col rounded-xl border p-3 transition ${shown.has(k.id) ? 'border-accent bg-accent/10' : 'border-line'}`}>
            <div className={`flex-1 ${shown.has(k.id) ? '' : 'opacity-50'}`}>
              <KeepsakeCard keepsake={k} />
            </div>
            <label className="mt-3 flex min-h-11 cursor-pointer items-center gap-2 text-sm">
              <input type="checkbox" checked={shown.has(k.id)} onChange={(e) => flip(k.id, e.target.checked)} aria-label={`On the page: ${k.title} (${k.by})`} />
              On the page
            </label>
          </li>
        ))}
      </ul>
      <ErrorText>{error}</ErrorText>
    </div>
  )
}
