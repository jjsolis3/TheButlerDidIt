import { useEffect, useMemo, useState } from 'react'
import { Button, ErrorText, Heading, inputClass } from '../components/ui'
import { GamesPicker } from '../components/GamesPicker'
import { describeAccess, EVERY_GAME, gamesIn } from '../lib/access'
import { api } from '../lib/api'
import { ago } from '../lib/numbers'
import type { AccessPlan, GameChoice, HostView } from '../lib/types'

const PLAN_FILTERS: { id: 'all' | AccessPlan; label: string }[] = [
  { id: 'all', label: 'Every plan' },
  { id: 'trial', label: 'Free trial' },
  { id: 'trialEnded', label: 'Trial ended' },
  { id: 'free', label: 'Free access' },
  { id: 'subscription', label: 'Subscription' },
  { id: 'pass', label: 'Party pass' },
  { id: 'none', label: 'No plan' },
]

/**
 * Admin → Hosts: the host accounts on this server. Without email set up, this is also how a host who forgot their
 * password gets back in: the admin makes a one-time link and sends it.
 */
export default function AdminHosts() {
  const [hosts, setHosts] = useState<HostView[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [links, setLinks] = useState<Record<string, string>>({})
  const [search, setSearch] = useState('')
  const [plan, setPlan] = useState<'all' | AccessPlan>('all')
  // Whose games are being chosen, and which (#189).
  const [choosing, setChoosing] = useState<{ id: string; games: GameChoice } | null>(null)

  useEffect(() => {
    let cancelled = false
    api.admin.hosts().then(
      (h) => !cancelled && setHosts(h),
      (e: Error) => !cancelled && setError(e.message),
    )
    return () => {
      cancelled = true
    }
  }, [])

  const shown = useMemo(() => {
    const q = search.trim().toLowerCase()
    return (hosts ?? []).filter(
      (h) => (plan === 'all' || h.access.plan === plan) && (!q || h.displayName.toLowerCase().includes(q) || h.email.toLowerCase().includes(q)),
    )
  }, [hosts, search, plan])

  // Free access (#100): these games for good, or none (null). Taking it away leaves any trial or pass still running.
  const changeAccess = async (host: HostView, freeGames: GameChoice | null) => {
    setError(null)
    try {
      const access = freeGames ? await api.admin.giveFreeAccess(host.id, freeGames) : await api.admin.removeFreeAccess(host.id)
      setHosts((all) => all?.map((h) => (h.id === host.id ? { ...h, access, freeGames } : h)) ?? null)
      setChoosing(null)
    } catch (e) {
      setError((e as Error).message)
    }
  }

  const makeLink = async (id: string) => {
    setError(null)
    try {
      const { link } = await api.admin.resetLink(id)
      setLinks((l) => ({ ...l, [id]: link }))
      await navigator.clipboard?.writeText(link).catch(() => {})
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return (
    <div className="space-y-4">
      <div>
        <Heading>Hosts</Heading>
        <p className="mt-1 max-w-2xl text-sm text-muted">
          Everyone with a host account on this server. If someone forgets their password and email isn't set up, make them a reset link and send it to
          them. It works once, for 3 hours.
        </p>
      </div>
      <ErrorText>{error}</ErrorText>

      {hosts && (
        <div className="grid gap-3 sm:grid-cols-[1fr_14rem]">
          <input className={inputClass} type="search" placeholder="Find a host by name or email" aria-label="Find a host" value={search} onChange={(e) => setSearch(e.target.value)} />
          <select className={inputClass} aria-label="Plan" value={plan} onChange={(e) => setPlan(e.target.value as 'all' | AccessPlan)}>
            {PLAN_FILTERS.map((p) => (
              <option key={p.id} value={p.id}>
                {p.label}
              </option>
            ))}
          </select>
        </div>
      )}
      {hosts && (
        <p className="text-sm text-muted" role="status">
          {shown.length === hosts.length ? `${hosts.length} host${hosts.length === 1 ? '' : 's'}` : `${shown.length} of ${hosts.length} hosts`}
        </p>
      )}
      {hosts && (
        <div className="space-y-3">
          {shown.map((h) => (
            <div key={h.id} className="rounded-xl border border-line bg-surface p-4">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="min-w-0">
                  <p className="font-semibold">
                    {h.displayName} {h.isAdmin && <span className="text-xs text-accent">· admin</span>}
                  </p>
                  <p className="truncate text-sm text-muted">
                    {h.email} · {h.emailConfirmed ? 'email confirmed' : 'email not confirmed'}
                    {h.lockedOut && ' · locked out after too many wrong passwords'}
                  </p>
                  <p className="text-sm text-muted">
                    {h.joined ? `Joined ${ago(h.joined)}` : 'Joined before dates were kept'} · {h.parties} part{h.parties === 1 ? 'y' : 'ies'}
                    {h.lastParty && `, the last ${ago(h.lastParty)}`}
                  </p>
                  <p className="text-sm">
                    <span className="text-accent">{describeAccess(h.access).title}</span>{' '}
                    <span className="text-muted">· {describeAccess(h.access).detail}</span>
                  </p>
                  {!h.isAdmin && <p className="text-sm text-muted">Can host: {gamesIn(h.access) || 'nothing new'}</p>}
                </div>
                <div className="flex flex-wrap gap-2">
                  {h.freeGames && (
                    <Button variant="quiet" onClick={() => changeAccess(h, null)}>
                      Remove free access
                    </Button>
                  )}
                  {!h.isAdmin && (
                    <Button variant="ghost" aria-expanded={choosing?.id === h.id} onClick={() => setChoosing(choosing?.id === h.id ? null : { id: h.id, games: h.freeGames ?? EVERY_GAME })}>
                      {h.freeGames ? 'Change their games' : 'Give free access'}
                    </Button>
                  )}
                  <Button variant="ghost" onClick={() => makeLink(h.id)}>
                    Make a reset link
                  </Button>
                </div>
              </div>
              {choosing?.id === h.id && (
                <div className="mt-3 space-y-3 rounded-lg border border-line bg-bg/50 p-3">
                  <GamesPicker label={`${h.displayName} may host, free and for good`} value={choosing.games} onChange={(games) => setChoosing({ id: h.id, games })} />
                  <p className="text-xs text-muted">
                    What you leave out is locked for them from now on, also if they're still in their free trial. Parties they've already made keep going, and
                    anything they pay for themselves stays.
                  </p>
                  <Button disabled={gamesIn(choosing.games) === ''} onClick={() => changeAccess(h, choosing.games)}>
                    Save
                  </Button>
                </div>
              )}
              {links[h.id] && (
                <div className="mt-3 space-y-1">
                  <p className="text-xs text-muted">Copied to your clipboard. Send it only to {h.displayName}: it lets them set a new password.</p>
                  <input readOnly value={links[h.id]} aria-label={`Reset link for ${h.displayName}`} onFocus={(e) => e.target.select()}
                    className="w-full rounded-lg border border-line bg-bg px-3 py-2 font-mono text-xs" />
                </div>
              )}
            </div>
          ))}
        </div>
      )}
    </div>
  )
}
