import { useState, type PointerEvent } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { BetweenPartView, BetweenView, ParlorStageView } from '../lib/types'
import { BetweenLine } from './BetweenLine'
import { ParlorClock } from './ParlorClock'
import { useSend } from './useSend'
import { useHandInOnTime, useStepSeconds } from './useStepSeconds'
import { WriteAnswer } from './WriteAnswer'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/** A player's phone in Somewhere Between (#180): a clue for each of their own points, then a marker for everybody else's. Keyed on the turn. */
export function BetweenPhone({ code, stage, between, part, me, invoke }: { code: string; stage: ParlorStageView; between: BetweenView; part: BetweenPartView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const onward = useSend(() => invoke('ParlorNext', part.round, between.number))
  const { turn } = between
  const next = part.toWrite.at(0)
  const mine = turn?.markers.find((m) => m.seatId === me)
  const giver = turn?.seatId === me

  return (
    <section className="space-y-6" data-testid="between-phone" data-stage={between.stage}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">
            {turn ? `Clue ${between.number + 1} of ${between.count} · ${giver ? 'Yours' : turn.name}` : next ? `Your point ${part.lines - part.toWrite.length + 1} of ${part.lines}` : 'Somewhere Between'}
          </p>
          <h1 className="font-display text-3xl leading-tight break-words text-balance">{turn ? (turn.hidden ? '🙈 Hidden' : turn.clue) : next ? 'What belongs right there?' : 'All written!'}</h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      {!turn && next && (
        <>
          <BetweenLine left={next.left} right={next.right} point={next.point} near={between.near} />
          <p className="text-sm text-muted">The others see only the line and your clue, and look for the point. No numbers, and none of the words on the line.</p>
          <WriteAnswer
            key={`${part.round}-${next.turn}`}
            draft={`between:${code}:${part.round}:${next.turn}`}
            max={40}
            label="Your clue"
            placeholder="Something that belongs there"
            timeUp={seconds === 0}
            send={(text) => invoke('BetweenClue', part.round, next.turn, text)}
            button={part.toWrite.length > 1 ? 'That’s it, on to the next' : 'That’s it'}
            pass="Nothing comes to mind"
          />
        </>
      )}
      {!turn && !next && <p className="rounded-xl border border-line bg-surface p-5 text-center text-muted">The others are still writing.</p>}

      {turn && between.stage === 'placing' && (
        <>
          {part.canPlace ? (
            <Marker left={turn.left} right={turn.right} timeUp={seconds === 0} send={(at) => invoke('BetweenPlace', part.round, between.number, at)} />
          ) : (
            <BetweenLine left={turn.left} right={turn.right} point={giver ? part.point : null} near={between.near} own={part.marker} />
          )}
          {!part.canPlace && <p className="text-center text-muted">{giver ? 'They’re looking for it. Don’t nod, don’t point, don’t even blink.' : 'It’s down. The others are still looking.'}</p>}
        </>
      )}

      {turn && between.stage === 'shown' && (
        <>
          <BetweenLine left={turn.left} right={turn.right} point={turn.point} near={between.near} own={part.marker} />
          <p className="text-center text-lg" role="status">
            {giver ? `Your clue was worth 🎯 ${turn.forClue}.` : !mine ? 'You didn’t put a marker down.' : ['Miles away! Nothing for that.', 'Warm-ish. 🎯 1', 'Not far off. 🎯 2', 'So close! 🎯 3', 'Right on it! 🎯 4'][mine.marks]}
          </p>
        </>
      )}
      {part.canGoOn && (
        <Button className="w-full text-base" disabled={onward.busy} onClick={() => void onward.run()}>
          {between.number + 1 < between.count ? 'Next clue' : 'See the scores'}
        </Button>
      )}
      <ErrorText>{onward.error}</ErrorText>
    </section>
  )
}

/**
 * The marker: put a finger anywhere on the line, or slide. When time runs out it counts where it is, unless nobody has
 * touched it: then it's no guess. The slider underneath is for a keyboard and for screen readers. It isn't the one people
 * touch, because on an iPhone that only moves when you hit its knob.
 */
function Marker({ left, right, timeUp, send }: { left: string; right: string; timeUp: boolean; send: (at: number) => Promise<unknown> }) {
  const [at, setAt] = useState<number | null>(null)
  const { busy, error, run } = useSend(() => send(at ?? 50))
  useHandInOnTime(timeUp, () => (at === null ? Promise.resolve() : send(at)))
  const done = busy || timeUp
  const moveTo = (e: PointerEvent<HTMLDivElement>) => {
    const box = e.currentTarget.getBoundingClientRect()
    if (!done) setAt(Math.round(Math.min(1, Math.max(0, (e.clientX - box.left) / box.width)) * 100))
  }
  return (
    <div className="space-y-4">
      <div className="rounded-xl has-focus-visible:outline-2 has-focus-visible:outline-offset-4 has-focus-visible:outline-accent">
        <input type="range" min={0} max={100} value={at ?? 50} onChange={(e) => setAt(Number(e.target.value))} disabled={done} aria-label={`Your marker, from ${left} to ${right}`} className="sr-only" />
        <BetweenLine
          left={left}
          right={right}
          own={at}
          bar={{
            className: 'cursor-pointer touch-none',
            onPointerDown: (e) => {
              e.currentTarget.setPointerCapture(e.pointerId) // so that it follows a finger that slips off the line
              moveTo(e)
            },
            onPointerMove: (e) => {
              if (e.buttons > 0) moveTo(e)
            },
          }}
        />
      </div>
      <ErrorText>{error}</ErrorText>
      <Button className="w-full text-base" disabled={at === null || done} onClick={() => void run()}>
        {done ? 'Putting it down…' : at === null ? 'Touch the line' : 'Right there!'}
      </Button>
    </div>
  )
}
