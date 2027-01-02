import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { buttonClass } from '../components/buttonClass'
import { EditorCard, Lines, Select, Text } from '../components/EditorFields'
import { TriviaEditor } from '../parlor/TriviaEditor'
import { TRIVIA_WRONG } from '../parlor/deckText'
import { Button, ErrorText, Eyebrow, Heading, Shell } from '../components/ui'
import { api } from '../lib/api'
import { PARLOR_PALETTE, usePalette } from '../lib/theme'
import type { ContentRating, ParlorGame, PersonalDeck } from '../lib/types'
import { useMe } from '../lib/useMe'

const EMPTY: PersonalDeck = { title: '', rating: 'family', doodleRelay: [], flockTogether: [], blendIn: [], slipUp: [], mindTheButler: [], ringForService: [], bestServedWitty: [], nobodyLeaves: [], pinchOfTruth: [], somewhereBetween: [] }

/** The words on a Blend In board (TopicDeck.WordsPerTopic). */
const WORDS = 16

/** The games whose cards are one line each. Their names come from the server, like everywhere else. */
const LINES = [
  { game: 'doodle-relay', key: 'doodleRelay', label: 'Something to draw', example: 'Dad asleep on a trampoline' },
  { game: 'flock-together', key: 'flockTogether', label: 'A question everyone answers, hoping to match', example: 'Name something we forgot to pack' },
  { game: 'slip-up', key: 'slipUp', label: 'Something to describe without slipping up', example: 'The rental car' },
  { game: 'mind-the-butler', key: 'mindTheButler', label: 'A word for a door, the more meanings the better', example: 'Wave' },
  { game: 'best-served-witty', key: 'bestServedWitty', label: 'A setup for a joke, without the punch line', example: 'The worst thing to hear from your tour guide' },
  { game: 'nobody-leaves-this-house', key: 'nobodyLeaves', label: 'Something that goes missing in the night', example: 'the last clean beach towel' },
  { game: 'somewhere-between', key: 'somewhereBetween', label: 'Two opposites, with a slash between them', example: 'Dad would hate it / Dad would love it' },
] as const

const filled = (lines: string[]) => lines.filter((l) => l.trim() !== '').length
const count = (n: number, one: string) => `${n} ${one}${n === 1 ? '' : 's'}`

/**
 * Write or change one of the host's own decks (/parlor/decks/:id, or /parlor/decks/new, #164). A game can be left empty:
 * it plays with our cards. The server checks the deck when it's saved, and says what's wrong with it.
 */
export default function DeckEditor() {
  const { id = 'new' } = useParams()
  const { me } = useMe()
  const navigate = useNavigate()
  usePalette(PARLOR_PALETTE)
  const [deck, setDeck] = useState<PersonalDeck | null>(id === 'new' ? EMPTY : null)
  const [games, setGames] = useState<ParlorGame[]>([])
  const [dirty, setDirty] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (me === null) navigate(`/login?next=${encodeURIComponent(`/parlor/decks/${id}`)}`)
    if (!me) return
    api.parlorGames().then(setGames, (e: Error) => setError(e.message))
    if (id !== 'new') api.parlorDeck(id).then((d) => setDeck(d.deck), (e: Error) => setError(e.message))
  }, [me, navigate, id])

  // Closing the tab with unsaved cards asks first.
  useEffect(() => {
    if (!dirty) return
    const ask = (e: BeforeUnloadEvent) => e.preventDefault()
    window.addEventListener('beforeunload', ask)
    return () => window.removeEventListener('beforeunload', ask)
  }, [dirty])

  const change = (part: Partial<PersonalDeck>) => {
    setDeck((d) => d && { ...d, ...part })
    setDirty(true)
  }
  const changeBoard = (at: number, part: Partial<PersonalDeck['blendIn'][number]>) =>
    change({ blendIn: deck!.blendIn.map((b, i) => (i === at ? { ...b, ...part } : b)) })

  const save = async () => {
    setBusy(true)
    setError(null)
    try {
      await (id === 'new' ? api.createParlorDeck(deck!) : api.saveParlorDeck(id, deck!))
      navigate('/parlor/decks')
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  const name = (game: string) => {
    const g = games.find((x) => x.id === game)
    return g ? `${g.icon} ${g.title}` : ''
  }

  return (
    <Shell>
      <Eyebrow>My decks</Eyebrow>
      <Heading className="mt-2 mb-2">{id === 'new' ? 'Write a deck' : 'Change your deck'}</Heading>
      <p className="mb-6 text-muted">One card per line. Leave a game empty and it plays with the cards it came with. A party that's already going keeps the cards it started with.</p>
      {!deck && !error && <p className="text-muted">Shuffling…</p>}
      {deck && (
        <div className="space-y-5">
          <EditorCard>
            <Text label="Name" value={deck.title} onChange={(title) => change({ title })} />
            <p className="text-xs text-muted">The TV shows its name, and nothing else from it.</p>
            <Select<ContentRating>
              label="Who's it for?"
              value={deck.rating}
              options={[
                { value: 'family', label: 'Family' },
                { value: 'mature', label: 'Adults: never dealt at a Family party' },
              ]}
              onChange={(rating) => change({ rating })}
            />
          </EditorCard>
          {LINES.map(({ game, key, label, example }) => (
            <EditorCard key={key}>
              <h2 className="font-display text-xl">
                {name(game)} <span className="text-sm text-muted">{count(filled(deck[key]), 'card')}</span>
              </h2>
              <Lines label={label} value={deck[key]} onChange={(lines) => change({ [key]: lines })} />
              <p className="text-xs text-muted">For example: “{example}”</p>
            </EditorCard>
          ))}
          <EditorCard>
            <h2 className="font-display text-xl">
              {name('blend-in')} <span className="text-sm text-muted">{count(deck.blendIn.length, 'board')}</span>
            </h2>
            <p className="text-sm text-muted">A board is a topic and {WORDS} words that fit it. One of them is the secret.</p>
            {deck.blendIn.map((b, i) => (
              // Boards have no id of their own and never change places, so their position is their key.
              <fieldset key={i} className="space-y-3 rounded-lg border border-line p-3" aria-label={`Board ${i + 1}`}>
                <Text label="Topic" value={b.topic} onChange={(topic) => changeBoard(i, { topic })} />
                <Lines label={`Words: ${filled(b.words)} of ${WORDS}`} value={b.words} onChange={(words) => changeBoard(i, { words })} />
                <Button variant="quiet" onClick={() => change({ blendIn: deck.blendIn.filter((_, j) => j !== i) })}>
                  Remove this board
                </Button>
              </fieldset>
            ))}
            <Button variant="ghost" onClick={() => change({ blendIn: [...deck.blendIn, { topic: '', words: [] }] })}>
              + Add a board
            </Button>
          </EditorCard>
          <EditorCard>
            <h2 className="font-display text-xl">
              {name('ring-for-service')} <span className="text-sm text-muted">{count(deck.ringForService.length, 'question')}</span>
            </h2>
            <TriviaEditor game={name('ring-for-service')} cards={deck.ringForService} onChange={(ringForService) => change({ ringForService })}>
              A question with one right answer, and {TRIVIA_WRONG} wrong ones that somebody might believe.
            </TriviaEditor>
          </EditorCard>
          <EditorCard>
            <h2 className="font-display text-xl">
              {name('a-pinch-of-truth')} <span className="text-sm text-muted">{count(deck.pinchOfTruth.length, 'question')}</span>
            </h2>
            <TriviaEditor game={name('a-pinch-of-truth')} cards={deck.pinchOfTruth} onChange={(pinchOfTruth) => change({ pinchOfTruth })}>
              A question with a true answer that nobody would believe: “What did Dad leave at the gas station?” The {TRIVIA_WRONG} wrong ones help out when your guests have no ideas.
            </TriviaEditor>
          </EditorCard>
        </div>
      )}
      <div className="mt-6 space-y-3">
        <ErrorText>{error}</ErrorText>
        <div className="flex flex-wrap gap-3">
          {deck && (
            <Button onClick={save} disabled={busy || !dirty}>
              {busy ? 'Saving…' : 'Save'}
            </Button>
          )}
          <Link to="/parlor/decks" className={buttonClass('ghost')} onClick={(e) => dirty && !confirm('Leave without saving your changes?') && e.preventDefault()}>
            Back to my decks
          </Link>
        </div>
      </div>
    </Shell>
  )
}
