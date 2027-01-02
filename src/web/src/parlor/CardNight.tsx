import { useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { BlackjackNightView, ParlorStageView, PokerView, TableSeatView } from '../lib/types'
import { formatSeconds } from '../lib/clock'
import { count, listNames, ordinal, signed } from './cardText'
import type { Act } from './RemovePlayer'
import { useSecondsUntil } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/** Time to fill the glasses (#196), on the TV and on every phone. */
export function BreakNote({ stage, large = false }: { stage: ParlorStageView; large?: boolean }) {
  const { break: pause } = stage
  if (!pause) return null
  const [title, line] = !pause.on
    ? ['A break comes after this hand', '']
    : pause.nobody
      ? ['Everybody has stepped away', "The table waits. It goes on as soon as one of you is back: there's a button on your phone."]
      : ['Time for a break', 'Your chips stay where they are, and no clock is running.']
  return (
    <section className={`fade-in rounded-2xl border border-accent bg-accent/10 ${large ? 'mb-5 px-6 py-4' : 'px-4 py-3'}`} data-testid="break" data-on={pause.on} role="status">
      <p className={`font-display ${large ? (pause.on ? 'text-4xl' : 'text-2xl') : 'text-xl'}`}>☕ {title}</p>
      {line && <p className={`text-muted ${large ? 'text-lg' : 'text-sm'}`}>{line}</p>}
    </section>
  )
}

/** The host calls a break, for after this hand, or takes it back. The button that deals the next hand ends one. */
export function BreakButton({ stage, over, act }: { stage: ParlorStageView; over: boolean; act: NonNullable<Act> }) {
  if (stage.break?.on) return null
  return (
    <Button variant="ghost" onClick={() => act('HostBreak', stage.round, !stage.break)}>
      {stage.break ? 'No break after all' : over ? '☕ Have a break' : '☕ Break after this hand'}
    </Button>
  )
}

/** "Level 3 · Blinds 25 and 50 · 50 and 100 in 4:12" */
export function Blinds({ stage, game }: { stage: ParlorStageView; game: PokerView }) {
  const seconds = useSecondsUntil(game.night?.levelEnds ?? null, stage.serverNow)
  const now = `Blinds ${count(game.smallBlind)} and ${count(game.bigBlind)}`
  if (!game.night) return now
  const { level, nextSmall } = game.night
  return (
    <>
      Level {level} · {now}
      {seconds !== null && (
        <>
          {' '}
          · <span className={seconds === 0 ? 'text-accent' : ''}>{`${count(nextSmall)} and ${count(2 * nextSmall)} ${seconds === 0 ? 'with the next hand' : `in ${formatSeconds(seconds)}`}`}</span>
        </>
      )}
    </>
  )
}

/** Under the table on the TV: who is on their way in, and who still could be. At any other game latecomers wait for the next round. */
export function Latecomers({ stage, arriving = [], open }: { stage: ParlorStageView; arriving?: string[]; open: boolean | null }) {
  const late = stage.players.filter((p) => !p.inRound).map((p) => p.name)
  const waiting = late.filter((n) => !arriving.includes(n))
  return (
    <div className="mt-4 space-y-1 text-sm text-muted">
      {arriving.length > 0 && <p className="text-base text-ink">In with the next hand: {listNames(arriving)}</p>}
      {open && waiting.length > 0 && <p className="text-base text-ink">{listNames(waiting)}: there's a chair for you. Sit down with your phone!</p>}
      {open === false && waiting.length > 0 && <p>The doors are closed for tonight's tournament. In from the next game: {listNames(waiting)}</p>}
      {open === null && late.length > 0 && <p>In from the next round: {late.join(', ')}</p>}
    </div>
  )
}

/** Ten hands of blackjack are up: who won the most. */
export function TenHands({ night }: { night: BlackjackNightView }) {
  const best = night.last.filter((p) => p.points > 0)
  return (
    <section className="fade-in mt-5 rounded-2xl border border-accent bg-accent/10 px-6 py-4" data-testid="ten-hands" role="status">
      <p className="font-display text-3xl">That's the score! {best.length === 0 && 'The house has won this time.'}</p>
      {best.length > 0 && (
        <ol className="mt-1 flex flex-wrap gap-x-8 gap-y-1 text-2xl">
          {best.map((p) => (
            <li key={p.seatId}>
              <span className="text-accent">+{p.points}</span> {p.name} <span className="text-lg text-muted">{signed(p.won)}</span>
            </li>
          ))}
        </ol>
      )}
    </section>
  )
}

/** One tap about their chair, and what went wrong with it. */
function useSeatTap(seat: TableSeatView, invoke: Invoke) {
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const tap = (method: 'CardsSitDown' | 'CardsStepAway') => {
    setBusy(true)
    setError(null)
    invoke(method, seat.round)
      .catch((e: Error) => setError(e.message))
      .finally(() => setBusy(false))
  }
  return { error, busy, tap }
}

/**
 * A chair at a poker or blackjack night (#196), on the phone of whoever isn't sitting in one: they came late, stepped
 * away, or are out. Nothing for everybody else.
 */
export function TableSeat({ seat, poker, resting, invoke }: { seat: TableSeatView; poker: boolean; resting: boolean; invoke: Invoke }) {
  const { error, busy, tap } = useSeatTap(seat, invoke)
  const say: { title: string; body: string; button?: string } | null = seat.coming
    ? { title: "You're in!", body: 'Your cards come with the next hand.' }
    : seat.againWith !== null
      ? { title: "You're out of chips!", body: `But it's early. You can come back once, with ${count(seat.againWith)} chips, while the doors are open.`, button: 'Sit down again' }
      : seat.place !== null
        ? { title: `You came in ${ordinal(seat.place)}`, body: "That's it for this tournament. Watch the faces of the others, or keep them in drinks." }
        : resting
          ? { title: "You've stepped away", body: poker ? 'Your chips are where you left them. Until you are back your hands are folded, and your blinds are still paid.' : 'Your chips are where you left them, and nobody waits for your bets.', button: "I'm back" }
          : seat.canSitDown
            ? { title: "There's a chair for you", body: poker ? 'A poker night is going on. Sit down and you get as many chips as everybody began with, and cards with the next hand.' : 'A blackjack night is going on, and you can join whenever you like. Every ten hands the score starts again from nothing.', button: 'Sit down' }
            : null
  if (!say) return null
  return (
    <section className="space-y-3 rounded-2xl border border-accent bg-accent/10 p-5" data-testid="table-seat">
      <h1 className="font-display text-2xl">{say.title}</h1>
      <p className="text-sm text-muted">{say.body}</p>
      {say.button && (
        <Button className="w-full py-4 text-lg" disabled={busy} onClick={() => tap('CardsSitDown')}>
          {say.button}
        </Button>
      )}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}

/** The way out, for whoever is at the table: to the door, the kitchen or the children. */
export function StepAway({ seat, invoke }: { seat: TableSeatView; invoke: Invoke }) {
  const { error, busy, tap } = useSeatTap(seat, invoke)
  if (!seat.canStepAway) return null
  return (
    <div className="text-center">
      <button className="min-h-11 px-3 text-sm text-muted underline hover:text-ink disabled:opacity-50" disabled={busy} onClick={() => tap('CardsStepAway')}>
        ☕ Step away for a while
      </button>
      <ErrorText>{error}</ErrorText>
    </div>
  )
}
