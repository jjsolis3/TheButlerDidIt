import { useEffect, useState } from 'react'
import { Button, ErrorText, inputClass } from '../components/ui'
import { api } from '../lib/api'
import type { ParlorSeason, ParlorStageView } from '../lib/types'
import type { Act } from './RemovePlayer'

/** The menu's two choices that aren't one of the host's groups. */
const NONE = 'none'
const NEW = 'new'

/**
 * Which group's season tonight counts for (#167). In the lobby, between rounds and when it's all over: people often
 * think of keeping score only once they've had a good evening.
 */
export function SeasonChoice({ stage, act }: { stage: ParlorStageView; act: NonNullable<Act> }) {
  const [seasons, setSeasons] = useState<ParlorSeason[]>([])
  const [naming, setNaming] = useState(false)
  const [title, setTitle] = useState('')
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    api.parlorSeasons().then(setSeasons, () => {})
  }, [])

  const pick = (value: string) => {
    setNaming(value === NEW)
    if (value !== NEW) act('ParlorUseSeason', value === NONE ? null : value)
  }
  const create = () => {
    setError(null)
    api.createParlorSeason(title).then(
      (made) => {
        setSeasons((all) => [...all, made])
        setNaming(false)
        setTitle('')
        act('ParlorUseSeason', made.id)
      },
      (e: Error) => setError(e.message),
    )
  }

  return (
    <div className="space-y-3">
      <label className="flex flex-wrap items-center gap-3">
        <span className="text-sm font-semibold">📅 Season</span>
        <select className={`${inputClass} max-w-sm`} value={naming ? NEW : (stage.season?.id ?? NONE)} onChange={(e) => pick(e.target.value)}>
          <option value={NONE}>Just {stage.phase === 'finished' ? 'this' : 'tonight'}</option>
          {seasons.map((s) => (
            <option key={s.id} value={s.id}>
              {s.title} (season {s.number})
            </option>
          ))}
          <option value={NEW}>A new group…</option>
        </select>
      </label>
      {naming && (
        <form
          className="flex flex-wrap items-center gap-3"
          onSubmit={(e) => {
            e.preventDefault()
            create()
          }}
        >
          <input
            className={`${inputClass} max-w-sm`}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            maxLength={40}
            aria-label="What you call this group"
            placeholder="What you call this group: Friday crew"
          />
          <Button type="submit" disabled={title.trim() === ''}>
            Keep score
          </Button>
        </form>
      )}
      {naming && <p className="text-sm text-muted">Everyone's points add up from one evening to the next. They're known by their name, so join with the same one each time.</p>}
      <ErrorText>{error}</ErrorText>
    </div>
  )
}
