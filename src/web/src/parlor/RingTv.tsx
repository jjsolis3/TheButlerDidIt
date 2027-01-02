import { Button } from '../components/ui'
import type { ParlorStageView, RingView } from '../lib/types'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { ReadingTime, RingAnswers, RingQuestion, RingTries } from './RingPages'
import { HOW_IT_GOES } from './ringText'
import { useOpen } from './useOpen'
import { useStepSeconds } from './useStepSeconds'

/**
 * Ring for Service on the TV (#176): the question, who has answered, and everyone's tips. When everyone answers (#186),
 * so are the answers, as soon as there has been time to read the question. When it's the first to ring, they're on that
 * one phone only, so nobody can read them off here and ring for the next chance.
 */
export function RingTv({ stage, ring, act }: { stage: ParlorStageView; ring: RingView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const { open, wait } = useOpen(ring.opensAt, stage.serverNow)
  const late = stage.players.filter((p) => !p.inRound)
  const last = ring.number + 1 === ring.count
  const everyone = ring.style === 'everyone'
  const answered = ring.seats.filter((s) => s.out).length
  const next = () => act?.('ParlorHostNext', stage.round, ring.number)
  const callTime = () => act?.('ParlorCallTime')
  const how = HOW_IT_GOES[ring.style]

  return (
    <section data-testid="ring-tv" data-stage={ring.stage}>
      <div className="flex min-h-20 items-start justify-between gap-6">
        <p className="text-lg text-muted">{ring.number < 0 ? `${ring.count} questions` : `Question ${ring.number + 1} of ${ring.count}`}</p>
        {/* The clock only says something once people can answer. */}
        {open && <ParlorClock seconds={seconds} large />}
      </div>

      <div className="min-h-[42vh]">
        {ring.stage === 'ready' ? (
          <div className="fade-in max-w-5xl space-y-4">
            <h1 className="font-display text-5xl xl:text-7xl">{how.title}</h1>
            <ol className="space-y-3 text-2xl text-muted">
              {how.tv.map((line) => (
                <li key={line}>{line}</li>
              ))}
            </ol>
          </div>
        ) : (
          <>
            {/* Keyed on the question, so that a new one starts empty. */}
            <RingQuestion key={ring.number} ring={ring} serverNow={stage.serverNow} className={everyone ? 'text-4xl xl:text-6xl' : 'text-5xl xl:text-7xl'} />
            {everyone ? (
              <div className="mt-8 space-y-6 text-2xl">
                <RingAnswers ring={ring} open={open} />
                <div className="min-h-16" role="status">
                  {ring.stage === 'asking' &&
                    (open ? (
                      <p>
                        Tap your answer! <span className="text-muted">{answered} of {ring.seats.length} have answered.</span>
                      </p>
                    ) : (
                      <ReadingTime key={ring.opensAt} wait={wait} className="max-w-3xl" />
                    ))}
                  {ring.stage === 'told' && (
                    <div className="fade-in space-y-2">
                      <p>{ring.gotByName ? `The quickest right answer: ${ring.gotByName}.` : 'Nobody got it.'}</p>
                      {ring.note && <p className="max-w-4xl text-balance text-muted">{ring.note}</p>}
                    </div>
                  )}
                </div>
              </div>
            ) : (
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
            )}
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
              {seconds === 0 ? 'Time’s up…' : ring.stage === 'answering' ? `Time’s up for ${ring.rangByName}` : everyone ? 'Don’t wait for the others' : 'Nobody knows it'}
            </Button>
          )}
        </div>
      )}

      <ul className="mt-8 flex flex-wrap gap-3 text-xl" aria-label="Tips so far">
        {ring.seats.map((s) => (
          <li
            key={s.seatId}
            data-answered={everyone && s.out}
            className={`rounded-full border px-5 py-2 transition ${s.seatId === ring.rangBy || s.seatId === ring.gotBy || (everyone && s.out) ? 'border-accent bg-accent/15' : 'border-line bg-surface'} ${s.out && !everyone ? 'opacity-50' : ''}`}
          >
            {everyone && s.out && '✅ '}
            {s.name} <span aria-label={`${s.tips} ${s.tips === 1 ? 'tip' : 'tips'}`}>🪙 {s.tips}</span>
            <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
          </li>
        ))}
      </ul>
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
    </section>
  )
}
