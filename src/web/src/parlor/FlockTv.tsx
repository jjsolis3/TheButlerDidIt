import { useState } from 'react'
import { Button } from '../components/ui'
import type { FlockGroupView, FlockSeatView, FlockView, ParlorStageView } from '../lib/types'
import { Feather } from './FlockPages'
import { ParlorClock } from './ParlorClock'
import { RemovePlayer, type Act } from './RemovePlayer'
import { useStepSeconds } from './useStepSeconds'

/**
 * Flock Together on the TV (#157). While people answer: the question, and who's done. Then the answers in flocks, which
 * the host tidies up (is a puppy a dog?) before counting them.
 */
export function FlockTv({ stage, flock, act }: { stage: ParlorStageView; flock: FlockView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const left = flock.seats.filter((s) => !s.done).length
  const late = stage.players.filter((p) => !p.inRound)
  return (
    <section data-testid="flock-tv">
      <p className="text-lg text-muted">
        Question {flock.number + 1} of {flock.count}
      </p>
      <div className="mt-1 flex flex-wrap items-start justify-between gap-6">
        <h1 className={`font-display max-w-5xl leading-tight ${flock.stage === 'answering' ? 'text-6xl xl:text-7xl' : 'text-4xl xl:text-5xl'}`}>{flock.question}</h1>
        {flock.stage === 'answering' && <ParlorClock seconds={seconds} large />}
        {act && flock.stage === 'sorting' && (
          <Button className="px-6 py-3 text-lg" onClick={() => act('FlockCount', flock.number)}>
            Count the flocks
          </Button>
        )}
        {act && flock.stage === 'counted' && (
          <Button className="px-6 py-3 text-lg" onClick={() => act('FlockNext', flock.number)}>
            {flock.number + 1 < flock.count ? 'Next question' : 'See the scores'}
          </Button>
        )}
      </div>

      {flock.stage === 'answering' ? (
        <>
          <p className="mt-4 text-xl text-muted">Answer on your phone. Think like everyone else!</p>
          <Seats seats={flock.seats} act={act} />
          {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
          {act && (
            <Button className="mt-8" variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
              {seconds === 0 ? 'Collecting the answers…' : `Call time (${left} still thinking)`}
            </Button>
          )}
        </>
      ) : (
        // Keyed on the question, so a half-done "same as…" never carries over to the next one.
        <Flocks key={flock.number} flock={flock} act={flock.stage === 'sorting' ? act : undefined} hide={act} />
      )}
    </section>
  )
}

/** Everyone in the round, with their feathers and the duck. */
function Seats({ seats, act }: { seats: FlockSeatView[]; act: Act }) {
  return (
    <ul className="mt-8 flex flex-wrap gap-3 text-xl">
      {seats.map((s) => (
        <li key={s.seatId} data-done={s.done} className={`rounded-full border px-5 py-2 transition ${s.done ? 'border-accent bg-accent/15' : 'border-line bg-surface text-muted'}`}>
          {s.done ? '✅' : '💭'} {s.name}
          {s.feathers > 0 && (
            <span className="ml-2 tabular-nums">
              {s.feathers} <Feather />
            </span>
          )}
          {s.duck && ' 🦆'}
          <RemovePlayer name={s.name} seatId={s.seatId} act={act} />
        </li>
      ))}
    </ul>
  )
}

const label = (f: FlockGroupView) => (f.hidden ? 'hidden answer' : f.answers[0])

/** The answers, a card each. While sorting, the host picks a card and then the one it's the same as. */
function Flocks({ flock, act, hide }: { flock: FlockView; act: Act; hide: Act }) {
  const [moving, setMoving] = useState<number | null>(null)
  const counted = flock.stage === 'counted'
  const duck = flock.seats.find((s) => s.duck)
  const from = flock.flocks.find((f) => f.id === moving)
  return (
    <>
      {act && (
        <p className="mt-4 text-lg text-muted" role="status">
          {from ? `“${label(from)}” is the same as…` : 'Do any of these mean the same? Put them together, then count.'}
          {from && (
            <button className="ml-3 underline hover:text-ink" onClick={() => setMoving(null)}>
              Never mind
            </button>
          )}
        </p>
      )}
      {flock.flocks.length === 0 && <p className="mt-10 text-3xl text-muted">Nobody answered. Was it that hard?</p>}
      <ul className="mt-6 grid gap-4 sm:grid-cols-2 xl:grid-cols-3" data-testid="flocks">
        {flock.flocks.map((f) => (
          <li
            key={f.id}
            className={`fade-in rounded-2xl border p-5 ${f.feather ? 'border-accent bg-accent/15' : f.id === moving ? 'border-dashed border-accent bg-surface' : 'border-line bg-surface'}`}
          >
            <p className="font-display text-3xl break-words xl:text-4xl">{f.hidden ? '🙈 Hidden' : f.answers.join(' / ')}</p>
            <p className="mt-2 text-lg text-muted">{f.members.map((m) => m.name).join(', ')}</p>
            {counted && f.feather && (
              <p className="mt-2 text-lg text-accent">
                <Feather className="size-6" /> A feather each!
              </p>
            )}
            {counted && f.members.length === 1 && f.members[0].seatId === flock.newDuck && <p className="mt-2 text-lg">🦆 The only odd one out</p>}
            {(act || hide) && (
              <div className="mt-3 flex flex-wrap gap-4 text-sm text-muted">
                {act && moving === null && flock.flocks.length > 1 && (
                  <button className="underline hover:text-ink" onClick={() => setMoving(f.id)} aria-label={`“${label(f)}” is the same as another`}>
                    Same as…
                  </button>
                )}
                {act && from && f.id !== moving && (
                  <button
                    className="font-semibold text-accent underline"
                    aria-label={`The same as “${label(f)}”`}
                    onClick={() => {
                      act('FlockMerge', flock.number, from.id, f.id)
                      setMoving(null)
                    }}
                  >
                    …this one
                  </button>
                )}
                {act && moving === null && f.merged && (
                  <button className="underline hover:text-ink" onClick={() => act('FlockSplit', flock.number, f.id)}>
                    Take apart
                  </button>
                )}
                {hide && moving === null && (
                  <button className="underline hover:text-ink" onClick={() => hide('FlockHide', flock.number, f.id, !f.hidden)}>
                    {f.hidden ? 'Show' : '🙈 Hide'}
                  </button>
                )}
              </div>
            )}
          </li>
        ))}
      </ul>
      {flock.silent.length > 0 && <p className="mt-5 text-muted">No answer from {flock.silent.join(', ')}.</p>}
      {counted && (
        <p className="mt-6 text-2xl" role="status">
          {flock.newDuck ? `🦆 ${duck?.name} gets the Odd Duck!` : duck ? `🦆 ${duck.name} still has the Odd Duck.` : 'The Odd Duck is still looking for a home.'}
        </p>
      )}
    </>
  )
}
