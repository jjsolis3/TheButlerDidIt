import { Button } from '../components/ui'
import type { ParlorStageView, RingView } from '../lib/types'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { RingQuestion, RingTries } from './RingPages'
import { useStepSeconds } from './useStepSeconds'

/**
 * Ring for Service on the TV (#176): the question as it goes up, who rang, and everyone's tips. The answers to choose
 * from are on one phone only, so nobody can read them off here and ring for the next chance.
 */
export function RingTv({ stage, ring, act }: { stage: ParlorStageView; ring: RingView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const last = ring.number + 1 === ring.count
  const next = () => act?.('ParlorHostNext', stage.round, ring.number)
  const callTime = () => act?.('ParlorCallTime')

  return (
    <section data-testid="ring-tv" data-stage={ring.stage}>
      <div className="flex min-h-20 items-start justify-between gap-6">
        <p className="text-lg text-muted">{ring.number < 0 ? `${ring.count} questions` : `Question ${ring.number + 1} of ${ring.count}`}</p>
        <ParlorClock seconds={seconds} large />
      </div>

      <div className="min-h-[42vh]">
        {ring.stage === 'ready' ? (
          <div className="fade-in max-w-5xl space-y-4">
            <h1 className="font-display text-5xl xl:text-7xl">🔔 Bells at the ready!</h1>
            <p className="text-2xl text-muted">The questions go up here, word by word. Know it? Ring on your phone, and pick the answer there.</p>
            <p className="text-2xl text-muted">Right earns 2 tips. Wrong costs 1, and the others can ring.</p>
          </div>
        ) : (
          <>
            {/* Keyed on the question, so that a new one starts empty. */}
            <RingQuestion key={ring.number} ring={ring} serverNow={stage.serverNow} className="text-5xl xl:text-7xl" />
            <div className="mt-8 space-y-4 text-2xl" role="status">
              {ring.stage === 'asking' && <p className="text-muted">{ring.tries.length > 0 ? 'The others can ring!' : '🔔 Ring if you know it!'}</p>}
              {ring.stage === 'answering' && (
                <p className="font-display fade-in text-4xl text-accent xl:text-5xl">🔔 {ring.rangByName} rang! What is it?</p>
              )}
              {ring.stage === 'told' && (
                <div className="fade-in space-y-3">
                  <p className="font-display text-4xl text-accent xl:text-6xl" data-testid="ring-answer">
                    {ring.answer}
                  </p>
                  <p>{ring.gotByName ? `🪙🪙 Two tips for ${ring.gotByName}.` : 'Nobody got it.'}</p>
                  {ring.note && <p className="max-w-4xl text-balance text-muted">{ring.note}</p>}
                </div>
              )}
              <RingTries ring={ring} />
            </div>
          </>
        )}
      </div>

      {act && (
        <div className="mt-6">
          {(ring.stage === 'ready' || ring.stage === 'told') && (
            <Button className="px-6 py-3 text-lg" onClick={next}>
              {ring.stage === 'ready' ? 'First question' : last ? 'See the scores' : 'Next question'}
            </Button>
          )}
          {(ring.stage === 'asking' || ring.stage === 'answering') && (
            <Button variant="ghost" onClick={callTime} disabled={seconds === 0}>
              {seconds === 0 ? 'Time’s up…' : ring.stage === 'asking' ? 'Nobody knows it' : `Time’s up for ${ring.rangByName}`}
            </Button>
          )}
        </div>
      )}

      <ul className="mt-8 flex flex-wrap gap-3 text-xl" aria-label="Tips so far">
        {ring.seats.map((s) => (
          <li key={s.seatId} className={`rounded-full border px-5 py-2 transition ${s.seatId === ring.rangBy || s.seatId === ring.gotBy ? 'border-accent bg-accent/15' : 'border-line bg-surface'} ${s.out ? 'opacity-50' : ''}`}>
            {s.name} <span aria-label={`${s.tips} ${s.tips === 1 ? 'tip' : 'tips'}`}>🪙 {s.tips}</span>
            <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
          </li>
        ))}
      </ul>
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
    </section>
  )
}
