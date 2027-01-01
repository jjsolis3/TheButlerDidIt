import { useState } from 'react'
import { Button, ErrorText, inputClass } from '../components/ui'
import type { FlockAnswerView, FlockView, ParlorStageView } from '../lib/types'
import { savedDraft, saveDraft } from './drafts'
import { Feather } from './FlockPages'
import { ParlorClock } from './ParlorClock'
import { useHandInOnTime, useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/** A player's phone in Flock Together (#157): answer the question in secret, then see who said the same. */
export function FlockPhone({ code, stage, flock, mine, me, invoke }: { code: string; stage: ParlorStageView; flock: FlockView; mine: FlockAnswerView; me: string; invoke: Invoke }) {
  const key = `flock:${code}:${mine.round}:${mine.question}`
  const [text, setText] = useState(() => savedDraft(key, ''))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const seconds = useStepSeconds(stage)
  const timeUp = seconds === 0 && mine.canAnswer
  const send = () => invoke('FlockAnswer', mine.round, mine.question, text)
  useHandInOnTime(timeUp, send)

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

  return (
    <section className="space-y-5" data-testid="flock-phone">
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">
            Question {flock.number + 1} of {flock.count}
          </p>
          <h1 className="font-display text-3xl leading-tight">{flock.question}</h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      {mine.canAnswer ? (
        <form
          className="space-y-3"
          onSubmit={(e) => {
            e.preventDefault()
            if (text.trim()) void handIn()
          }}
        >
          <input
            value={text}
            onChange={(e) => {
              setText(e.target.value)
              saveDraft(key, e.target.value)
            }}
            maxLength={40}
            placeholder="What will everyone else say?"
            aria-label="Your answer"
            autoComplete="off"
            className={`${inputClass} text-lg`}
          />
          <p className="text-xs text-muted">Keep it to yourself! You want the same answer as most people.</p>
          <ErrorText>{error}</ErrorText>
          <Button type="submit" className="w-full text-base" disabled={!text.trim() || busy || timeUp}>
            {busy || timeUp ? 'Handing it in…' : "That's my answer"}
          </Button>
        </form>
      ) : (
        <Outcome flock={flock} mine={mine} me={me} />
      )}
    </section>
  )
}

/** After answering: waiting, then who said the same, then what it earned. */
function Outcome({ flock, mine, me }: { flock: FlockView; mine: FlockAnswerView; me: string }) {
  const left = flock.seats.filter((s) => !s.done).map((s) => s.name)
  const group = flock.flocks.find((f) => f.members.some((m) => m.seatId === me))
  const others = group?.members.filter((m) => m.seatId !== me).map((m) => m.name) ?? []
  const duck = flock.seats.find((s) => s.seatId === me)?.duck
  return (
    <div className="space-y-4 rounded-xl border border-line bg-surface p-5 text-center" data-testid="flock-outcome">
      {mine.text ? (
        <p className="text-muted">
          You said <span className="font-display block text-2xl text-ink">“{mine.text}”</span>
        </p>
      ) : (
        <p className="text-muted">You didn't answer this one.</p>
      )}
      {flock.stage === 'answering' && <p className="text-sm text-muted">{left.length > 0 ? `Waiting for ${left.join(', ')}.` : 'Everyone’s in!'}</p>}
      {flock.stage !== 'answering' && mine.text && <p>{others.length > 0 ? `So did ${others.join(', ')}.` : flock.stage === 'sorting' ? 'Nobody else did… unless the host says two answers are the same.' : 'Nobody else did.'}</p>}
      {flock.stage === 'counted' && group?.feather && (
        <p className="text-xl font-semibold text-accent">
          <Feather className="size-7" /> A feather for you!
        </p>
      )}
      {flock.stage === 'counted' && flock.newDuck === me && <p className="text-xl font-semibold">🦆 The Odd Duck is yours now!</p>}
      {duck && flock.newDuck !== me && <p className="text-sm">🦆 You still have the Odd Duck. Someone else has to be the odd one out.</p>}
    </div>
  )
}
