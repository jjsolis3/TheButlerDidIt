import { useEffect, useRef, useState } from 'react'
import { Stars } from '../components/Stars'
import { ErrorText } from '../components/ui'
import { api } from '../lib/api'
import type { RatedGame } from '../lib/types'

/**
 * "What did you think?" on a guest's phone when the evening is over (#194): stars for each game they played. A tap is
 * the whole answer, so it's sent at once, and tapping another star changes it.
 */
export function RateGames({ token }: { token: string }) {
  const [games, setGames] = useState<RatedGame[]>([])
  const [error, setError] = useState<string | null>(null)
  const sending = useRef<Promise<unknown>>(Promise.resolve())

  useEffect(() => {
    // The card is a nicety: if it can't load, the phone carries on without it.
    api.parlorFeedback(token).then((v) => setGames(v.open ? v.games : []), () => setGames([]))
  }, [token])

  if (games.length === 0) return null

  const rate = async (id: string, rating: number) => {
    const before = games.find((g) => g.id === id)?.rating ?? null
    // Only this game's stars, whatever else has been tapped since: two quick taps must not undo each other.
    const show = (stars: number | null) => setGames((all) => all.map((g) => (g.id === id ? { ...g, rating: stars } : g)))
    setError(null)
    show(rating)
    // One after the other: sent together, an earlier tap could arrive last and be the one that's kept.
    const answer = sending.current.then(() => api.rateParlorGame(token, id, rating))
    sending.current = answer.catch(() => undefined)
    try {
      await answer
    } catch (e) {
      show(before)
      setError((e as Error).message)
    }
  }

  const rated = games.filter((g) => g.rating !== null).length
  return (
    <section className="space-y-3 rounded-xl border border-line bg-surface p-4" data-testid="rate-games" aria-labelledby="rate-games-title">
      <div>
        <h2 id="rate-games-title" className="font-display text-xl">
          {rated === games.length ? 'Thanks for rating!' : games.length === 1 ? 'How was it?' : 'How were tonight’s games?'}
        </h2>
        <p className="text-xs text-muted">Anonymous. It shows us which games to make better.</p>
      </div>
      <ul className="divide-y divide-line">
        {games.map((g) => (
          <li key={g.id} className="flex flex-wrap items-center justify-between gap-x-4 py-1">
            <span className="text-sm">
              <span aria-hidden>{g.icon} </span>
              {g.title}
            </span>
            <Stars label={`Stars for ${g.title}`} value={g.rating ?? 0} onChange={(stars) => void rate(g.id, stars)} size="text-2xl" />
          </li>
        ))}
      </ul>
      <ErrorText>{error}</ErrorText>
    </section>
  )
}
