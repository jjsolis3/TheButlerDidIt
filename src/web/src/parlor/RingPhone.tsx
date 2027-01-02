import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { ParlorStageView, RingBellView, RingView } from '../lib/types'
import { ParlorClock } from './ParlorClock'
import { RingQuestion, RingTries } from './RingPages'
import { useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/**
 * A player's phone in Ring for Service (#176): a bell as big as the screen allows, and for whoever rang it, the answers
 * to choose from. The question is here as well, in step with the TV: on a video call the TV's picture comes late, and
 * that would decide who rings first.
 */
export function RingPhone({ stage, ring, bell, me, invoke }: { stage: ParlorStageView; ring: RingView; bell: RingBellView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const [error, setError] = useState<string | null>(null)
  const timeUp = seconds === 0
  const mine = ring.rangBy === me
  const out = ring.seats.find((s) => s.seatId === me)?.out
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, bell.round, bell.question, ...args).catch((e: Error) => setError(e.message))
  }
  const ringIt = () => run('RingBell', bell.try)

  // Who won the race is something to feel, not to read. Not every phone can.
  useEffect(() => {
    if (mine) navigator.vibrate?.(150)
  }, [mine])

  return (
    <section className="space-y-5" data-testid="ring-phone" data-stage={ring.stage}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">{ring.number < 0 ? 'Ring for Service' : `Question ${ring.number + 1} of ${ring.count}`}</p>
          <h1 className="font-display text-3xl leading-tight">
            {ring.stage === 'ready'
              ? 'This is your bell'
              : ring.stage === 'told'
                ? ring.gotBy === me
                  ? 'You got it!'
                  : ring.gotByName
                    ? `${ring.gotByName} got it`
                    : 'Nobody got it'
                : mine
                  ? 'You rang first!'
                  : ring.stage === 'answering'
                    ? `${ring.rangByName} rang!`
                    : out
                      ? 'Not this one'
                      : 'Ring if you know it!'}
          </h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      {ring.stage === 'ready' ? (
        <p className="text-muted">The first to ring picks the answer, here on their phone. Right earns 2 tips, wrong costs 1.</p>
      ) : (
        <RingQuestion key={ring.number} ring={ring} serverNow={stage.serverNow} className="text-xl" />
      )}

      {bell.choices.length > 0 && (
        <div className="space-y-3" data-testid="ring-choices">
          {bell.choices.map((c) => (
            <Button key={c.number} className="w-full py-4 text-lg" variant="ghost" disabled={timeUp} onClick={() => run('RingAnswer', c.number)}>
              {c.text}
            </Button>
          ))}
        </div>
      )}
      {ring.stage === 'told' && (
        <div className="rounded-xl border border-accent bg-accent/10 px-4 py-3">
          <p className="font-display text-2xl">{ring.answer}</p>
          {ring.note && <p className="mt-1 text-sm text-muted">{ring.note}</p>}
        </div>
      )}
      <RingTries ring={ring} className="text-sm" />

      {(ring.stage === 'ready' || bell.canRing) && (
        <button
          className="grid aspect-square w-full touch-none place-items-center rounded-full border-8 border-amber-800 bg-amber-500 text-4xl font-bold text-black shadow-lg transition active:scale-95 disabled:opacity-50"
          disabled={!bell.canRing || timeUp}
          // On the way down, not on the way up: it's a race. The click is for keyboards and screen readers, and after a
          // touch it comes too late to mean anything.
          onPointerDown={ringIt}
          onClick={ringIt}
        >
          🔔 RING
        </button>
      )}
      {bell.canRing && (
        <Button className="w-full" variant="ghost" disabled={timeUp} onClick={() => run('RingPass')}>
          I don't know this one
        </Button>
      )}
      {bell.canGoOn && (
        <Button className="w-full text-base" onClick={() => run('ParlorNext')}>
          {ring.stage === 'ready' ? 'First question' : ring.number + 1 === ring.count ? 'See the scores' : 'Next question'}
        </Button>
      )}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}
