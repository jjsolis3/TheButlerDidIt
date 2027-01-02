import { useEffect, useLayoutEffect, useState, type ReactNode } from 'react'
import { CheerBar, CheerOverlay } from '../components/Cheers'
import { PeopleAsking, PeoplePanel } from '../components/PeoplePanel'
import { RecapShare } from '../components/RecapShare'
import { QrCode } from '../components/Scene'
import { Button, ErrorText, inputClass, StatusPill } from '../components/ui'
import { WatchersPanel } from '../components/WatchersPanel'
import { api } from '../lib/api'
import { useCheers } from '../lib/cheers'
import { useParty } from '../lib/hub'
import { BELLS, PACES } from '../lib/partyOptions'
import type { WatchingAs } from '../lib/seats'
import { PARLOR_PALETTE, usePalette } from '../lib/theme'
import { usePeople, AWAY_SECONDS, type Person } from '../lib/usePeople'
import { useWakeLock } from '../lib/useWakeLock'
import type { Pace, ParlorDeckSummary, ParlorDefaults, ParlorGame, ParlorPlayerScreen, ParlorStageView, PartyInfo, RelayView, RingStyle } from '../lib/types'
import { BlackjackTv } from './BlackjackTv'
import { BlendResult } from './BlendPages'
import { BlendTv } from './BlendTv'
import { ButlerLine } from './ButlerLine'
import { ButlerResult } from './ButlerPages'
import { ButlerTv } from './ButlerTv'
import { CardGameResult } from './CardPages'
import { BreakNote } from './CardNight'
import { CheatTv } from './CheatTv'
import { usualTables, type CardTable } from './cardText'
import { EightsTv } from './EightsTv'
import { FlockResult } from './FlockPages'
import { FlockTv } from './FlockTv'
import { HouseResult } from './HousePages'
import { HouseTv } from './HouseTv'
import { listOf } from './houseText'
import { BetweenResult } from './BetweenPages'
import { BetweenTv } from './BetweenTv'
import { PinchResult } from './PinchPages'
import { PinchTv } from './PinchTv'
import { Keepsakes } from './Keepsakes'
import { ParlorClock } from './ParlorClock'
import { PokerTv } from './PokerTv'
import { PadStars, PageShown, RelayResult, Scoreboard } from './RelayPages'
import { RemovePlayer, type Act } from './RemovePlayer'
import { RingResult } from './RingPages'
import { RingTv } from './RingTv'
import { RulesTv } from './Rules'
import { SeasonChoice } from './SeasonChoice'
import { SeasonTable } from './SeasonTable'
import { SlipResult } from './SlipPages'
import { SlipTv } from './SlipTv'
import { TableChoice } from './TableChoice'
import { useGameSounds } from './useGameSounds'
import { useStepSeconds } from './useStepSeconds'
import { EveningTitles, NewRecords } from './EveningTitles'
import { NextByChoice, PlanTv, VoteTv } from './WhatsNext'
import { WitResult } from './WitPages'
import { WitTv } from './WitTv'
import { whoWon } from './whoWon'

/** How long a drawing takes to draw itself again when its page is turned. */
const REPLAY_SECONDS = 2.5

/** The deck menu's two choices that aren't one of the host's saved decks. */
const OURS = 'ours'
const KEPT = 'kept'

const RECAP_BLURB = {
  mature: "A page with the scores, each round's best moments, and the drawings and answers below. Switch off what shouldn't be on it.",
  family: "A page with the scores and each round's best moments. The drawings and answers below are off until you switch them on.",
}

/**
 * An evening of parlor games on the TV (#156): who's here, the round being played, and the scores. While the pads are
 * passed it shows only who's done; then it opens them one page at a time. The host, signed in, gets the controls here.
 */
export function ParlorStage({ info, token, watcher }: { info: PartyInfo; token?: string; watcher?: WatchingAs }) {
  usePalette(PARLOR_PALETTE)
  const cheers = useCheers()
  const [audience, setAudience] = useState(0)
  const [error, setError] = useState<string | null>(null)
  // Somebody watching on their phone is often in the same room as the TV: one voice is enough until they ask for it.
  const [muted, setMuted] = useState(!!watcher)
  const { people, refresh } = usePeople(info.code, info.isHost)
  const { stage, status, fatal, invoke } = useParty<ParlorStageView, ParlorPlayerScreen>({
    code: info.code,
    token,
    watchStage: true,
    onRemoved: watcher?.onRemoved,
    onCheer: cheers.add,
    onAudience: info.isHost ? () => setAudience((n) => n + 1) : undefined,
    onPeople: refresh,
  })
  useWakeLock(stage !== null)
  useGameSounds(stage, muted)
  // Picking a game means scrolling down a long page on a small TV. What comes next is a new screen, so it starts at its top.
  const screen = stage && [stage.phase, stage.round, stage.rules?.round, stage.betweenRounds].join()
  // (In braces: newer browsers return a promise from scrollTo, and React would take that for the effect's clean-up.)
  useLayoutEffect(() => {
    window.scrollTo(0, 0)
  }, [screen])
  if (fatal) return <Centered>{fatal}</Centered>
  if (!stage) return <Centered>Sharpening the pencils…</Centered>

  /** Host actions, with what went wrong shown at the top. */
  const act: Act = info.isHost
    ? (method: string, ...args: unknown[]) => {
        setError(null)
        invoke(method, info.code, ...args).catch((e: Error) => setError(e.message))
      }
    : undefined
  const relay = stage.relay
  const cardGame = stage.blackjack ?? stage.poker ?? stage.eights ?? stage.cheat
  const joining = stage.phase === 'lobby' && !stage.rules
  const playing = stage.phase === 'playing' && !stage.betweenRounds && !stage.rules

  return (
    <div className={`grain min-h-dvh ${watcher ? 'pb-28' : ''}`}>
      <StatusPill status={status} />
      <main className="mx-auto w-full max-w-7xl px-4 py-6 sm:px-8">
        <header className="mb-6 flex flex-wrap items-center justify-between gap-4">
          <p className="text-xs tracking-[0.3em] text-accent uppercase">
            {info.title}
            {stage.round > 0 && ` · Round ${stage.round}`}
            {stage.rating === 'family' && ' · Family'}
            {stage.deck && ` · 🎴 ${stage.deck}`}
          </p>
          <div className="flex items-center gap-4">
            {act && <PeoplePanel people={people} call={act} leaves={(p) => (playing ? `The round goes on without ${p.name}.` : 'Their points go with them.')} />}
            {!joining && stage.phase !== 'finished' && (
              <p className="text-sm text-muted">
                Late? Join at {window.location.host}/join with <span className="font-mono text-ink">{info.code}</span>
              </p>
            )}
            {/* Some games are read out loud by the browser, with or without an AI. */}
            {(stage.aiHost || ((stage.ring || stage.wit || stage.house || stage.pinch || stage.between) && !stage.betweenRounds)) && (
              <button className="min-h-11 text-xl text-muted hover:text-ink" onClick={() => setMuted((m) => !m)} aria-label={muted ? 'Unmute the butler' : 'Mute the butler'}>
                🎩{muted ? '🔇' : '🔊'}
              </button>
            )}
          </div>
        </header>
        <ErrorText>{error}</ErrorText>
        {act && <PeopleAsking people={people} call={act} inRound={playing ? stage.players.filter((p) => p.inRound).map((p) => p.seatId) : []} />}
        {stage.aiHost && <ButlerLine host={stage.aiHost} inPlay={playing} muted={muted} raised={!!watcher} />}
        {stage.rules && <RulesTv rules={stage.rules} act={act} />}
        {joining && <Lobby stage={stage} info={info} people={people} act={act} />}
        {playing && <BreakNote stage={stage} large />}
        {relay?.stage === 'passing' && <Passing stage={stage} relay={relay} act={act} />}
        {relay?.stage === 'reveal' && <Reveal round={stage.round} relay={relay} act={act} />}
        {stage.flock && stage.flock.stage !== 'scores' && <FlockTv stage={stage} flock={stage.flock} act={act} />}
        {stage.blend && stage.blend.stage !== 'scores' && <BlendTv stage={stage} blend={stage.blend} act={act} />}
        {stage.slip && stage.slip.stage !== 'scores' && <SlipTv stage={stage} slip={stage.slip} act={act} />}
        {stage.butler && stage.butler.stage !== 'scores' && <ButlerTv stage={stage} game={stage.butler} act={act} />}
        {stage.blackjack && stage.blackjack.stage !== 'scores' && <BlackjackTv stage={stage} game={stage.blackjack} act={act} />}
        {stage.poker && stage.poker.stage !== 'scores' && <PokerTv stage={stage} game={stage.poker} act={act} />}
        {stage.eights && stage.eights.stage !== 'scores' && <EightsTv stage={stage} game={stage.eights} act={act} />}
        {stage.cheat && stage.cheat.stage !== 'scores' && <CheatTv stage={stage} game={stage.cheat} act={act} />}
        {stage.ring && stage.ring.stage !== 'scores' && <RingTv stage={stage} ring={stage.ring} act={act} />}
        {stage.wit && stage.wit.stage !== 'scores' && <WitTv stage={stage} wit={stage.wit} act={act} />}
        {stage.house && stage.house.stage !== 'scores' && <HouseTv stage={stage} house={stage.house} act={act} />}
        {stage.pinch && stage.pinch.stage !== 'scores' && <PinchTv stage={stage} pinch={stage.pinch} act={act} />}
        {stage.between && stage.between.stage !== 'scores' && <BetweenTv stage={stage} between={stage.between} act={act} />}
        {stage.phase === 'playing' && stage.betweenRounds && (
          <div className="grid gap-8 lg:grid-cols-2">
            <section>
              {relay && <RelayResult results={relay.results} />}
              {stage.flock && <FlockResult flock={stage.flock} />}
              {stage.blend && <BlendResult blend={stage.blend} />}
              {stage.slip && <SlipResult slip={stage.slip} />}
              {stage.butler && <ButlerResult game={stage.butler} />}
              {cardGame && <CardGameResult game={cardGame} />}
              {stage.ring && <RingResult ring={stage.ring} />}
              {stage.wit && <WitResult wit={stage.wit} />}
              {stage.house && <HouseResult house={stage.house} />}
              {stage.pinch && <PinchResult pinch={stage.pinch} />}
              {stage.between && <BetweenResult between={stage.between} />}
              {stage.records.length > 0 && (
                <div className="mb-8">
                  <NewRecords records={stage.records} large />
                </div>
              )}
              <h1 className="font-display mb-5 text-5xl">Scores so far</h1>
              <Scoreboard players={stage.players} large />
            </section>
            {!act && (stage.vote || stage.nextBy === 'programme') && (
              <section>
                <UpNext stage={stage} pace={stage.pace} />
              </section>
            )}
            {act && (
              <section>
                <StartRound stage={stage} people={people} act={act} again>
                  <Button variant="ghost" onClick={() => confirm('End the evening? The scores stay up, and nobody can start another round.') && act('ParlorEnd')}>
                    End the evening
                  </Button>
                </StartRound>
              </section>
            )}
          </div>
        )}
        {stage.phase === 'finished' && (
          <section className="mx-auto max-w-5xl text-center">
            <p className="text-7xl" aria-hidden>
              🏆
            </p>
            <h1 className="font-display mt-4 mb-8 text-5xl">{whoWon(stage.players)}</h1>
            <div className="mb-8 space-y-6 text-left">
              {stage.titles.length > 0 && <EveningTitles titles={stage.titles} large slowly />}
              <NewRecords records={stage.records} large />
            </div>
            <div className={`mx-auto grid items-start gap-8 text-left ${stage.season ? 'lg:grid-cols-2' : 'max-w-2xl'}`}>
              <Scoreboard players={stage.players} large />
              {stage.season && <SeasonTable season={stage.season} large />}
            </div>
            {act && (
              <div className="mx-auto mt-8 max-w-2xl text-left">
                <SeasonChoice stage={stage} act={act} />
              </div>
            )}
            {act && stage.hasRecap && (
              <RecapShare code={info.code} load={api.parlorRecap} blurb={RECAP_BLURB[stage.rating]} extra={(loaded) => <Keepsakes code={info.code} all={loaded.page.recap.keepsakes} />} />
            )}
          </section>
        )}
        {info.isHost && (
          <div className="mt-10">
            <WatchersPanel code={info.code} refresh={audience} />
          </div>
        )}
      </main>
      <CheerOverlay cheers={cheers.cheers} />
      {watcher && <CheerBar invoke={invoke} watcher={watcher} />}
    </div>
  )
}

function Centered({ children }: { children: ReactNode }) {
  return <div className="grid min-h-dvh place-items-center p-6 text-center text-muted">{children}</div>
}

function Lobby({ stage, info, people, act }: { stage: ParlorStageView; info: PartyInfo; people: Person[]; act: Act }) {
  return (
    <div className="grid gap-8 lg:grid-cols-[1fr_auto]">
      <div>
        <h1 className="font-display text-5xl">Who's playing?</h1>
        {stage.players.length === 0 ? (
          <p className="mt-3 text-lg text-muted">Nobody yet. Scan the code with your phone to join.</p>
        ) : (
          <ul className="mt-4 flex flex-wrap gap-2 text-xl" data-testid="parlor-players">
            {stage.players.map((p) => (
              <li key={p.seatId} className="fade-in rounded-full border border-line bg-surface px-4 py-2">
                {p.name}
                <RemovePlayer name={p.name} seatId={p.seatId} act={act} />
              </li>
            ))}
          </ul>
        )}
        {act ? (
          <div className="mt-10">
            <StartRound stage={stage} people={people} act={act} />
          </div>
        ) : stage.vote || stage.nextBy === 'programme' ? (
          <div className="mt-8">
            <UpNext stage={stage} pace={stage.pace} />
          </div>
        ) : (
          <p className="mt-8 text-muted">The host starts the first game.</p>
        )}
      </div>
      <div className="text-center">
        <div className="flex justify-center">
          <QrCode url={`${window.location.origin}/join/${info.code}`} size={220} />
        </div>
        <p className="mt-3 text-sm text-muted">Join at {window.location.host}/join</p>
        <p className="font-display text-4xl tracking-widest">{info.code}</p>
        {stage.season && (
          <div className="mt-8 w-72 text-left">
            <SeasonTable season={stage.season} />
          </div>
        )}
      </div>
    </div>
  )
}

/** The vote, or the programme: whichever it is that says what's next (#196). */
function UpNext({ stage, pace, act }: { stage: ParlorStageView; pace: Pace; act?: Act }) {
  return stage.vote ? <VoteTv vote={stage.vote} lobby={stage.phase === 'lobby'} act={act} /> : stage.nextBy === 'programme' ? <PlanTv stage={stage} pace={pace} act={act} /> : null
}

/**
 * Pick a game and how long everyone gets. The next round starts from the last one's choices. `children` go beside the start button.
 * When the room votes or there's a programme (#196), that says what's next: the other games are a tap away, and nothing can
 * be started while it's still open.
 */
function StartRound({ stage, people, act, again = false, children }: { stage: ParlorStageView; people: Person[]; act: NonNullable<Act>; again?: boolean; children?: ReactNode }) {
  const [games, setGames] = useState<ParlorGame[]>([])
  const decided = stage.vote?.winner ?? (stage.nextBy === 'programme' ? (stage.plan?.games.find((g) => g.winners === null)?.gameId ?? null) : null)
  const open = stage.vote ? !stage.vote.counted : stage.nextBy === 'programme' && !stage.plan
  // What the host picks is instead of something. When that changes, so does what's next.
  const [picked, setPicked] = useState<{ id: string; insteadOf: string | null } | null>(null)
  const [choosing, setChoosing] = useState(false)
  // The host's usual settings (#194), until tonight says otherwise: what was played last, and then what they pick here.
  // The three are kept apart, so settings that arrive late never undo a choice.
  const [usual, setUsual] = useState<ParlorDefaults | null>(null)
  useEffect(() => {
    api.account.preferences().then((p) => setUsual(p.parlor), () => {}) // offline: the usual for everyone
  }, [])
  const [pickedPace, setPace] = useState<Pace | null>(stage.round > 0 ? stage.pace : null)
  const pace = pickedPace ?? usual?.pace ?? 'normal'
  // The card games have a table to choose (#173). Another game of the same starts from the last one's.
  const [pickedTables, setTables] = useState<Record<string, Partial<CardTable>>>(() => {
    const played = stage.blackjack ?? stage.poker ?? stage.eights ?? stage.cheat
    if (!played || !stage.game) return {}
    const night = (stage.blackjack ?? stage.poker)?.night != null
    const tournament = stage.poker?.night
    return {
      [stage.game.id]: {
        night,
        ...(!night && { hands: played.hands }),
        hints: played.hints,
        ...(tournament && { minutes: tournament.minutes, secondChance: tournament.secondChance }),
        ...(stage.blackjack && { decks: stage.blackjack.decks }),
        bots: played.players.filter((p) => p.bot).length,
      },
    }
  })
  const usually = usualTables(usual)
  const [pickedBells, setBells] = useState<RingStyle | null>(stage.ring?.style ?? null)
  const bells = pickedBells ?? usual?.bells ?? 'everyone'
  // Nobody has to wait for a phone that isn't there (#188). The host can still deal them in.
  const [leaveOut, setLeaveOut] = useState(true)
  useEffect(() => {
    // Blackjack and Poker are for grown-ups (#165): a Family party doesn't get to see them.
    api.parlorGames().then((all) => setGames(all.filter((g) => !g.adultsOnly || stage.rating === 'mature')), () => {})
  }, [stage.rating])
  const find = (id?: string | null) => games.find((g) => g.id === id)
  const game = (picked?.insteadOf === decided ? find(picked.id) : undefined) ?? find(decided) ?? find(stage.game?.id) ?? games[0]
  if (!game) return null
  const away = people.filter((p) => !p.online && p.awayFor >= AWAY_SECONDS)
  const without = leaveOut ? away.map((p) => p.seatId) : []
  const ready = stage.players.filter((p) => !without.includes(p.seatId)).length
  const table: CardTable | undefined = usually[game.id] && { ...usually[game.id], ...pickedTables[game.id] }
  const chairs = game.hasBots ? Math.max(game.maxPlayers - Math.max(ready, 1), 0) : 0
  const bots = table ? Math.min(table.bots, chairs) : 0
  // Bots don't play by themselves.
  const missing = Math.max(game.minPlayers - ready - bots, ready === 0 ? 1 : 0)
  const start = () => act('ParlorStartWith', game.id, pace, { table: table ? { ...table, bots } : null, bells, without, explain: true })

  const nextBy = <NextByChoice nextBy={stage.nextBy} act={act} />
  const upNext = <UpNext stage={stage} pace={pace} act={act} />
  if (open)
    return (
      <div className="max-w-5xl space-y-5">
        {nextBy}
        {upNext}
        {children}
      </div>
    )
  return (
    <div className="max-w-5xl space-y-5">
      {nextBy}
      {/* What came out of the vote is short, and comes first. A programme is a list, and goes under the button that starts what's on it. */}
      {stage.vote && upNext}
      {decided && !choosing ? (
        <button className="min-h-11 text-sm text-muted underline hover:text-ink" onClick={() => setChoosing(true)}>
          Play something else first
        </button>
      ) : (
        // Names only, and how the picked one plays below: with all the games there are, the start button has to stay on the TV.
        <div className="grid grid-cols-[repeat(auto-fill,minmax(min(14rem,100%),1fr))] gap-2" role="radiogroup" aria-label="Game">
          {games.map((g) => (
            <label key={g.id} className={`font-display flex cursor-pointer items-center rounded-xl border px-4 py-3 text-xl ${g.id === game.id ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
              <input type="radio" name="parlor-game" className="sr-only" checked={g.id === game.id} onChange={() => setPicked({ id: g.id, insteadOf: decided })} />
              {g.icon} {g.title}
            </label>
          ))}
        </div>
      )}
      <div className="min-h-24 rounded-xl border border-accent/50 bg-accent/5 px-5 py-4" data-testid="how-it-plays" role="status">
        <p className="text-lg">
          {decided && !choosing && (
            <span className="font-display mr-2 text-xl whitespace-nowrap">
              {game.icon} {game.title}
            </span>
          )}
          {game.summary}
        </p>
        <p className="mt-1 text-sm text-muted">
          {game.minPlayers} to {game.maxPlayers} players
        </p>
      </div>
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-4" role="radiogroup" aria-label="How long everyone gets">
        {PACES.map((p) => (
          <label key={p.id} className={`cursor-pointer rounded-xl border p-3 ${pace === p.id ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
            <input type="radio" name="parlor-pace" className="sr-only" checked={pace === p.id} onChange={() => setPace(p.id)} />
            <span className="text-sm font-semibold">{p.title}</span>
            <span className="mt-1 block text-xs text-muted">{p.body[game.id]}</span>
          </label>
        ))}
      </div>
      {table && <TableChoice game={game} table={table} chairs={chairs} onChange={(t) => setTables({ ...pickedTables, [game.id]: t })} />}
      {game.id === 'ring-for-service' && <BellsChoice bells={bells} onChange={setBells} />}
      {away.length > 0 && (
        <label className="flex min-h-11 cursor-pointer items-center gap-3">
          <input type="checkbox" className="accent-[var(--theme-accent)]" checked={leaveOut} onChange={(e) => setLeaveOut(e.target.checked)} />
          <span className="text-sm">
            <span className="font-semibold">📵 Start without {listOf(away.map((p) => p.name))}</span> <span className="text-muted">while their phone is away. They keep their points, and can play the next round.</span>
          </span>
        </label>
      )}
      <DeckChoice stage={stage} act={act} />
      <SeasonChoice stage={stage} act={act} />
      <ButlerChoice stage={stage} act={act} />
      {/* However much there is to choose above it, the button is on the TV. */}
      <div className="sticky bottom-0 z-10 -mx-2 flex flex-wrap items-center gap-4 rounded-t-xl bg-bg/90 px-2 py-3">
        <Button className="px-8 py-3 text-lg" disabled={missing > 0} onClick={start}>
          {table?.night ? `Start ${game.title} night` : again && game.id === stage.game?.id ? 'Play another round' : `Start ${game.title}`}
        </Button>
        {children}
      </div>
      {missing > 0 && (
        <p className="text-sm text-muted">
          {game.title} needs at least {game.minPlayers} players: {missing} more to go.
          {game.hasBots && ready > 0 && ' Or let bots have the empty chairs.'}
        </p>
      )}
      {!stage.vote && upNext}
    </div>
  )
}

/** Who gets to answer in Ring for Service (#186). Two different games with the same questions. */
function BellsChoice({ bells, onChange }: { bells: RingStyle; onChange: (bells: RingStyle) => void }) {
  return (
    <div className="grid gap-2 sm:grid-cols-2" role="radiogroup" aria-label="Who gets to answer">
      {BELLS.map((b) => (
        <label key={b.id} className={`cursor-pointer rounded-xl border p-3 ${bells === b.id ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
          <input type="radio" name="ring-style" className="sr-only" checked={bells === b.id} onChange={() => onChange(b.id)} />
          <span className="text-sm font-semibold">{b.title}</span>
          <span className="mt-1 block text-xs text-muted">{b.body}</span>
        </label>
      ))}
    </div>
  )
}

/** Whose cards to play with (#164). Only for a host with a deck of their own that suits this party. */
function DeckChoice({ stage, act }: { stage: ParlorStageView; act: NonNullable<Act> }) {
  const [decks, setDecks] = useState<ParlorDeckSummary[]>([])
  useEffect(() => {
    api.parlorDecks().then((s) => setDecks(s.decks), () => {})
  }, [])
  const suits = decks.filter((d) => stage.rating === 'mature' || d.rating === 'family')
  // The party has its own copy of the deck, so the one on the TV may have been renamed or deleted since.
  const current = stage.deck === null ? OURS : (suits.find((d) => d.title === stage.deck)?.id ?? KEPT)
  if (suits.length === 0 && current === OURS) return null
  return (
    <label className="flex flex-wrap items-center gap-3">
      <span className="text-sm font-semibold">🎴 Cards</span>
      <select className={`${inputClass} max-w-sm`} value={current} onChange={(e) => act('ParlorUseDeck', e.target.value === OURS ? null : e.target.value)}>
        <option value={OURS}>The ones that come with the games</option>
        {current === KEPT && <option value={KEPT}>{stage.deck}</option>}
        {suits.map((d) => (
          <option key={d.id} value={d.id}>
            {d.title}
          </option>
        ))}
      </select>
    </label>
  )
}

/** The AI host (#168), on or off at any time between rounds. Only where there's an AI for it to speak with. */
function ButlerChoice({ stage, act }: { stage: ParlorStageView; act: NonNullable<Act> }) {
  const [canHost, setCanHost] = useState(false)
  useEffect(() => {
    api.aiStatus().then((ai) => setCanHost(ai.actor), () => {})
  }, [])
  if (!canHost && !stage.aiHost) return null
  return (
    <label className="flex min-h-11 cursor-pointer items-center gap-3">
      <input type="checkbox" className="accent-[var(--theme-accent)]" checked={stage.aiHost !== null} onChange={(e) => act('ParlorUseButler', e.target.checked)} />
      <span className="text-sm">
        <span className="font-semibold">🎩 The butler hosts</span> <span className="text-muted">and reads out the results</span>
      </span>
    </label>
  )
}

/** While the pads travel: how far they've got, who's done, and the clock. What's on them is nobody's business yet. */
function Passing({ stage, relay, act }: { stage: ParlorStageView; relay: RelayView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const left = relay.seats.filter((s) => !s.done).length
  const late = stage.players.filter((p) => !p.inRound)
  return (
    <section className="text-center" data-testid="passing">
      <p className="text-lg text-muted">
        Pass {relay.step} of {relay.steps}
      </p>
      <h1 className="font-display mt-2 text-5xl">{relay.step === 1 ? 'Draw your secret phrase!' : relay.step % 2 === 0 ? 'What on earth is that?' : 'Draw what it says!'}</h1>
      <p className="mt-3 text-lg text-muted">Eyes on your own phone. No peeking!</p>
      <p className="mt-1 text-lg text-muted">⭐ for every right guess, for whoever guessed it and whoever drew it. ⭐ for each pad's favorite page.</p>
      <div className="mt-8 min-h-20">
        <ParlorClock seconds={seconds} large />
      </div>
      <ul className="mx-auto mt-6 flex max-w-4xl flex-wrap justify-center gap-3 text-xl">
        {relay.seats.map((s) => (
          <li key={s.seatId} data-done={s.done} className={`rounded-full border px-5 py-2 transition ${s.done ? 'border-accent bg-accent/15' : 'border-line bg-surface text-muted'}`}>
            {s.done ? '✅' : '✏️'} {s.name}
            <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
          </li>
        ))}
      </ul>
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
      {act && (
        <div className="mt-10">
          <Button variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
            {seconds === 0 ? 'Collecting the pads…' : `Call time (${left} still at it)`}
          </Button>
        </div>
      )}
    </section>
  )
}

/** The reveal: one pad at a time, the newest page large and the ones before it in a strip, so the whole story stays in sight. */
function Reveal({ round, relay, act }: { round: number; relay: RelayView; act: Act }) {
  const pad = relay.pad!
  const shown = pad.pages.length
  const last = pad.pages.at(-1)
  const more = shown < pad.pageCount
  const voting = pad.voting.length > 0
  const turn = () => act?.('ParlorHostTurn', pad.number, shown)
  return (
    <section data-testid="reveal">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <p className="text-sm text-muted">
            {pad.ownerName}'s pad · {pad.number + 1} of {relay.padCount}
          </p>
          <h1 className="font-display text-4xl sm:text-5xl">It started as “{pad.phrase}”</h1>
        </div>
        {/* Out of sight while they vote, but it keeps its place so nothing jumps. Counting has its own button, somewhere else, so a double tap can't skip the result. */}
        {act && (
          <Button className={`px-6 py-3 text-lg ${voting ? 'invisible' : ''}`} onClick={turn}>
            {more ? 'Turn the page' : pad.number + 1 < relay.padCount ? 'Next pad' : 'See the scores'}
          </Button>
        )}
      </div>

      <div className="mt-6 grid min-h-[50vh] gap-8 lg:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
        {/* Keyed on the page, so each one arrives, and each drawing draws itself, anew. */}
        <div key={`${pad.number}-${shown}`} className="fade-in grid place-items-center" data-testid="page-on-tv">
          {last ? (
            <div className="w-full text-center">
              <PageShown page={last} favorite={pad.favorite === shown - 1} size="tv" seconds={REPLAY_SECONDS} className={last.kind === 'drawing' ? 'mx-auto w-full max-w-[min(62vh,100%)]' : ''} />
              {act && last.kind !== 'blank' && (
                <button className="mt-4 text-sm text-muted underline hover:text-ink" onClick={() => act('ParlorHide', pad.number, shown - 1, !last.hidden)}>
                  {last.hidden ? 'Show this page' : '🙈 Hide this page'}
                </button>
              )}
            </div>
          ) : (
            <p className="text-2xl text-muted">What became of it? {pad.ownerName}, turn the page…</p>
          )}
        </div>
        <div className="space-y-6">
          {!more && (
            <div className="space-y-3 rounded-xl border border-accent/50 bg-accent/10 p-5 text-lg" role="status">
              {voting && (
                <>
                  <p className="font-display text-3xl">Who guessed right?</p>
                  <p>Vote on your phones. Still to go: {pad.voting.map((v) => v.name).join(', ')}.</p>
                  {act && (
                    <Button variant="ghost" onClick={() => act('ParlorCountGuesses', round, pad.number)}>
                      Count the votes now
                    </Button>
                  )}
                </>
              )}
              <PadStars pad={pad} />
              {pad.favorite === null && pad.canPick.length > 0 && <p className="text-muted">{pad.ownerName} is picking a favorite page…</p>}
            </div>
          )}
          <ol className="grid content-start gap-4 sm:grid-cols-2" aria-label="The story so far">
            {pad.pages.slice(0, -1).map((p, i) => (
              <li key={i}>
                <PageShown page={p} size="small" favorite={pad.favorite === i} />
              </li>
            ))}
          </ol>
        </div>
      </div>
    </section>
  )
}
