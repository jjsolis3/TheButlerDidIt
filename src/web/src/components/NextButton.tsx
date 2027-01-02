import { useEffect, useState } from 'react'
import type { StageView } from '../lib/types'
import { nextAction } from './HostControls'
import { Button } from './ui'

/** How long the button rests after it changes, in milliseconds: longer than a press already on its way, and hardly noticed. */
const REST = 600

/**
 * The host's one big button: what happens next, whatever that is. On the TV's bottom bar and on the remote.
 *
 * What can't be undone and looks early (revealing the truth while guests are still deciding) asks first, on the button
 * itself: a second press does it. No pop-up, because some TV browsers don't show one.
 *
 * It rests for a moment whenever it changes. With the remote and the TV both in reach, one of them is sometimes pressed
 * just as the other moves the evening on, and that press would otherwise land on the next button and skip a scene.
 */
export function NextButton({
  stage,
  busy,
  call,
  onPress,
  className,
}: {
  stage: StageView
  busy: boolean
  call: (method: string, ...args: unknown[]) => Promise<void>
  /** Runs inside the tap itself, which is when a browser lets a page start its sound. */
  onPress?: () => void
  className?: string
}) {
  // The moment it was pressed and asked about. Kept as the moment, so the question never outlives it.
  const [asked, setAsked] = useState<string | null>(null)
  // The moment the button is ready for. It catches up with the evening after a short rest.
  const [ready, setReady] = useState(stage.moment)
  useEffect(() => {
    const id = setTimeout(() => setReady(stage.moment), REST)
    return () => clearTimeout(id)
  }, [stage.moment])
  const next = nextAction(stage)
  if (!next) return null
  const asking = next.confirm !== undefined && asked === stage.moment
  return (
    <Button
      disabled={busy || next.disabled || ready !== stage.moment}
      className={className}
      onClick={() => {
        if (next.confirm && !asking) return setAsked(stage.moment)
        setAsked(null)
        onPress?.()
        void call(next.method, ...(next.args ?? []))
      }}
    >
      {asking ? next.confirm : next.label}
    </Button>
  )
}
