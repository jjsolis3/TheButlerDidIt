import { Button } from '../components/ui'
import type { ParlorStageView, PinchOptionView, PinchView } from '../lib/types'
import { listOf } from './houseText'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { SeatsDone } from './SeatsDone'
import { useStepSeconds } from './useStepSeconds'

/**
 * A Pinch of Truth on the TV (#179): the question while everyone makes something up, then all the answers with the true one
 * among them, and then which it was. Until that last step an answer is only its words, here as well as in the server's message.
 */
export function PinchTv({ stage, pinch, act }: { stage: ParlorStageView; pinch: PinchView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const left = pinch.seats.filter((s) => !s.done).length
  const writing = pinch.stage === 'writing'
  const told = pinch.stage === 'told'
  const many = pinch.options.length > 6

  return (
    <section data-testid="pinch-tv" data-stage={pinch.stage}>
      <div className="flex min-h-20 items-start justify-between gap-6">
        <p className="text-lg text-muted">
          Question {pinch.number + 1} of {pinch.count}
        </p>
        <ParlorClock seconds={seconds} large />
      </div>
      <h1 className={`font-display max-w-6xl leading-tight text-balance ${writing ? 'text-5xl xl:text-7xl' : 'text-3xl xl:text-5xl'}`}>{pinch.question}</h1>
      {writing ? (
        <p className="mt-6 max-w-4xl text-2xl text-muted">Nobody has to know it. Make up an answer on your phone that the others will believe.</p>
      ) : (
        <ul className={`mt-8 grid gap-4 sm:grid-cols-2 ${many ? 'xl:grid-cols-3' : ''}`} data-testid="pinch-options">
          {pinch.options.map((o) => (
            <Option key={o.number} option={o} told={told} small={many} hide={act && (() => act('PinchHide', stage.round, pinch.number, o.number, !o.hidden))} />
          ))}
        </ul>
      )}
      <div className="mt-8 flex min-h-12 flex-wrap items-center gap-6">
        {!writing && (
          <p className="max-w-4xl text-2xl" role="status">
            {told ? pinch.note : <span className="text-muted">One of these is true. Pick the one you believe.</span>}
          </p>
        )}
        {told && act && (
          <Button className="px-6 py-3 text-lg" onClick={() => act('ParlorHostNext', stage.round, pinch.number)}>
            {pinch.number + 1 < pinch.count ? 'Next question' : 'See the scores'}
          </Button>
        )}
      </div>
      {told ? (
        <ul className="mt-4 flex flex-wrap gap-3 text-xl" aria-label="So far">
          {pinch.seats.map((s) => (
            <li key={s.seatId} className="rounded-full border border-line bg-surface px-5 py-2">
              {s.name} <span aria-label={`${s.pinches} ${s.pinches === 1 ? 'pinch' : 'pinches'}`}>🧂 {s.pinches}</span>
              <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
            </li>
          ))}
        </ul>
      ) : (
        <SeatsDone seats={pinch.seats} act={act} />
      )}
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
      {act && !told && (
        <Button className="mt-8" variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
          {seconds === 0 ? 'Collecting…' : `Call time (${left} still ${writing ? 'writing' : 'thinking'})`}
        </Button>
      )}
    </section>
  )
}

function Option({ option, told, small, hide }: { option: PinchOptionView; told: boolean; small: boolean; hide?: () => void }) {
  const { text, hidden, by, believers } = option
  return (
    <li data-true={option.true ?? undefined} className={`flex flex-col rounded-2xl border px-5 py-4 transition duration-700 ${option.true ? 'border-accent bg-accent/15' : 'border-line bg-surface'} ${told && !option.true ? 'opacity-70' : ''}`}>
      <p className={`font-display break-words ${small ? 'text-2xl xl:text-3xl' : 'text-3xl xl:text-4xl'} ${text === null ? 'text-muted' : ''}`}>
        {option.true && <span aria-hidden>✅ </span>}
        {text ?? '🙈 Hidden'}
      </p>
      {told && (
        <p className="fade-in mt-2 text-lg text-muted">
          {option.true ? (believers.length ? `The truth! ${listOf(believers)} knew better.` : 'The truth! And nobody believed it.') : `${by.length ? `Made up by ${listOf(by)}.` : 'Made up by the house.'}${believers.length ? ` Fooled ${listOf(believers)}.` : ''}`}
        </p>
      )}
      {hide && !(told && option.true) && (
        <button className="mt-1 min-h-8 self-start text-sm text-muted underline hover:text-ink" onClick={hide}>
          {hidden ? 'Show' : '🙈 Hide'}
        </button>
      )}
    </li>
  )
}
