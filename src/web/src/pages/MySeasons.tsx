import { useCallback, useEffect, useState } from 'react'
import { useNavigate } from 'react-router'
import { Button, ErrorText, Eyebrow, Heading, inputClass, Shell } from '../components/ui'
import { api } from '../lib/api'
import { PARLOR_PALETTE, usePalette } from '../lib/theme'
import type { ParlorSeason } from '../lib/types'
import { useMe } from '../lib/useMe'

type Act = (action: () => Promise<unknown>) => Promise<void>

/** Capitals and extra spaces don't make someone else: the same rule as Season.Key on the server. */
const sameName = (a: string, b: string) => a.trim().replace(/\s+/g, ' ').toLowerCase() === b.trim().replace(/\s+/g, ' ').toLowerCase()

const count = (n: number, one: string, many = `${one}s`) => `${n} ${n === 1 ? one : many}`

/**
 * My seasons (/parlor/seasons, #167): the groups a host plays parlor games with again and again, and who's ahead in
 * each. Guests have no account, so they're known by name, and this is where the host puts a name right.
 */
export default function MySeasons() {
  const { me } = useMe()
  const navigate = useNavigate()
  usePalette(PARLOR_PALETTE)
  const [seasons, setSeasons] = useState<ParlorSeason[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const reload = useCallback(() => api.parlorSeasons().then(setSeasons, (e: Error) => setError(e.message)), [])

  useEffect(() => {
    if (me === null) navigate(`/login?next=${encodeURIComponent('/parlor/seasons')}`)
    if (me) void reload()
  }, [me, navigate, reload])

  // Every action reloads the list afterwards, so what's shown is always what the server has.
  const act: Act = async (action) => {
    setError(null)
    try {
      await action()
      await reload()
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <Shell>
      <Eyebrow>Parlor games</Eyebrow>
      <Heading className="mt-2 mb-2">My seasons</Heading>
      <p className="mb-6 text-muted">
        For a group that meets again: everyone's points add up from one evening to the next, and their records are kept. Pick the group on the TV, before, between or after the games.
      </p>
      <ErrorText>{error}</ErrorText>
      {!seasons && !error && <p className="text-muted">Adding it all up…</p>}
      {seasons && (
        <div className="space-y-6">
          {seasons.map((s) => (
            <Group key={s.id} season={s} act={act} />
          ))}
          <section className="rounded-xl border border-line bg-surface p-4">
            <h2 className="font-display mb-3 text-xl">{seasons.length === 0 ? 'Your first group' : 'Another group'}</h2>
            <NameForm label="What you call the group" placeholder="Friday crew" button="Add it" onSave={(title) => void act(() => api.createParlorSeason(title))} />
          </section>
        </div>
      )}
    </Shell>
  )
}

function Group({ season: s, act }: { season: ParlorSeason; act: Act }) {
  const [renaming, setRenaming] = useState(false)
  return (
    <section className="rounded-xl border border-line bg-surface p-4" aria-label={s.title}>
      {renaming ? (
        <NameForm
          label="What you call the group"
          start={s.title}
          button="Save"
          onCancel={() => setRenaming(false)}
          onSave={(title) => {
            setRenaming(false)
            void act(() => api.renameParlorSeason(s.id, title))
          }}
        />
      ) : (
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h2 className="font-display text-2xl break-words">{s.title}</h2>
          <p className="text-sm text-muted">
            Season {s.number} · {s.evenings === 0 ? 'no evenings yet' : count(s.evenings, 'evening')}
          </p>
        </div>
      )}

      {s.players.length > 0 && (
        <ol className="mt-4 divide-y divide-line" aria-label={`${s.title}: the standings`}>
          {s.players.map((p) => (
            <Player key={p.name} season={s} player={p} act={act} />
          ))}
        </ol>
      )}

      {s.records.length > 0 && (
        <details className="group mt-4 border-t border-line pt-2">
          <summary className="flex min-h-11 cursor-pointer items-center gap-1 text-sm font-semibold text-accent">
            📜 {count(s.records.length, 'record')}
            <span aria-hidden="true" className="transition group-open:rotate-180">
              ▾
            </span>
          </summary>
          <ul className="grid gap-x-6 sm:grid-cols-2" aria-label={`${s.title}: the records`}>
            {s.records.map((r) => (
              <li key={r.title} className="flex gap-3 py-2 text-sm">
                <span aria-hidden="true" className="text-xl">
                  {r.icon}
                </span>
                <span className="min-w-0">
                  <span className="block text-muted">{r.title}</span>
                  <span className="break-words">
                    <strong className="text-accent">{r.value}</strong> · {r.who.join(', ')}
                  </span>
                  {r.on && <span className="block text-xs text-muted">{new Date(r.on).toLocaleDateString(undefined, { day: 'numeric', month: 'long', year: 'numeric' })}</span>}
                </span>
              </li>
            ))}
          </ul>
        </details>
      )}

      {s.past.length > 0 && (
        <ul className="mt-4 space-y-1 border-t border-line pt-3 text-sm text-muted" aria-label={`${s.title}: earlier seasons`}>
          {s.past.map((p) => (
            <li key={p.number}>
              Season {p.number}: {p.winners.length > 0 ? <span className="text-ink">👑 {p.winners.join(', ')}</span> : 'nobody scored'}
              {p.winners.length > 0 && ` with ${count(p.points, 'point')}`} · {count(p.evenings, 'evening')}
            </li>
          ))}
        </ul>
      )}

      <div className="mt-4 flex flex-wrap gap-2">
        {s.evenings > 0 && (
          <Button variant="ghost" onClick={() => confirm(`Start season ${s.number + 1} of ${s.title}? Everyone begins at nothing again. Who won this one stays here.`) && void act(() => api.nextParlorSeason(s.id))}>
            Start season {s.number + 1}
          </Button>
        )}
        {!renaming && (
          <Button variant="quiet" onClick={() => setRenaming(true)} aria-label={`Rename ${s.title}`}>
            Rename
          </Button>
        )}
        <Button variant="quiet" aria-label={`Delete ${s.title}`} onClick={() => confirm(`Delete ${s.title} and all its standings? This can't be undone.`) && void act(() => api.deleteParlorSeason(s.id))}>
          Delete
        </Button>
      </div>
    </section>
  )
}

function Player({ season, player: p, act }: { season: ParlorSeason; player: ParlorSeason['players'][number]; act: Act }) {
  const [renaming, setRenaming] = useState(false)
  const place = 1 + season.players.filter((x) => x.points > p.points).length

  const rename = (name: string) => {
    const other = season.players.find((x) => x !== p && sameName(x.name, name))
    if (other && !confirm(`${other.name} is in this group already. Are ${p.name} and ${other.name} the same person? Their points go together, and that can't be undone.`)) return
    setRenaming(false)
    void act(() => api.renameSeasonPlayer(season.id, p.name, name))
  }

  if (renaming)
    return (
      <li className="py-3">
        <NameForm label={`A new name for ${p.name}`} start={p.name} button="Save" onCancel={() => setRenaming(false)} onSave={rename} />
        <p className="mt-2 text-sm text-muted">If you give them the name of someone else here, the two become one.</p>
      </li>
    )
  return (
    <li className="flex flex-wrap items-center gap-x-3 gap-y-1 py-2">
      <span className="w-6 shrink-0 text-right text-muted tabular-nums">{place}</span>
      <span className="min-w-0 flex-1">
        <span className="block truncate font-semibold">
          {place === 1 && p.points > 0 ? '👑 ' : ''}
          {p.name}
        </span>
        <span className="block text-xs text-muted">
          {count(p.evenings, 'evening')}
          {p.wins > 0 && ` · won ${p.wins}`}
        </span>
      </span>
      <span className="font-display tabular-nums">{count(p.points, 'point')}</span>
      <span className="flex">
        <button className="min-h-11 px-2 text-sm text-muted underline hover:text-ink" onClick={() => setRenaming(true)} aria-label={`Rename ${p.name}`}>
          Rename
        </button>
        <button
          className="min-h-11 px-2 text-sm text-muted underline hover:text-ink"
          aria-label={`Take out ${p.name}`}
          onClick={() => confirm(`Take ${p.name} out of ${season.title}, with their points from every season? This can't be undone.`) && void act(() => api.removeSeasonPlayer(season.id, p.name))}
        >
          Take out
        </button>
      </span>
    </li>
  )
}

function NameForm({ label, button, start = '', placeholder, onSave, onCancel }: { label: string; button: string; start?: string; placeholder?: string; onSave: (name: string) => void; onCancel?: () => void }) {
  const [name, setName] = useState(start)
  return (
    <form
      className="flex flex-wrap items-center gap-2"
      onSubmit={(e) => {
        e.preventDefault()
        onSave(name.trim())
        if (!onCancel) setName('')
      }}
    >
      <input className={`${inputClass} max-w-xs`} aria-label={label} placeholder={placeholder} value={name} maxLength={40} onChange={(e) => setName(e.target.value)} />
      <Button type="submit" disabled={name.trim() === ''}>
        {button}
      </Button>
      {onCancel && (
        <Button type="button" variant="quiet" onClick={onCancel}>
          Cancel
        </Button>
      )}
    </form>
  )
}
