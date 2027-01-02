import { useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import { useHandInOnTime } from './useStepSeconds'
import { useSend } from './useSend'

/** Pick one, then confirm: a vote or a guess can't be taken back. When time runs out, what's picked counts. */
export function PickOne({
  label,
  note,
  options,
  columns = false,
  confirm,
  timeUp,
  send,
}: {
  label: string
  note: string
  options: { id: string; title: string; detail?: string }[]
  columns?: boolean
  confirm: (title: string) => string
  timeUp: boolean
  send: (id: string) => Promise<unknown>
}) {
  const [picked, setPicked] = useState<string | null>(null)
  // Looked up afresh, so a choice that has just left the room isn't one any more.
  const choice = options.find((o) => o.id === picked)
  const hand = () => (choice ? send(choice.id) : Promise.resolve())
  const { busy, error, run } = useSend(hand)
  useHandInOnTime(timeUp, hand)
  return (
    <div className="space-y-3">
      <div role="radiogroup" aria-label={label} className={`grid gap-2 ${columns ? 'grid-cols-2' : ''}`}>
        {options.map((o) => (
          <label key={o.id} className={`cursor-pointer rounded-xl border p-3 ${o.id === picked ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
            <input type="radio" name="pick-one" className="sr-only" checked={o.id === picked} onChange={() => setPicked(o.id)} />
            <span className="font-semibold break-words">{o.title}</span>
            {o.detail && <span className="block text-sm break-words text-muted">{o.detail}</span>}
          </label>
        ))}
      </div>
      <p className="text-xs text-muted">{note}</p>
      <ErrorText>{error}</ErrorText>
      <Button className="w-full text-base" disabled={!choice || busy || timeUp} onClick={() => void run()}>
        {busy || timeUp ? 'Sending it…' : choice ? confirm(choice.title) : 'Pick one'}
      </Button>
    </div>
  )
}
