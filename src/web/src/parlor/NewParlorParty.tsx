import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router'
import { Button, ErrorText } from '../components/ui'
import { api } from '../lib/api'
import { PARLOR_MODES } from '../lib/partyOptions'
import type { ContentRating, ParlorGame, PartyMode } from '../lib/types'

const SHELVES: { id: ContentRating; title: string; body: string }[] = [
  { id: 'family', title: '🧸 Family', body: 'Silly and safe for all ages. Good for a mixed table too.' },
  { id: 'mature', title: '🍷 Adults', body: 'Cheekier prompts, for grown-ups who know each other well.' },
]

/**
 * Start an evening of parlor games (#156). There's little to choose here: which prompts, and how you're together. The
 * games themselves are picked on the TV, round by round, once everyone has joined.
 */
export function NewParlorParty({ locked = false }: { locked?: boolean }) {
  const navigate = useNavigate()
  const [games, setGames] = useState<ParlorGame[]>([])
  const [rating, setRating] = useState<ContentRating>('family')
  const [mode, setMode] = useState<PartyMode>('sharedScreen')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    api.parlorGames().then(setGames, (e: Error) => setError(e.message))
  }, [])

  const create = async () => {
    setBusy(true)
    setError(null)
    try {
      navigate(`/stage/${(await api.createParlorParty(rating, mode)).code}`)
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  const choice = <T extends string>(name: string, label: string, options: { id: T; title: string; body: string }[], value: T, set: (v: T) => void) => (
    <div className="grid gap-2 sm:grid-cols-2" role="radiogroup" aria-label={label}>
      {options.map((o) => (
        <label key={o.id} className={`cursor-pointer rounded-xl border p-3 ${value === o.id ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
          <input type="radio" name={name} className="sr-only" checked={value === o.id} onChange={() => set(o.id)} />
          <span className="font-semibold">{o.title}</span>
          <span className="mt-1 block text-xs text-muted">{o.body}</span>
        </label>
      ))}
    </div>
  )

  return (
    <div className="space-y-8">
      <section className="space-y-3">
        <h2 className="font-display text-xl">Quick games for the whole room</h2>
        <p className="text-sm text-muted">Everyone joins once with their phone. You pick the game on the TV, as many rounds as you like, and the scores add up all evening.</p>
        <ul className="grid gap-3">
          {games.map((g) => (
            <li key={g.id} className="rounded-xl border border-line bg-surface p-4">
              <p className="font-display text-lg">
                {g.icon} {g.title}
              </p>
              <p className="mt-1 text-sm text-muted">{g.summary}</p>
              <p className="mt-2 text-xs text-muted">
                {g.minPlayers} to {g.maxPlayers} players
              </p>
            </li>
          ))}
        </ul>
      </section>
      <section className="space-y-3">
        <h2 className="font-display text-xl">1. Who's playing?</h2>
        {choice('parlor-rating', "Who's playing?", SHELVES, rating, setRating)}
      </section>
      <section className="space-y-3">
        <h2 className="font-display text-xl">2. How will you play?</h2>
        {choice('parlor-mode', 'How will you play?', PARLOR_MODES, mode, setMode)}
      </section>
      <div>
        <Button onClick={create} disabled={busy || locked}>
          {busy ? 'Opening the doors…' : 'Start the evening and get the invite code'}
        </Button>
        <ErrorText>{error}</ErrorText>
      </div>
    </div>
  )
}
