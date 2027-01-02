import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { LostSeat } from '../components/LostSeat'
import { Button, ErrorText, StatusPill, inputClass } from '../components/ui'
import { useParty } from '../lib/hub'
import { PARLOR_PALETTE, usePalette } from '../lib/theme'
import { useWakeLock } from '../lib/useWakeLock'
import type { ParlorPlayerScreen, ParlorStageView, RelayGuessView, RelayPadView, RelayTaskView, Stroke } from '../lib/types'
import { savedDraft, saveDraft } from './drafts'
import { BlackjackPhone } from './BlackjackPhone'
import { BlendResult } from './BlendPages'
import { BlendPhone } from './BlendPhone'
import { ButlerResult } from './ButlerPages'
import { ButlerPhone } from './ButlerPhone'
import { BreakNote, StepAway, TableSeat } from './CardNight'
import { CardGameResult } from './CardPages'
import { CheatPhone } from './CheatPhone'
import { EightsPhone } from './EightsPhone'
import { DrawingPad } from './DrawingPad'
import { EveningTitles, NewRecords, OwnBests } from './EveningTitles'
import { FlockPhone } from './FlockPhone'
import { HouseResult } from './HousePages'
import { HousePhone } from './HousePhone'
import { BetweenResult } from './BetweenPages'
import { BetweenPhone } from './BetweenPhone'
import { PinchResult } from './PinchPages'
import { PinchPhone } from './PinchPhone'
import { ParlorClock } from './ParlorClock'
import { FlockResult } from './FlockPages'
import { PokerPhone } from './PokerPhone'
import { RateGames } from './RateGames'
import { PadStars, PageShown, RelayResult, Scoreboard } from './RelayPages'
import { RelayVote } from './RelayVote'
import { RingResult } from './RingPages'
import { RingPhone } from './RingPhone'
import { Sketch } from './Sketch'
import { RulesPhone } from './Rules'
import { SeasonTable } from './SeasonTable'
import { SlipResult } from './SlipPages'
import { SlipPhone } from './SlipPhone'
import { useHandInOnTime, useStepSeconds } from './useStepSeconds'
import { WitResult } from './WitPages'
import { WitPhone } from './WitPhone'
import { WhatsNextPhone } from './WhatsNextPhone'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/**
 * A player's phone at an evening of parlor games (#156). In Doodle Relay it's the pad in front of them: something to draw
 * or a drawing to guess, and nothing else until the reveal. Then whoever's pad is on the TV turns its pages and picks a
 * favorite from here. The other games have a screen of their own:
 * {@link FlockPhone}, {@link BlendPhone}, {@link SlipPhone}, {@link ButlerPhone}, {@link BlackjackPhone}, {@link PokerPhone},
 * {@link RingPhone}, {@link WitPhone}, {@link HousePhone}, {@link PinchPhone}, {@link BetweenPhone}.
 */
export function ParlorPhone({ code, token, onLeave }: { code: string; token: string; onLeave: () => void }) {
  usePalette(PARLOR_PALETTE)
  const { player, status, fatal, gone, invoke } = useParty<ParlorStageView, ParlorPlayerScreen>({ code, token, joinSeat: true })
  // A phone that falls asleep in the middle of a round keeps everybody waiting.
  useWakeLock(player !== null && !gone && player.stage.phase !== 'finished')
  const me = player?.stage.players.find((p) => p.seatId === player.seatId)

  if (gone || fatal) return <LostSeat gone={gone} fatal={fatal} onLeave={onLeave} />
  if (!player || !me) return <p className="p-8 text-center text-muted">Finding your seat…</p>
  const { stage, task, seat } = player
  const relay = stage.relay
  const cardGame = stage.blackjack ?? stage.poker ?? stage.eights ?? stage.cheat
  const mine = stage.titles.find((t) => t.seatId === me.seatId)
  const resting = [...(stage.blackjack?.players ?? []), ...(stage.poker?.players ?? [])].some((p) => p.seatId === me.seatId && p.resting)

  return (
    <div className="mx-auto max-w-md space-y-5 px-4 py-5">
      <StatusPill status={status} />
      {stage.rules && <RulesPhone rules={stage.rules} me={player.seatId} invoke={invoke} />}
      {stage.phase === 'lobby' && !stage.rules && (
        <Note title={`You're in, ${me.name}.`}>Keep this page open. When the host starts, your first turn appears here. You don't need to be able to draw!</Note>
      )}
      {(stage.phase === 'lobby' || stage.betweenRounds) && !stage.rules && stage.phase !== 'finished' && <WhatsNextPhone player={player} invoke={invoke} />}
      {stage.phase === 'playing' && !stage.betweenRounds && !stage.rules && <BreakNote stage={stage} />}
      {seat && !stage.rules && <TableSeat seat={seat} poker={stage.poker !== null} resting={resting} invoke={invoke} />}
      {stage.phase === 'playing' && relay?.stage === 'passing' &&
        (task ? (
          // A new page is a new component, so nothing from the last one is left on it.
          <Task key={`${task.round}-${task.step}`} code={code} stage={stage} task={task} invoke={invoke} />
        ) : (
          me.inRound && <Waiting stage={stage} />
        ))}
      {relay?.stage === 'reveal' && relay.pad && (
        <Reveal key={`${stage.round}-${relay.pad.number}`} round={stage.round} pad={relay.pad} toJudge={player.toJudge} mine={relay.pad.ownerSeatId === player.seatId} padCount={relay.padCount} invoke={invoke} />
      )}
      {stage.flock && stage.flock.stage !== 'scores' && player.answer && (
        <FlockPhone key={`${player.answer.round}-${player.answer.question}`} code={code} stage={stage} flock={stage.flock} mine={player.answer} me={player.seatId} invoke={invoke} />
      )}
      {/* Keyed on the round, so a new card always starts face down. */}
      {stage.blend && player.card && <BlendPhone key={player.card.round} code={code} stage={stage} blend={stage.blend} card={player.card} me={player.seatId} invoke={invoke} />}
      {stage.slip && player.part && <SlipPhone stage={stage} slip={stage.slip} part={player.part} me={player.seatId} invoke={invoke} />}
      {stage.butler && player.butler && <ButlerPhone key={player.butler.round} code={code} stage={stage} game={stage.butler} part={player.butler} me={player.seatId} invoke={invoke} />}
      {stage.blackjack && player.turn && !resting && <BlackjackPhone stage={stage} game={stage.blackjack} turn={player.turn} me={player.seatId} invoke={invoke} />}
      {stage.poker && player.cards && !resting && <PokerPhone stage={stage} game={stage.poker} cards={player.cards} me={player.seatId} invoke={invoke} />}
      {seat && !stage.rules && <StepAway seat={seat} invoke={invoke} />}
      {stage.eights && player.eights && <EightsPhone stage={stage} game={stage.eights} hand={player.eights} me={player.seatId} invoke={invoke} />}
      {stage.cheat && player.cheat && <CheatPhone stage={stage} game={stage.cheat} hand={player.cheat} me={player.seatId} invoke={invoke} />}
      {stage.ring && player.bell && <RingPhone stage={stage} ring={stage.ring} bell={player.bell} me={player.seatId} invoke={invoke} />}
      {stage.house && player.house && <HousePhone key={`${stage.round}-${stage.house.night}`} stage={stage} house={stage.house} part={player.house} me={player.seatId} invoke={invoke} />}
      {stage.pinch && player.pinch && <PinchPhone key={`${stage.round}-${stage.pinch.number}`} code={code} stage={stage} pinch={stage.pinch} part={player.pinch} me={player.seatId} invoke={invoke} />}
      {stage.between && player.between && <BetweenPhone key={`${stage.round}-${stage.between.number}`} code={code} stage={stage} between={stage.between} part={player.between} me={player.seatId} invoke={invoke} />}
      {stage.wit && player.wit && <WitPhone code={code} stage={stage} wit={stage.wit} part={player.wit} invoke={invoke} />}
      {stage.phase === 'playing' && !stage.betweenRounds && !stage.rules && !me.inRound && !seat?.canSitDown && !seat?.coming && relay?.stage !== 'reveal' && (
        <Note title={`You're in, ${me.name}.`}>They're in the middle of a round. You'll play from the next one.</Note>
      )}
      {((stage.phase === 'playing' && stage.betweenRounds) || stage.phase === 'finished') && (
        <section className="space-y-4">
          {stage.phase === 'finished' && (
            <>
              {mine && <EveningTitles titles={[mine]} me={me.name} />}
              <OwnBests bests={player.bests} />
            </>
          )}
          {relay && <RelayResult results={relay.results} me={player.seatId} />}
          {stage.flock && <FlockResult flock={stage.flock} me={player.seatId} />}
          {stage.blend && <BlendResult blend={stage.blend} me={player.seatId} />}
          {stage.slip && <SlipResult slip={stage.slip} me={player.seatId} />}
          {stage.butler && <ButlerResult game={stage.butler} me={player.seatId} />}
          {cardGame && <CardGameResult game={cardGame} me={player.seatId} />}
          {stage.ring && <RingResult ring={stage.ring} me={player.seatId} />}
          {stage.wit && <WitResult wit={stage.wit} me={player.seatId} />}
          {stage.house && <HouseResult house={stage.house} me={player.seatId} />}
          {stage.pinch && <PinchResult pinch={stage.pinch} me={player.seatId} />}
          {stage.between && <BetweenResult between={stage.between} me={player.seatId} />}
          <h1 className="font-display text-3xl">{stage.phase === 'finished' ? 'Thanks for playing!' : 'Scores so far'}</h1>
          <Scoreboard players={stage.players} me={player.seatId} />
          <NewRecords records={stage.records} />
          {stage.titles.length > 1 && (
            <>
              <h2 className="font-display text-xl">And the others</h2>
              <EveningTitles titles={stage.titles.filter((t) => t !== mine).reverse()} />
            </>
          )}
          {stage.phase === 'finished' && stage.season && <SeasonTable season={stage.season} me={me.name} />}
          {stage.phase === 'finished' && <RateGames token={token} />}
          {stage.phase === 'finished' ? (
            <Link to="/" className="inline-flex min-h-11 items-center rounded-lg border border-line px-4 text-sm hover:border-accent">
              Back to home
            </Link>
          ) : (
            stage.nextBy === 'host' && <p className="text-sm text-muted">The host can start another round.</p>
          )}
        </section>
      )}
    </div>
  )
}

function Note({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <div className="rounded-xl border border-line bg-surface p-5">
      <h1 className="font-display text-2xl">{title}</h1>
      <p className="mt-2 text-sm text-muted">{children}</p>
    </div>
  )
}

/** One page to make: draw the words, or say what the drawing is. When the time runs out, it's handed in as it is. */
function Task({ code, stage, task, invoke }: { code: string; stage: ParlorStageView; task: RelayTaskView; invoke: Invoke }) {
  const key = `parlor:${code}:${task.round}:${task.step}`
  const [strokes, setStrokes] = useState<Stroke[]>(() => (task.kind === 'draw' ? savedDraft<Stroke[]>(key, []) : []))
  const [guess, setGuess] = useState(() => (task.kind === 'guess' ? savedDraft(key, '') : ''))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const seconds = useStepSeconds(stage)
  const timeUp = seconds === 0

  // What to hand in at this very moment, half-drawn line included. A ref, because the clock asks for it, not a render.
  const work = useRef<Stroke[] | string>(task.kind === 'draw' ? strokes : guess)
  const keep = (value: Stroke[] | string) => {
    work.current = value
    saveDraft(key, value)
  }
  const draw = (next: Stroke[]) => {
    setStrokes(next)
    keep(next)
  }

  const send = () =>
    task.kind === 'draw'
      ? invoke('ParlorHandInDrawing', task.round, task.step, { strokes: work.current })
      : invoke('ParlorHandInGuess', task.round, task.step, work.current)

  const handIn = async () => {
    setBusy(true)
    setError(null)
    try {
      await send()
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  useHandInOnTime(timeUp, send)

  const empty = task.kind === 'draw' ? strokes.length === 0 : guess.trim() === ''
  return (
    <section className="space-y-4" data-testid={`task-${task.kind}`}>
      <header className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">
            {task.kind === 'draw' ? (task.first ? 'Your secret phrase' : 'Draw this') : 'What is this?'}
          </p>
          {task.kind === 'draw' ? (
            <h1 className="font-display text-2xl leading-tight break-words" data-testid="phrase">
              {task.phrase}
            </h1>
          ) : (
            <h1 className="font-display text-2xl leading-tight">Write what you see</h1>
          )}
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      {task.kind === 'draw' ? (
        <>
          <DrawingPad strokes={strokes} onChange={draw} onLive={keep} />
          <p className="text-xs text-muted">No letters or numbers! Whoever gets this next has to guess it.</p>
        </>
      ) : (
        <>
          <Sketch drawing={task.drawing!} className="w-full" />
          <input
            value={guess}
            onChange={(e) => {
              setGuess(e.target.value)
              keep(e.target.value)
            }}
            onKeyDown={(e) => e.key === 'Enter' && !empty && !busy && void handIn()}
            maxLength={80}
            placeholder="A dog on a… bicycle?"
            aria-label="Your guess"
            autoComplete="off"
            className={`${inputClass} text-lg`}
          />
        </>
      )}
      <ErrorText>{error}</ErrorText>
      <Button className="w-full text-base" disabled={empty || busy || timeUp} onClick={handIn}>
        {busy || timeUp ? 'Handing it in…' : task.kind === 'draw' ? "I'm done: pass it on" : 'Pass it on'}
      </Button>
    </section>
  )
}

function Waiting({ stage }: { stage: ParlorStageView }) {
  const left = stage.relay!.seats.filter((s) => !s.done)
  return (
    <div className="rounded-xl border border-line bg-surface p-6 text-center" data-testid="waiting">
      <p className="text-5xl" aria-hidden>
        📨
      </p>
      <h1 className="font-display mt-3 text-2xl">Handed in!</h1>
      <p className="mt-2 text-sm text-muted">{left.length > 0 ? `Waiting for ${left.map((s) => s.name).join(', ')}.` : 'Passing the pads…'}</p>
    </div>
  )
}

/** The reveal, on each phone: the page that's on the TV, then the vote on who guessed right, and for whoever's pad it is, the controls. */
function Reveal({ round, pad, toJudge, mine, padCount, invoke }: { round: number; pad: RelayPadView; toJudge: RelayGuessView[]; mine: boolean; padCount: number; invoke: Invoke }) {
  const [error, setError] = useState<string | null>(null)
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, ...args).catch((e: Error) => setError(e.message))
  }
  const turn = () => run('ParlorTurn', pad.number, pad.pages.length)
  const last = pad.pages.at(-1)
  const more = pad.pages.length < pad.pageCount
  // One thing at a time: the vote first, since the others are waiting for it.
  const vote = toJudge.length > 0
  const pick = !vote && mine && pad.canPick.length > 0
  const waiting = !more && !vote && pad.voting.length > 0

  return (
    <section className="space-y-4" data-testid="phone-reveal" data-page={pad.pages.length}>
      <div>
        <p className="text-xs font-semibold tracking-widest text-accent uppercase">{mine ? 'Your pad is on the TV' : `${pad.ownerName}'s pad`}</p>
        <h1 className="font-display text-2xl">It started as “{pad.phrase}”</h1>
      </div>
      {mine && pad.pages.length === 0 && <p className="text-sm text-muted">Read it out, then turn the pages one by one and see what became of it.</p>}
      {vote ? (
        <RelayVote pad={pad} guesses={toJudge} send={(right) => run('ParlorJudge', round, pad.number, right)} />
      ) : pick ? (
        <>
          <h2 className="font-display text-xl">Which page did you like best?</h2>
          <p className="text-sm text-muted">Whoever made it gets a star.</p>
          <ul className="space-y-3">
            {pad.canPick.map((i) => (
              <li key={i}>
                <button
                  onClick={() => run('ParlorPickFavorite', pad.number, i)}
                  aria-label={`Pick ${pad.pages[i].name}'s ${pad.pages[i].kind === 'drawing' ? 'drawing' : 'guess'}`}
                  className="w-full rounded-xl border border-line bg-surface p-3 text-left hover:border-accent"
                >
                  <PageShown page={pad.pages[i]} size="small" />
                </button>
              </li>
            ))}
          </ul>
        </>
      ) : (
        last && <PageShown key={pad.pages.length} page={last} favorite={pad.favorite === pad.pages.length - 1} />
      )}
      {!more && !vote && <PadStars pad={pad} className="text-sm" />}
      {waiting && <p className="text-sm text-muted">Who guessed right? {pad.voting.map((v) => v.name).join(', ')} {pad.voting.length === 1 ? 'decides' : 'decide'}…</p>}
      {mine && !pick && !vote && !waiting && (
        <Button className="w-full text-base" onClick={turn}>
          {more ? 'Turn the page' : pad.number + 1 < padCount ? 'Next pad' : 'See the scores'}
        </Button>
      )}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}
