import { useCallback, useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { buttonClass } from '../components/buttonClass'
import { Button, ErrorText, Eyebrow, Heading, Shell } from '../components/ui'
import { api } from '../lib/api'
import { PARLOR_PALETTE, usePalette } from '../lib/theme'
import type { ParlorShelf } from '../lib/types'
import { useMe } from '../lib/useMe'
import { deckContents } from '../parlor/deckText'
import { WriteDeck } from '../parlor/WriteDeck'

/**
 * My decks (/parlor/decks, #164): the host's own cards for the parlor games, written by the AI or by hand, and how many
 * of ours their parties have already had.
 */
export default function MyDecks() {
  const { me } = useMe()
  const navigate = useNavigate()
  usePalette(PARLOR_PALETTE)
  const [shelf, setShelf] = useState<ParlorShelf | null>(null)
  const [canWrite, setCanWrite] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const reload = useCallback(() => api.parlorDecks().then(setShelf, (e: Error) => setError(e.message)), [])

  useEffect(() => {
    if (me === null) navigate(`/login?next=${encodeURIComponent('/parlor/decks')}`)
    if (!me) return
    void reload()
    api.aiStatus().then((ai) => setCanWrite(ai.storyteller), () => {})
  }, [me, navigate, reload])

  // Every action reloads the list afterwards, so what's shown is always what the server has.
  const act = async (action: () => Promise<unknown>) => {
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
      <Eyebrow>Your library</Eyebrow>
      <Heading className="mt-2 mb-2">My decks</Heading>
      <p className="mb-6 text-muted">
        Cards of your own for the parlor games. They're dealt first, and ours carry on when they run out. If you're playing too, don't peek: it's more fun.
      </p>
      <ErrorText>{error}</ErrorText>
      {!shelf && !error && <p className="text-muted">Shuffling…</p>}
      {shelf && (
        <div className="space-y-8">
          {canWrite && <WriteDeck startWith="family" onReady={reload} next="It's first on your list." />}
          <section className="space-y-3">
            {shelf.decks.length === 0 && <p className="text-muted">None yet. {canWrite ? 'Have one written above, or write' : 'Write'} your own: a few cards are enough.</p>}
            <ul className="space-y-3" aria-label="Your decks">
              {shelf.decks.map((d) => (
                <li key={d.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line bg-surface p-4">
                  <div className="min-w-0">
                    <p className="font-display text-xl break-words">{d.title}</p>
                    <p className="text-sm text-muted">
                      {d.rating === 'family' ? 'Family' : 'Adults'} · {deckContents(d.cards)}
                    </p>
                  </div>
                  <div className="flex flex-wrap gap-2">
                    <Link to={`/host/new?game=parlor&deck=${d.id}`} className={buttonClass('ghost')}>
                      Play it
                    </Link>
                    <Link to={`/parlor/decks/${d.id}`} className={buttonClass('ghost')}>
                      Read or edit
                    </Link>
                    <Button variant="quiet" aria-label={`Delete ${d.title}`} onClick={() => confirm(`Delete “${d.title}”?`) && void act(() => api.deleteParlorDeck(d.id))}>
                      Delete
                    </Button>
                  </div>
                </li>
              ))}
            </ul>
            <Link to="/parlor/decks/new" className={buttonClass('ghost')}>
              ✏️ Write one myself
            </Link>
          </section>
          <section className="rounded-xl border border-line bg-surface p-4">
            <h2 className="font-display text-xl">The cards that come with the games</h2>
            <p className="mt-1 text-sm text-muted" data-testid="cards-seen">
              {shelf.seen === 0
                ? `Your parties haven't had any of the ${shelf.inAll} yet.`
                : `Your parties have had ${shelf.seen} of ${shelf.inAll}. Each new evening starts with the ones you haven't had.`}
            </p>
            {shelf.seen > 0 && (
              <Button variant="ghost" className="mt-3" onClick={() => void act(api.dealAllAgain)}>
                New group? Deal them all again
              </Button>
            )}
          </section>
        </div>
      )}
    </Shell>
  )
}
