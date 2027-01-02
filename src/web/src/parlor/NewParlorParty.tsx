import { useCallback, useEffect, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { SaveDefaults } from '../components/SaveDefaults'
import { Button, ErrorText } from '../components/ui'
import { api } from '../lib/api'
import { PARLOR_MODES } from '../lib/partyOptions'
import type { AiStatus, ContentRating, GenerationJob, ParlorGame, ParlorShelf, PartyMode } from '../lib/types'
import { deckContents } from './deckText'
import { WriteDeck } from './WriteDeck'

const SHELVES: { id: ContentRating; title: string; body: string }[] = [
  { id: 'family', title: '🧸 Family', body: 'Silly and safe for all ages. Good for a mixed table too.' },
  { id: 'mature', title: '🍷 Adults', body: 'Cheekier prompts, for grown-ups who know each other well.' },
]

/** Playing with the cards that come with the games, rather than a deck of the host's own. */
const OURS = 'ours'

/**
 * Start an evening of parlor games (#156). There's little to choose here: who's playing, which cards (#164), and how
 * you're together. The games themselves are picked on the TV, round by round, once everyone has joined.
 */
export function NewParlorParty({ locked = false }: { locked?: boolean }) {
  const navigate = useNavigate()
  const [games, setGames] = useState<ParlorGame[]>([])
  // The host's usual settings (#194) are where the page starts. What they pick here is kept apart from them, so settings
  // that arrive late never undo a choice.
  const [usual, setUsual] = useState<{ mode: PartyMode; shelf: ContentRating; useAi: boolean }>({ mode: 'sharedScreen', shelf: 'family', useAi: true })
  const [picked, setPicked] = useState<Partial<typeof usual>>({})
  const { mode, shelf: rating, useAi } = { ...usual, ...picked }
  const choose = (choice: typeof picked) => setPicked((p) => ({ ...p, ...choice }))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    api.parlorGames().then(setGames, (e: Error) => setError(e.message))
    api.account.preferences().then((p) => setUsual(p.parlor), () => {}) // none saved, or offline: the page's own defaults
  }, [])

  // The host's own decks. "Play it" on My decks comes here with ?deck=.
  const [params] = useSearchParams()
  const askedDeck = params.get('deck')
  const [shelf, setShelf] = useState<ParlorShelf | null>(null)
  const [deckId, setDeckId] = useState<string>(OURS)
  const [ai, setAi] = useState<AiStatus | null>(null)
  /** Loads the shelf and, if it has this deck, picks it, with Adults for an adult one. */
  const pick = useCallback(async (id: string | null) => {
    const now = await api.parlorDecks()
    setShelf(now)
    const deck = now.decks.find((d) => d.id === id)
    if (!deck) return
    setDeckId(deck.id)
    if (deck.rating === 'mature') setPicked((p) => ({ ...p, shelf: 'mature' }))
  }, [])
  useEffect(() => {
    // pick() only sets state after awaiting the network; the rule can't see into it.
    // oxlint-disable-next-line react/set-state-in-effect
    pick(askedDeck).catch(() => {}) // signed out: the page is on its way to the sign-in
    api.aiStatus().then(setAi, () => {})
  }, [pick, askedDeck])
  const onWritten = (job: GenerationJob) => pick(job.scenarioId)

  // An adult deck isn't offered at a Family party, and isn't kept from before either.
  const decks = (shelf?.decks ?? []).filter((d) => rating === 'mature' || d.rating === 'family')
  const deck = decks.some((d) => d.id === deckId) ? deckId : OURS

  const create = async () => {
    setBusy(true)
    setError(null)
    try {
      navigate(`/stage/${(await api.createParlorParty(rating, mode, deck === OURS ? null : deck, useAi)).code}`)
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
        {/* Folded up, since there's nothing to choose here: whoever wants to know how one plays opens it. */}
        <ul className="grid items-start gap-2 sm:grid-cols-2">
          {games.map((g) => (
            <li key={g.id}>
              <details className="rounded-xl border border-line bg-surface px-4 py-3">
                <summary className="font-display min-h-7 cursor-pointer text-lg">
                  {g.icon} {g.title}
                  {g.adultsOnly && <span aria-label="Adults parties only"> 🍷</span>}
                </summary>
                <p className="mt-2 text-sm text-muted">{g.summary}</p>
                <p className="mt-2 text-xs text-muted">
                  {g.minPlayers} to {g.maxPlayers} players
                  {g.adultsOnly && ' · 🍷 Adults parties only'}
                </p>
              </details>
            </li>
          ))}
        </ul>
      </section>
      <section className="space-y-3">
        <h2 className="font-display text-xl">1. Who's playing?</h2>
        {choice('parlor-rating', "Who's playing?", SHELVES, rating, (shelf) => choose({ shelf }))}
      </section>
      <section className="space-y-3">
        <h2 className="font-display text-xl">2. Which cards?</h2>
        {choice(
          'parlor-deck',
          'Which cards?',
          [
            { id: OURS, title: '🎴 The ones that come with the games', body: shelf?.seen ? "Starting with the ones your parties haven't had." : 'Plenty for many evenings.' },
            ...decks.map((d) => ({ id: d.id, title: d.title, body: deckContents(d.cards) })),
          ],
          deck,
          setDeckId,
        )}
        {ai?.storyteller && !locked && <WriteDeck startWith={rating} onReady={onWritten} next="It's picked for this evening." />}
        <p className="text-sm text-muted">
          <Link to="/parlor/decks" className="text-accent underline">
            My decks
          </Link>{' '}
          has them all, and lets you write your own.
        </p>
      </section>
      <section className="space-y-3">
        <h2 className="font-display text-xl">3. How will you play?</h2>
        {choice('parlor-mode', 'How will you play?', PARLOR_MODES, mode, (mode) => choose({ mode }))}
      </section>
      {ai?.actor && (
        <section>
          <label className="flex items-start gap-3 rounded-xl border border-line bg-surface p-4">
            <input type="checkbox" className="mt-1 accent-[var(--theme-accent)]" checked={useAi} onChange={(e) => choose({ useAi: e.target.checked })} />
            <span>
              <span className="font-semibold">🎩 Let the butler host</span>
              <span className="block text-xs text-muted">
                An AI butler opens each round and reads out the results on the TV{ai.voice ? ', in a voice of its own' : ''}, with some kind teasing. It knows the names and the scores, never what your guests write or draw. You can send it away at any time.
              </span>
            </span>
          </label>
        </section>
      )}
      <div>
        <Button onClick={create} disabled={busy || locked}>
          {busy ? 'Opening the doors…' : 'Start the evening and get the invite code'}
        </Button>
        <ErrorText>{error}</ErrorText>
        <div className="mt-3">
          <SaveDefaults change={(p) => ({ ...p, game: 'parlor', parlor: { ...p.parlor, mode, shelf: rating, useAi } })} />
        </div>
      </div>
    </div>
  )
}
