import { Button } from '../components/ui'
import type { ButlerView, ParlorStageView } from '../lib/types'
import { DoorBoard } from './ButlerPages'
import { clueText, giver, openers, pointingAt, sideText, STOP } from './butlerText'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { SideName } from './SlipPages'
import { useStepSeconds } from './useStepSeconds'

type Props = { stage: ParlorStageView; game: ButlerView; act: Act }

/**
 * Mind the Butler on the TV (#166): the doors, the clue, and who is pointing where. What's behind a closed door isn't
 * here: the server only tells the phones that may know.
 */
export function ButlerTv({ stage, game, act }: Props) {
  return game.stage === 'choosing' ? <Choosing stage={stage} game={game} act={act} /> : <Playing stage={stage} game={game} act={act} />
}

/** The teams, and who is asked to give their clues. */
function Choosing({ stage, game, act }: Props) {
  return (
    <section data-testid="butler-tv" data-stage="choosing">
      <h1 className="font-display text-5xl leading-tight xl:text-6xl">Who gives the clues?</h1>
      <p className="mt-2 max-w-4xl text-xl text-muted">
        One of each team gets the floor plan, and says one word to point the others at their doors. Look at your phone: whoever would rather guess can pass it on.
      </p>
      <ul className="mt-8 grid gap-4 md:grid-cols-2" aria-label="The teams">
        {game.sides.map((side, i) => (
          <li key={side.name} className="rounded-2xl border border-line bg-surface p-6">
            <p className={`font-display text-4xl ${sideText(i)}`}>
              <SideName side={{ name: side.name, team: true }} />
            </p>
            <p className="mt-3 text-2xl" role="status">
              {side.ready ? `🗝️ ${giver(game, i)} has the floor plan` : `Asking ${giver(game, i)}…`}
            </p>
            <ul className="mt-4 flex flex-wrap gap-x-5 gap-y-1 text-xl text-muted">
              {side.seats.map((s) => (
                <li key={s.seatId}>
                  {s.name}
                  <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
                </li>
              ))}
            </ul>
            {act && !side.ready && (
              <Button className="mt-5" variant="ghost" onClick={() => act('ButlerHostPassPlan', stage.round, side.clueGiver)}>
                Ask someone else
              </Button>
            )}
          </li>
        ))}
      </ul>
      <Late stage={stage} />
    </section>
  )
}

function Playing({ stage, game, act }: Props) {
  const seconds = useStepSeconds(stage)
  const side = game.sides[game.up]
  const speaker = giver(game, game.up)
  const clue = game.stage === 'opening' ? game.clues.at(-1) : undefined
  const looking = openers(game).map((s) => s.name)
  const stopping = pointingAt(game, STOP).map((s) => s.name)
  return (
    <section data-testid="butler-tv" data-stage={game.stage} data-turn={game.turn}>
      <div className="flex items-start justify-between gap-6">
        <div className="min-w-0">
          <p className="text-lg text-muted">
            {game.together ? `${game.turnsLeft} ${game.turnsLeft === 1 ? 'clue' : 'clues'} left, this one included` : <SideName side={{ name: side.name, team: true }} />}
          </p>
          {/* Read out when it changes. On the h1 itself, the role would stop it being a heading. */}
          <div role="status">
            <h1 className={`font-display truncate text-5xl leading-tight xl:text-6xl ${clue ? sideText(game.up) : ''}`}>{clue ? clueText(clue) : `${speaker}, one word!`}</h1>
          </div>
          <p className="mt-1 text-xl text-muted">
            {!clue
              ? 'One word, and how many doors it’s about.'
              : stopping.length > 0
                ? `✋ ${stopping.join(', ')}: let's stop here`
                : `${looking.join(', ')}: point at a door on your phone.${looking.length > 1 ? ` It opens when ${game.needed} of you agree.` : ''}`}
          </p>
        </div>
        <ParlorClock seconds={seconds} large />
      </div>

      <div className="mt-5 grid gap-6 lg:grid-cols-[minmax(0,7fr)_minmax(0,2fr)]">
        <DoorBoard game={game} size="tv" />
        <ul className={`grid content-start gap-3 ${game.together ? '' : 'sm:grid-cols-2 lg:grid-cols-1'}`} aria-label="The sides">
          {game.sides.map(
            (s, i) =>
              s.seats.length > 0 && (
                <li key={s.clueGiver} className={`rounded-xl border bg-surface px-4 py-3 ${i === game.up ? 'border-accent' : 'border-line'}`}>
                  <p className="flex items-baseline justify-between gap-3">
                    <span className={`font-display min-w-0 truncate text-2xl ${sideText(i)}`}>
                      <SideName side={{ name: s.name, team: !game.together }} />
                      {game.together && <RemovePlayer name={s.name} seatId={s.clueGiver} act={act} />}
                    </span>
                    <span className="text-lg whitespace-nowrap">{s.left === 0 ? 'All found' : `${s.left} left`}</span>
                  </p>
                  {!game.together && (
                    <p className="text-sm text-muted">
                      {s.seats.map((x) => (
                        <span key={x.seatId} className="mr-3 inline-block">
                          {x.seatId === s.clueGiver && '🗝️ '}
                          {x.name}
                          <RemovePlayer name={x.name} seatId={x.seatId} act={act} />
                        </span>
                      ))}
                    </p>
                  )}
                  <Clues stage={stage} game={game} side={i} act={act} />
                </li>
              ),
          )}
        </ul>
      </div>
      {act && (
        <Button className="mt-5" variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
          {seconds === 0 ? 'Time’s up…' : clue ? 'End this turn' : `Skip ${speaker}'s clue`}
        </Button>
      )}
      <Late stage={stage} />
    </section>
  )
}

/** A side's last few clues, and how many of their doors were found: one may still be closed. Fewer at a full table, whose names need the room. */
function Clues({ stage, game, side, act }: Props & { side: number }) {
  const clues = game.clues.filter((c) => c.side === side).slice(stage.players.length > 8 ? -2 : -3)
  if (clues.length === 0) return null
  return (
    <ul className="mt-2 space-y-0.5 text-lg" aria-label={`${game.sides[side].name}: clues so far`}>
      {clues.map((c) => (
        <li key={c.turn} className="flex items-baseline justify-between gap-2">
          <span className="min-w-0 truncate">{c.hidden ? '🙈 Hidden' : c.text}</span>
          <span className="text-sm whitespace-nowrap text-muted">
            {/* They may have found one more, for an earlier clue. */}
            {Math.min(c.found, c.count)} of {c.count}
            {act && (
              <button className="ml-2 text-xs underline hover:text-ink" aria-label={`${c.hidden ? 'Show' : 'Hide'} the clue for ${c.count}`} onClick={() => act('ButlerHide', stage.round, c.turn, !c.hidden)}>
                {c.hidden ? 'Show' : 'Hide'}
              </button>
            )}
          </span>
        </li>
      ))}
    </ul>
  )
}

function Late({ stage }: { stage: ParlorStageView }) {
  const late = stage.players.filter((p) => !p.inRound)
  if (late.length === 0) return null
  return <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>
}
