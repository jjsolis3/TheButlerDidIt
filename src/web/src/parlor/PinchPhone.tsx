import { Button, ErrorText } from '../components/ui'
import type { ParlorStageView, PinchPartView, PinchView } from '../lib/types'
import { listOf } from './houseText'
import { ParlorClock } from './ParlorClock'
import { PickOne } from './PickOne'
import { useSend } from './useSend'
import { useStepSeconds } from './useStepSeconds'
import { WriteAnswer } from './WriteAnswer'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/** A player's phone in A Pinch of Truth (#179): make something up, then pick what you believe. Keyed on the question. */
export function PinchPhone({ code, stage, pinch, part, me, invoke }: { code: string; stage: ParlorStageView; pinch: PinchView; part: PinchPartView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const onward = useSend(() => invoke('ParlorNext', part.round, pinch.number))
  const name = pinch.seats.find((s) => s.seatId === me)?.name
  const truth = pinch.options.find((o) => o.true)
  const picked = pinch.options.find((o) => o.number === part.pick)
  const fooled = pinch.options.find((o) => o.number === part.mine)?.believers ?? []

  return (
    <section className="space-y-5" data-testid="pinch-phone" data-stage={pinch.stage}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">
            Question {pinch.number + 1} of {pinch.count}
          </p>
          <h1 className="font-display text-2xl leading-tight text-balance">{pinch.question}</h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      {part.canWrite && (
        <>
          <p className="text-muted">Make up an answer that the others will believe.</p>
          <WriteAnswer
            draft={`pinch:${code}:${part.round}:${pinch.number}`}
            max={40}
            label="Your made-up answer"
            placeholder="Something that could be true"
            timeUp={seconds === 0}
            send={(text) => invoke('PinchWrite', part.round, pinch.number, text)}
            button="Add it to the others"
            pass="Nothing comes to mind"
          />
        </>
      )}
      {pinch.stage === 'writing' && !part.canWrite && (
        <Card>
          {part.wrote && <p className="font-display text-2xl break-words">“{part.wrote}”</p>}
          <p className="text-muted">The others are still writing. Don't say a word!</p>
        </Card>
      )}

      {part.canPick && (
        <PickOne
          label="Which one is true?"
          note={part.mine !== null ? 'Yours is on the TV as well. You can’t pick that one.' : 'One of these is true.'}
          options={pinch.options.flatMap((o) => (o.number === part.mine || o.text === null ? [] : [{ id: String(o.number), title: o.text }]))}
          confirm={() => 'I believe this one'}
          timeUp={seconds === 0}
          send={(id) => invoke('PinchPick', part.round, pinch.number, Number(id))}
        />
      )}
      {pinch.stage === 'picking' && !part.canPick && (
        <Card>
          <p className="text-muted">You believe</p>
          <p className="font-display text-2xl break-words">“{picked?.text ?? '🙈'}”</p>
          <p className="text-muted">The others are still thinking.</p>
        </Card>
      )}

      {pinch.stage === 'told' && (
        <div className="space-y-4">
          <div className="rounded-xl border border-accent bg-accent/10 p-4">
            <p className="text-sm text-muted">{picked?.true ? 'You found the truth! 🧂 +2' : 'The truth is'}</p>
            <p className="font-display text-2xl break-words">{truth?.text}</p>
            {pinch.note && <p className="mt-2 text-sm text-muted">{pinch.note}</p>}
          </div>
          {picked && !picked.true && (
            <p>
              You believed “{picked.text ?? '🙈'}”. {picked.by.length ? `${listOf(picked.by)} made that up.` : 'The house made that up.'}
            </p>
          )}
          {part.mine !== null && (
            <p>
              {fooled.length ? `${listOf(fooled)} fell for yours! 🧂 +${fooled.length}` : 'Nobody fell for yours.'}
            </p>
          )}
          <p className="text-sm text-muted">
            {name}, you have 🧂 {pinch.seats.find((s) => s.seatId === me)?.pinches} so far.
          </p>
        </div>
      )}
      {part.canGoOn && (
        <Button className="w-full text-base" disabled={onward.busy} onClick={() => void onward.run()}>
          {pinch.number + 1 < pinch.count ? 'Next question' : 'See the scores'}
        </Button>
      )}
      <ErrorText>{onward.error}</ErrorText>
    </section>
  )
}

const Card = ({ children }: { children: React.ReactNode }) => <div className="space-y-2 rounded-xl border border-line bg-surface p-5 text-center">{children}</div>
