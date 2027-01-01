import { Button } from '../components/ui'
import type { BetweenView, ParlorStageView } from '../lib/types'
import { BetweenLine } from './BetweenLine'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { SeatsDone } from './SeatsDone'
import { useStepSeconds } from './useStepSeconds'

/** Somewhere Between on the TV (#180): who's still writing, then a clue at a time with its line, and where the point was. */
export function BetweenTv({ stage, between, act }: { stage: ParlorStageView; between: BetweenView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const { turn } = between
  const late = stage.players.filter((p) => !p.inRound)
  const shown = between.stage === 'shown'
  // Whoever gave the clue has nothing to do, and would look like the one everybody is waiting for.
  const seekers = between.seats.filter((s) => s.seatId !== turn?.seatId)
  const left = seekers.filter((s) => !s.done).length

  return (
    <section data-testid="between-tv" data-stage={between.stage}>
      {turn ? (
        <>
          <div className="flex min-h-20 items-start justify-between gap-6">
            <p className="text-lg text-muted">
              Clue {between.number + 1} of {between.count}
            </p>
            <ParlorClock seconds={seconds} large />
          </div>
          <p className="text-2xl text-muted">{turn.name} says</p>
          <div className="mt-2 mb-10 flex items-baseline gap-6">
            <h1 className={`font-display text-5xl leading-tight break-words text-balance xl:text-7xl ${turn.hidden ? 'text-muted' : ''}`}>{turn.hidden ? '🙈 Hidden' : turn.clue}</h1>
            {act && (
              <button className="min-h-11 shrink-0 text-sm text-muted underline hover:text-ink" onClick={() => act('BetweenHide', stage.round, between.number, !turn.hidden)}>
                {turn.hidden ? 'Show' : '🙈 Hide'}
              </button>
            )}
          </div>
          <BetweenLine left={turn.left} right={turn.right} point={turn.point} near={between.near} markers={turn.markers} large />
          <div className="mt-8 flex min-h-12 flex-wrap items-center gap-6">
            <p className="text-2xl" role="status">
              {!shown ? (
                <span className="text-muted">Where on the line is that? Put your marker down on your phone.</span>
              ) : turn.markers.length === 0 ? (
                'Nobody put a marker down.'
              ) : (
                `${turn.name} gets ${turn.forClue} for the clue: what the others got, on average.`
              )}
            </p>
            {shown && act && (
              <Button className="px-6 py-3 text-lg" onClick={() => act('ParlorHostNext', stage.round, between.number)}>
                {between.number + 1 < between.count ? 'Next clue' : 'See the scores'}
              </Button>
            )}
          </div>
        </>
      ) : (
        <div className="flex items-start justify-between gap-6">
          <div>
            <h1 className="font-display text-5xl xl:text-7xl">🎚️ Where does it belong?</h1>
            <p className="mt-4 max-w-4xl text-2xl text-muted">There's a hidden point on your phone, somewhere between two opposites. Write one thing that belongs exactly there, so the others can find it. No numbers!</p>
          </div>
          <ParlorClock seconds={seconds} large />
        </div>
      )}
      {shown ? (
        <ul className="mt-4 flex flex-wrap gap-3 text-xl" aria-label="So far">
          {between.seats.map((s) => (
            <li key={s.seatId} className="rounded-full border border-line bg-surface px-5 py-2">
              {s.name} <span aria-label={`${s.marks} ${s.marks === 1 ? 'mark' : 'marks'}`}>🎯 {s.marks}</span>
              <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
            </li>
          ))}
        </ul>
      ) : (
        <SeatsDone seats={seekers} act={act} />
      )}
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
      {act && !shown && (
        <Button className="mt-8" variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
          {seconds === 0 ? 'Collecting…' : `Call time (${left} still ${turn ? 'looking' : 'writing'})`}
        </Button>
      )}
    </section>
  )
}
