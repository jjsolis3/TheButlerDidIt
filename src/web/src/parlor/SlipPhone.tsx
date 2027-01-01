import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { ParlorStageView, SlipPartView, SlipView } from '../lib/types'
import { ParlorClock } from './ParlorClock'
import { useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/**
 * A player's phone in Slip-Up (#159). Whoever describes has the phrase and two buttons; the other side has the phrase too,
 * to know which words are out, and a buzzer as big as the screen allows; the guessers have nothing to look at.
 */
export function SlipPhone({ stage, slip, part, me, invoke }: { stage: ParlorStageView; slip: SlipView; part: SlipPartView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const [error, setError] = useState<string | null>(null)
  const timeUp = seconds === 0
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, part.round, slip.turn, ...args).catch((e: Error) => setError(e.message))
  }
  const { stage: now, describer, buzzedBy } = slip
  const describing = part.role === 'describer'

  // Everyone feels it. Not every phone can.
  useEffect(() => {
    if (now === 'buzzed') navigator.vibrate?.(200)
  }, [now])

  const title =
    now === 'buzzed'
      ? buzzedBy?.seatId === me
        ? 'You buzzed!'
        : `${buzzedBy?.name} buzzed!`
      : describing
        ? now === 'ready'
          ? "You're up!"
          : 'Describe this'
        : part.role === 'guesser'
          ? now === 'ready'
            ? `${describer?.name} describes, you guess`
            : 'Guess out loud!'
          : now === 'ready'
            ? 'You have the buzzer'
            : 'Listen for a slip!'

  return (
    <section className="space-y-5" data-testid="slip-phone" data-role={part.role}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">
            Turn {slip.turn + 1} of {slip.turnCount}
          </p>
          <h1 className="font-display text-3xl leading-tight">{title}</h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      <p className="rounded-xl border border-accent bg-accent/10 px-4 py-3">
        <span className="block text-xs text-muted">{describing ? 'Your rule' : `${describer?.name}'s rule`}</span>
        <span className="font-semibold">{slip.rule}</span>
      </p>

      {now === 'ready' && (
        <p className="text-sm text-muted">
          {describing
            ? 'Phrases will come up here. Get your side to say each one, without “um” or “er”, without stopping to think, and without any word in it.'
            : part.role === 'guesser'
              ? 'Watch them, not your phone. Say whatever comes to mind: wrong guesses cost nothing.'
              : 'Press it for an “um”, a long pause, a word from the phrase, or a broken rule. A false alarm gives them 5 seconds more.'}
        </p>
      )}
      {describing && now === 'ready' && (
        <Button className="w-full py-4 text-lg" onClick={() => run('SlipBegin')}>
          Start my turn
        </Button>
      )}

      {part.phrase && (
        <div className={`grid place-items-center rounded-2xl border border-line bg-surface px-4 text-center ${describing ? 'min-h-40' : 'min-h-16'}`}>
          <p className={`font-display leading-tight break-words ${describing ? 'text-4xl' : 'text-xl'}`} data-testid="slip-phrase">
            {part.phrase}
          </p>
        </div>
      )}

      {describing && now === 'talking' && (
        // Keyed on the phrase, so a double tap can't land on the next one: the buttons are new, and the tap says which it's about.
        <div key={slip.card} className="space-y-3">
          <Button className="w-full py-5 text-xl" disabled={timeUp} onClick={() => run('SlipDone', slip.card, true)}>
            They got it!
          </Button>
          <Button className="w-full" variant="ghost" disabled={timeUp || part.skipsLeft === 0} onClick={() => run('SlipDone', slip.card, false)}>
            {part.skipsLeft === 0 ? 'No skips left' : `Skip it (${part.skipsLeft} left)`}
          </Button>
        </div>
      )}
      {part.role === 'buzzer' && now === 'talking' && (
        <button
          className="grid aspect-square w-full touch-none place-items-center rounded-full border-8 border-red-900 bg-red-600 text-4xl font-bold text-white shadow-lg transition active:scale-95 disabled:opacity-50"
          disabled={timeUp}
          // On the way down, not on the way up: it's a race. The click is for keyboards and screen readers, and after a
          // touch it comes too late to mean anything.
          onPointerDown={() => run('SlipBuzz', slip.card)}
          onClick={() => run('SlipBuzz', slip.card)}
        >
          BUZZ
        </button>
      )}

      {now === 'buzzed' && (
        <div className="space-y-3">
          <p className="text-sm text-muted">{describing ? 'The clock has stopped. Was it a slip?' : buzzedBy?.seatId === me ? 'The clock has stopped. Say what you heard!' : 'The clock has stopped until it’s settled.'}</p>
          {describing && (
            <Button className="w-full text-base" onClick={() => run('SlipSettle', slip.card, true)}>
              Fair enough, I slipped
            </Button>
          )}
          {buzzedBy?.seatId === me && (
            <Button className="w-full text-base" variant="ghost" onClick={() => run('SlipSettle', slip.card, false)}>
              Never mind, carry on
            </Button>
          )}
          {(describing || buzzedBy?.seatId === me) && <p className="text-xs text-muted">If you don't agree, the host decides on the TV.</p>}
        </div>
      )}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}
