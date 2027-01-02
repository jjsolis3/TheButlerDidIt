import { useEffect, useMemo, useRef } from 'react'
import { useCountdown } from '../lib/clock'
import type { ParlorStageView, TimerView } from '../lib/types'

/** Seconds left for what people are doing now, in the server's time, or null without a clock. */
export function useStepSeconds(stage: ParlorStageView): number | null {
  const { serverNow, relay, flock, blend, slip, butler, blackjack, poker, ring, wit, house, pinch, between, eights, cheat } = stage
  const deadline = relay?.stage === 'passing' ? relay.deadline : flock?.stage === 'answering' ? flock.deadline : (blend ?? slip ?? butler ?? blackjack ?? poker ?? ring ?? wit ?? house ?? pinch ?? between ?? eights ?? cheat)?.deadline ?? null
  // Slip-Up's clock stands still while a buzz is being settled.
  const left = slip?.pausedSeconds ?? null
  const timer = useMemo<TimerView | null>(() => {
    if (left !== null) return { serverNow, endsAt: null, paused: true, pausedRemainingSeconds: left }
    return deadline ? { serverNow, endsAt: deadline, paused: false, pausedRemainingSeconds: null } : null
  }, [serverNow, deadline, left])
  return useCountdown(timer)
}

/** Seconds until something that has a clock of its own, in the server's time: the blinds of a poker night. */
export function useSecondsUntil(endsAt: string | null, serverNow: string): number | null {
  const timer = useMemo<TimerView | null>(() => (endsAt ? { serverNow, endsAt, paused: false, pausedRemainingSeconds: null } : null), [endsAt, serverNow])
  return useCountdown(timer)
}

/**
 * Time's up: hand in whatever is there. The server waits a few seconds for it, so if the connection has just dropped, keep
 * trying until the next thing to do replaces this one.
 */
export function useHandInOnTime(timeUp: boolean, send: () => Promise<unknown>) {
  const latest = useRef(send)
  useEffect(() => {
    latest.current = send
  })
  useEffect(() => {
    if (!timeUp) return
    let retry: ReturnType<typeof setTimeout>
    const attempt = () => void latest.current().catch(() => (retry = setTimeout(attempt, 700)))
    attempt()
    return () => clearTimeout(retry)
  }, [timeUp])
}
