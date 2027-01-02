import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import { api } from '../lib/api'
import type { ParlorPlayerScreen, VoteView } from '../lib/types'
import { listNames } from './cardText'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/** The server's WhatsNext.Hearts. */
const HEARTS = 3

/** What's next, on a phone (#196): hearts to give away, or what's on the programme. */
export function WhatsNextPhone({ player: { stage, hearts }, invoke }: { player: ParlorPlayerScreen; invoke: Invoke }) {
  const { vote, plan } = stage
  // Keyed on the vote: what somebody was about to pick in the last one is gone.
  if (vote) return vote.counted || hearts ? <Voted vote={vote} hearts={hearts} /> : <Vote key={vote.number} vote={vote} invoke={invoke} />
  const next = plan?.games.find((g) => g.winners === null)
  if (!next) return null
  return (
    <p className="rounded-xl border border-line bg-surface px-4 py-3" data-testid="next-planned">
      <span className="text-sm text-muted">Next on the programme: </span>
      {next.icon} {next.title}
    </p>
  )
}

function Vote({ vote, invoke }: { vote: VoteView; invoke: Invoke }) {
  const [liked, setLiked] = useState<string[]>([])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [about, setAbout] = useState<Record<string, string>>({})
  useEffect(() => {
    // Not everybody knows them all by name.
    api.parlorGames().then((all) => setAbout(Object.fromEntries(all.map((g) => [g.id, g.summary]))), () => {})
  }, [])
  const send = () => {
    setBusy(true)
    setError(null)
    invoke('ParlorHearts', vote.number, liked)
      .catch((e: Error) => setError(e.message))
      .finally(() => setBusy(false))
  }
  // What they liked may have gone from the list, when somebody left.
  const mine = liked.filter((id) => vote.games.some((g) => g.id === id))
  return (
    <section className="space-y-3" data-testid="vote-phone">
      <header>
        <h1 className="font-display text-3xl">What would you like to play?</h1>
        <p className="text-sm text-muted">Give up to {HEARTS} hearts. Nobody sees which ones are yours.</p>
      </header>
      <ul className="space-y-2">
        {vote.games.map((g) => {
          const on = mine.includes(g.id)
          const full = !on && mine.length === HEARTS
          return (
            <li key={g.id}>
              <label className={`flex min-h-14 cursor-pointer items-center gap-3 rounded-xl border px-4 py-2 has-focus-visible:outline-2 ${on ? 'border-accent bg-accent/10' : 'border-line bg-surface'} ${full ? 'opacity-50' : ''}`}>
                <input type="checkbox" className="sr-only" checked={on} disabled={full} onChange={() => setLiked(on ? mine.filter((id) => id !== g.id) : [...mine, g.id])} />
                <span className="min-w-0 flex-1">
                  <span className="font-display block text-lg leading-tight">
                    {g.icon} {g.title}
                  </span>
                  {about[g.id] && <span className="line-clamp-2 text-xs text-muted">{about[g.id]}</span>}
                </span>
                <span aria-hidden className="text-2xl">
                  {on ? '❤️' : '🤍'}
                </span>
              </label>
            </li>
          )
        })}
      </ul>
      <div className="sticky bottom-3">
        <Button className="w-full py-4 text-base shadow-lg" disabled={busy} onClick={send}>
          {mine.length === 0 ? "I don't mind" : `Give ${mine.length} ${mine.length === 1 ? 'heart' : 'hearts'}`}
        </Button>
      </div>
      <ErrorText>{error}</ErrorText>
    </section>
  )
}

function Voted({ vote, hearts }: { vote: VoteView; hearts: string[] | null }) {
  const winner = vote.games.find((g) => g.id === vote.winner)
  const left = vote.voters.filter((v) => !v.voted).map((v) => v.name)
  const mine = vote.games.filter((g) => hearts?.includes(g.id)).map((g) => g.title)
  return (
    <section className={`rounded-xl border px-4 py-3 ${vote.counted ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`} data-testid="voted" role="status">
      {vote.counted ? (
        <>
          <p className="text-sm text-muted">Up next</p>
          <p className="font-display text-2xl">
            {winner?.icon} {winner?.title}
          </p>
        </>
      ) : (
        <>
          <p className="font-display text-xl">{mine.length > 0 ? '❤️ Your hearts are in' : "👍 You don't mind"}</p>
          {mine.length > 0 && <p className="text-sm">{listNames(mine)}</p>}
          <p className="text-sm text-muted">{left.length > 0 ? `Waiting for ${listNames(left)}.` : 'The host counts them.'}</p>
        </>
      )}
    </section>
  )
}
