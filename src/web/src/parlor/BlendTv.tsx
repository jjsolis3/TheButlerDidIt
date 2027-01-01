import { Button } from '../components/ui'
import type { BlendView, ParlorStageView } from '../lib/types'
import { Votes, WordBoard } from './BlendPages'
import { clueText } from './blendText'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { useStepSeconds } from './useStepSeconds'

/**
 * Blend In on the TV (#158): the board, whose turn it is, and every clue so far, which is all anybody has to go on. It
 * doesn't know who the impostor is or which word is the secret until everyone may: the server doesn't tell it.
 */
export function BlendTv({ stage, blend, act }: { stage: ParlorStageView; blend: BlendView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const speaker = blend.seats.find((s) => s.seatId === blend.speaker)
  const left = blend.seats.filter((s) => !s.done).length
  const late = stage.players.filter((p) => !p.inRound)
  return (
    <section data-testid="blend-tv" data-stage={blend.stage}>
      <div className="flex flex-wrap items-start justify-between gap-6">
        <div>
          <p className="text-lg text-muted">
            {blend.topic}
            {blend.stage === 'clues' && ` · ${blend.cluesLeft} ${blend.cluesLeft === 1 ? 'clue' : 'clues'} to go`}
          </p>
          <h1 className="font-display text-5xl leading-tight xl:text-6xl">
            {blend.stage === 'clues' ? `${speaker?.name}, one word!` : blend.stage === 'voting' ? 'Who’s bluffing?' : `${blend.result?.impostorName} is the impostor!`}
          </h1>
          <p className="mt-2 text-xl text-muted">
            {blend.stage === 'clues'
              ? 'Say something about the secret word. Not so clear that the impostor works it out.'
              : blend.stage === 'voting'
                ? 'Talk it over, then vote on your phone.'
                : 'Caught! But they can still win: one try at the secret word. Nobody help them!'}
          </p>
        </div>
        <ParlorClock seconds={seconds} large />
      </div>

      <div className="mt-8 grid gap-8 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <WordBoard words={blend.words} large />
        {blend.stage === 'guessing' && blend.result ? (
          <div className="text-2xl" data-testid="blend-votes">
            <Votes result={blend.result} />
          </div>
        ) : (
          <ul className="space-y-3 text-2xl" aria-label="Clues">
            {blend.seats.map((s) => (
              <li
                key={s.seatId}
                data-done={s.done}
                className={`rounded-xl border px-4 py-3 transition ${s.seatId === blend.speaker || s.done ? 'border-accent bg-accent/15' : 'border-line bg-surface'}`}
              >
                <span className="text-lg text-muted">
                  {blend.stage === 'voting' && (s.done ? '✅ ' : '🗳️ ')}
                  {s.name}
                  <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
                </span>
                <span className="flex flex-wrap gap-x-5">
                  {blend.clues
                    .filter((c) => c.seatId === s.seatId)
                    .map((c) => (
                      <span key={c.turn} className="fade-in break-words">
                        <span className={c.text ? 'font-display' : 'text-lg text-muted'}>{clueText(c)}</span>
                        {act && (c.text || c.hidden) && (
                          <button
                            className="ml-2 align-middle text-xs text-muted underline hover:text-ink"
                            aria-label={`${c.hidden ? 'Show' : 'Hide'} ${s.name}'s clue`}
                            onClick={() => act('BlendHide', stage.round, c.turn, !c.hidden)}
                          >
                            {c.hidden ? 'Show' : 'Hide'}
                          </button>
                        )}
                      </span>
                    ))}
                  {s.seatId === blend.speaker && <span className="text-lg text-accent">thinking…</span>}
                </span>
              </li>
            ))}
          </ul>
        )}
      </div>
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
      {act && (
        <Button className="mt-8" variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
          {seconds === 0 ? 'Time’s up…' : blend.stage === 'clues' ? `Skip ${speaker?.name}'s turn` : blend.stage === 'voting' ? `Close the vote (${left} still to vote)` : 'Call time'}
        </Button>
      )}
    </section>
  )
}
