import { Button } from '../components/ui'
import type { ParlorStageView, WitAnswerView, WitView } from '../lib/types'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { SeatsDone } from './SeatsDone'
import { useStepSeconds } from './useStepSeconds'

/**
 * Best Served Witty on the TV (#177): who's still writing, then a prompt at a time with its answers. Who wrote which
 * comes with the count. Until then the TV doesn't even say who still has to vote: whoever isn't on that list wrote one.
 */
export function WitTv({ stage, wit, act }: { stage: ParlorStageView; wit: WitView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const left = wit.seats.filter((s) => !s.done).length

  if (wit.stage === 'writing')
    return (
      <section data-testid="wit-tv" data-stage="writing">
        <div className="flex items-start justify-between gap-6">
          <div>
            <h1 className="font-display text-5xl xl:text-7xl">🍽️ What's so funny?</h1>
            <p className="mt-4 max-w-4xl text-2xl text-muted">Your prompts are on your phone. Somebody else has the same ones, so be funnier than they are. Short is good.</p>
          </div>
          <ParlorClock seconds={seconds} large />
        </div>
        <SeatsDone seats={wit.seats} act={act} />
        {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
        {act && (
          <Button className="mt-8" variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
            {seconds === 0 ? 'Collecting the answers…' : `Call time (${left} still writing)`}
          </Button>
        )}
      </section>
    )

  const counted = wit.stage === 'counted'
  const best = Math.max(0, ...wit.answers.map((a) => a.laughs ?? 0))
  return (
    <section data-testid="wit-tv" data-stage={wit.stage}>
      <div className="flex min-h-20 items-start justify-between gap-6">
        <p className="text-lg text-muted">
          Course {wit.number + 1} of {wit.count}
        </p>
        <ParlorClock seconds={seconds} large />
      </div>
      <h1 className="font-display max-w-6xl text-4xl leading-tight text-balance xl:text-6xl">{wit.prompt}</h1>
      {/* Keyed on the course, so that new answers come in fresh instead of changing into the next ones. */}
      <ul key={wit.number} className={`mt-8 grid gap-5 ${wit.answers.length > 2 ? 'lg:grid-cols-3' : 'lg:grid-cols-2'}`} data-testid="wit-answers">
        {wit.answers.map((a) => (
          <Answer key={a.number} answer={a} best={counted && best > 0 && a.laughs === best} hide={act && (() => act('WitHide', stage.round, wit.number, a.number, !a.hidden))} />
        ))}
      </ul>
      <div className="mt-8 flex min-h-12 flex-wrap items-center gap-6">
        <p className="text-2xl" role="status">
          {!counted ? (
            <span className="text-muted">
              Which one's funnier? Vote on your phone. {wit.votesIn} of {wit.voters} {wit.voters === 1 ? 'vote is' : 'votes are'} in.
            </span>
          ) : wit.uncontested ? (
            'Nothing to beat, so every laugh goes to the only answer.'
          ) : best === 0 ? (
            'Not a single laugh. Tough crowd!'
          ) : (
            ''
          )}
        </p>
        {act && (
          <Button className="px-6 py-3 text-lg" variant={counted ? 'primary' : 'ghost'} disabled={!counted && seconds === 0} onClick={() => (counted ? act('ParlorHostNext', stage.round, wit.number) : act('ParlorCallTime'))}>
            {counted ? (wit.number + 1 < wit.count ? 'Next course' : 'See the scores') : 'Count the votes'}
          </Button>
        )}
      </div>
      <ul className="mt-8 flex flex-wrap gap-3 text-xl" aria-label="Laughs so far">
        {wit.seats.map((s) => (
          <li key={s.seatId} className="rounded-full border border-line bg-surface px-5 py-2">
            {s.name} <span aria-label={`${s.laughs} ${s.laughs === 1 ? 'laugh' : 'laughs'}`}>😂 {s.laughs}</span>
            <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
          </li>
        ))}
      </ul>
    </section>
  )
}

function Answer({ answer, best, hide }: { answer: WitAnswerView; best: boolean; hide?: () => void }) {
  return (
    <li className={`fade-in flex min-h-56 flex-col rounded-2xl border p-6 transition ${best ? 'border-accent bg-accent/15' : 'border-line bg-surface'}`}>
      <p className={`font-display grow text-3xl break-words xl:text-5xl ${answer.hidden || answer.blank ? 'text-muted' : ''}`}>{answer.hidden ? '🙈 Hidden' : answer.blank ? '…nothing came to mind' : answer.text}</p>
      <div className="mt-4 flex items-baseline justify-between gap-4 text-xl">
        {/* The line is there from the start, so nothing jumps when the names come. */}
        <span className="min-h-7 text-muted">{answer.by}</span>
        {answer.laughs !== null && (
          <span className="fade-in shrink-0 text-3xl" aria-label={`${answer.laughs} ${answer.laughs === 1 ? 'laugh' : 'laughs'}`}>
            {answer.laughs > 0 ? `😂 ${answer.laughs}` : '🦗'}
          </span>
        )}
      </div>
      {hide && !answer.blank && (
        <button className="mt-2 self-start text-sm text-muted underline hover:text-ink" onClick={hide}>
          {answer.hidden ? 'Show' : '🙈 Hide'}
        </button>
      )}
    </li>
  )
}
