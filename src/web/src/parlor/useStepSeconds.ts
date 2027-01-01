import { useMemo } from 'react'
import { useCountdown } from '../lib/clock'
import type { ParlorStageView, TimerView } from '../lib/types'

/** Seconds left in this step, in the server's time, or null without a clock. */
export function useStepSeconds(stage: ParlorStageView): number | null {
  const { serverNow } = stage
  const deadline = stage.relay?.stage === 'passing' ? stage.relay.deadline : null
  const timer = useMemo<TimerView | null>(() => (deadline ? { serverNow, endsAt: deadline, paused: false, pausedRemainingSeconds: null } : null), [serverNow, deadline])
  return useCountdown(timer)
}
