import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { ParlorStageView, RingBellView, RingView } from '../lib/types'
import { ParlorClock } from './ParlorClock'
import { ReadingTime, RingQuestion, RingTries } from './RingPages'
import { HOW_IT_GOES, inSeconds, LETTERS, tipsOf } from './ringText'
import { msSince, useOpen } from './useOpen'
import { useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

type Props = { stage: ParlorStageView; ring: RingView; bell: RingBellView; me: string; invoke: Invoke }

/**
 * A player's phone in Ring for Service (#176). The question is here as well as on the TV: on a video call the TV's picture
 * comes late, and that would decide who's first.
 */
export function RingPhone(props: Props) {
  // Keyed on the question, so a tap on the last one is never shown on this one.
  return props.ring.style === 'everyone' ? <AnswerPhone key={props.ring.number} {...props} /> : <BellPhone {...props} />
}

/**
 * Everyone answers (#186): time to read, then four answers, and one tap. How long it took is counted here, from the
 * moment the answers were on this screen, so somebody far away with a slow connection is as quick as they are.
 */
function AnswerPhone({ stage, ring, bell, me, invoke }: Props) {
  const seconds = useStepSeconds(stage)
  const { open, since, wait } = useOpen(ring.opensAt, stage.serverNow)
  const [tapped, setTapped] = useState<number | null>(null)
  const [error, setError] = useState<string | null>(null)
  const told = ring.stage === 'told'
  const picked = bell.picked ?? tapped
  const mine = ring.answers.flatMap((a) => a.picks).find((p) => p.seatId === me)
  const waitingFor = ring.seats.filter((s) => !s.out && s.seatId !== me).length
  const canPick = ring.stage === 'asking' && open && picked === null && seconds !== 0

  useEffect(() => {
    if (open && since !== null) navigator.vibrate?.(60)
  }, [open, since])

  const pick = (choice: number) => {
    setError(null)
    setTapped(choice) // at once: a tap that shows nothing gets tapped again
    invoke('RingAnswer', bell.round, bell.question, choice, msSince(since)).catch((e: Error) => {
      setTapped(null)
      setError(e.message)
    })
  }
  const title = ring.stage === 'ready' ? 'Everybody answers' : told ? (mine?.tips ? `Right! +${tipsOf(mine.tips)}` : picked !== null ? 'Not this time' : 'Too late') : picked !== null ? 'Locked in!' : open ? 'Tap your answer!' : 'Read the question'

  return (
    <section className="space-y-5" data-testid="ring-phone" data-stage={ring.stage} data-open={open}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">{ring.number < 0 ? 'Ring for Service' : `Question ${ring.number + 1} of ${ring.count}`}</p>
          <h1 className="font-display text-3xl leading-tight">{title}</h1>
        </div>
        {open && <ParlorClock seconds={seconds} />}
      </header>

      {ring.stage === 'ready' ? (
        <p className="text-muted">{HOW_IT_GOES.everyone.phone}</p>
      ) : (
        <>
          <RingQuestion ring={ring} serverNow={stage.serverNow} className="text-2xl" />
          {/* They have their places from the start, so nothing jumps under a finger when they open. */}
          <div className="space-y-3" role="group" aria-label="Answers" data-testid="ring-choices">
            {ring.answers.map((a) => (
              <button
                key={a.number}
                disabled={!canPick}
                aria-pressed={picked === a.number}
                onClick={() => pick(a.number)}
                className={`flex min-h-16 w-full items-center gap-4 rounded-xl border-2 px-4 py-3 text-left text-lg font-semibold transition ${
                  a.right ? 'border-accent bg-accent/20' : picked === a.number ? 'border-accent bg-accent/10' : 'border-line bg-surface'
                } ${canPick ? 'active:scale-[0.98]' : a.right || picked === a.number ? '' : 'opacity-60'}`}
              >
                <span className="font-display text-2xl text-accent">{LETTERS[a.number]}</span>
                <span className={open ? '' : 'invisible'}>{a.text}</span>
                {a.right && <span className="ml-auto">✅</span>}
                {a.right === false && picked === a.number && <span className="ml-auto">❌</span>}
              </button>
            ))}
          </div>
          <div className="min-h-12 text-sm" role="status">
            {ring.stage === 'asking' &&
              (!open ? (
                <ReadingTime key={ring.opensAt} wait={wait} />
              ) : (
                picked !== null && <p className="text-muted">{waitingFor > 0 ? `Waiting for ${waitingFor} more…` : 'Here it comes…'}</p>
              ))}
            {told && (
              <div className="space-y-1">
                {mine && mine.tips > 0 && (
                  <p>
                    You took {inSeconds(mine.ms)}.{ring.gotBy === me ? ' Nobody was quicker!' : ring.gotByName ? ` ${ring.gotByName} was the quickest.` : ''}
                  </p>
                )}
                {ring.note && <p className="text-muted">{ring.note}</p>}
              </div>
            )}
          </div>
        </>
      )}
      {bell.canGoOn && (
        <Button className="w-full text-base" onClick={() => invoke('ParlorNext', bell.round, bell.question).catch((e: Error) => setError(e.message))}>
          {ring.stage === 'ready' ? 'First question' : ring.number + 1 === ring.count ? 'See the scores' : 'Next question'}
        </Button>
      )}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}

/** The first to ring answers: a bell as big as the screen allows, and for whoever rang it, the answers to choose from. */
function BellPhone({ stage, ring, bell, me, invoke }: Props) {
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
        <p className="text-muted">{HOW_IT_GOES.firstToRing.phone}</p>
      ) : (
        <RingQuestion key={ring.number} ring={ring} serverNow={stage.serverNow} className="text-xl" />
      )}

      {bell.choices.length > 0 && (
        <div className="space-y-3" data-testid="ring-choices">
          {bell.choices.map((c) => (
            <Button key={c.number} className="w-full py-4 text-lg" variant="ghost" disabled={timeUp} onClick={() => run('RingAnswer', c.number, null)}>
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
