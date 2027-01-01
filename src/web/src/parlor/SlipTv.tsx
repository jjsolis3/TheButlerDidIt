import { Button } from '../components/ui'
import type { ParlorStageView, SlipRole, SlipView } from '../lib/types'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { SideName, SlipCards } from './SlipPages'
import { useStepSeconds } from './useStepSeconds'

const PARTS: Record<SlipRole, { icon: string; label: string }> = {
  describer: { icon: '🗣️', label: 'describing' },
  guesser: { icon: '💭', label: 'guessing' },
  buzzer: { icon: '🚨', label: 'on the buzzer' },
}

/**
 * Slip-Up on the TV (#159): who's describing, the rule they're describing by, the clock and the score. When somebody
 * buzzes, the clock stands still here until it's settled. The phrase itself isn't here: the guessers are looking.
 */
export function SlipTv({ stage, slip, act }: { stage: ParlorStageView; slip: SlipView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const up = slip.describer?.name
  const names = (role: SlipRole) => slip.sides.flatMap((s) => s.seats.filter((x) => x.role === role).map((x) => x.name)).join(', ')
  const settle = (wasSlip: boolean) => act?.('SlipHostSettle', stage.round, slip.turn, slip.card, wasSlip)
  return (
    <section data-testid="slip-tv" data-stage={slip.stage}>
      <div className="flex flex-wrap items-start justify-between gap-6">
        <div>
          <p className="text-lg text-muted">
            Turn {slip.turn + 1} of {slip.turnCount}
          </p>
          {/* Read out when it changes. On the h1 itself, the role would stop it being a heading. */}
          <div role="status">
            <h1 className="font-display text-5xl leading-tight xl:text-6xl">
              {slip.stage === 'ready' ? `${up}, you're up!` : slip.stage === 'buzzed' ? `🚨 ${slip.buzzedBy?.name} buzzed!` : `${up} is describing`}
            </h1>
          </div>
          <p className="mt-2 text-xl text-muted">
            {slip.stage === 'buzzed' ? 'Was it a slip? Own up, take it back, or let the host decide.' : `${names('guesser')}: guess out loud! On the buzzer: ${names('buzzer')}.`}
          </p>
        </div>
        <ParlorClock seconds={seconds} large />
      </div>

      <div className={`mt-8 rounded-2xl border-2 px-8 py-6 ${slip.stage === 'buzzed' ? 'border-red-400 bg-red-500/10' : 'border-accent bg-accent/10'}`}>
        <p className="text-lg text-muted">No “um”, no long pauses, none of the words in the phrase, and…</p>
        <p className="font-display text-4xl xl:text-5xl" data-testid="slip-rule">
          {slip.rule}
        </p>
      </div>

      {act && (
        <div className="mt-6 flex flex-wrap gap-4">
          {slip.stage === 'ready' && (
            <Button className="px-6 py-3 text-lg" onClick={() => act('SlipHostBegin', stage.round, slip.turn)}>
              Start {up}'s turn
            </Button>
          )}
          {slip.stage === 'buzzed' && (
            <>
              <Button className="px-6 py-3 text-lg" onClick={() => settle(true)}>
                Yes, a slip
              </Button>
              <Button className="px-6 py-3 text-lg" variant="ghost" onClick={() => settle(false)}>
                No, carry on
              </Button>
            </>
          )}
          {slip.stage === 'talking' && (
            <Button variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
              {seconds === 0 ? 'Time’s up…' : 'End this turn'}
            </Button>
          )}
        </div>
      )}

      <ul className={`mt-8 grid gap-4 text-xl ${slip.sides.length === 3 ? 'md:grid-cols-3' : 'md:grid-cols-2'}`} aria-label="The score">
        {slip.sides.map((side) => (
          <li key={side.seats[0]?.seatId ?? side.name} className={`rounded-2xl border p-5 ${side.seats.some((s) => s.role === 'describer') ? 'border-accent bg-surface' : 'border-line bg-surface'}`}>
            <p className="flex items-baseline justify-between gap-4">
              <span className="font-display min-w-0 truncate text-3xl">
                <SideName side={side} />
              </span>
              <span className="font-display text-5xl tabular-nums" aria-label={`${side.points} ${side.points === 1 ? 'point' : 'points'}`}>
                {side.points}
              </span>
            </p>
            <ul className="mt-3 flex flex-wrap gap-x-5 gap-y-1 text-lg text-muted">
              {side.seats.map((s) => (
                <li key={s.seatId} className={s.role === 'describer' ? 'text-accent' : ''}>
                  {s.role && <span aria-hidden>{PARTS[s.role].icon} </span>}
                  {side.team ? s.name : s.role && PARTS[s.role].label}
                  {side.team && s.role && <span className="sr-only">, {PARTS[s.role].label}</span>}
                  <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
                </li>
              ))}
            </ul>
          </li>
        ))}
      </ul>

      {slip.cards.length > 0 && (
        <div className="mt-6 space-y-2 text-lg">
          {slip.stage === 'ready' && <p className="text-muted">{slip.cardsBy ? `${slip.cardsBy}'s turn` : 'The last turn'}</p>}
          <SlipCards cards={slip.cards} />
        </div>
      )}
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
    </section>
  )
}
