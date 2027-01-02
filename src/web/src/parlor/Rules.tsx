import { useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { RulesView } from '../lib/types'
import { listOf } from './houseText'
import type { Act } from './RemovePlayer'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/**
 * How the next game goes (#191), on the TV: before its first round of the evening, and before any clock runs. Everybody
 * reads it here or on their own phone. The round begins when they all have, or when the host won't wait.
 */
export function RulesTv({ rules, act }: { rules: RulesView; act: Act }) {
  const ready = rules.readers.filter((r) => r.ready).length
  return (
    <section data-testid="rules-tv">
      {/* The buttons are beside the title, not at the end: on a small TV the end of the page can be below the edge. */}
      <div className="flex flex-wrap items-end justify-between gap-x-8 gap-y-4">
        <div>
          <p className="text-lg text-muted">Here's how it goes. The clock isn't running yet.</p>
          <h1 className="font-display mt-1 text-5xl leading-tight xl:text-6xl">
            {rules.game.icon} {rules.game.title}
          </h1>
        </div>
        {act && (
          <div className="flex flex-wrap gap-4 pb-2">
            <Button variant="ghost" onClick={() => act('ParlorPickAnother', rules.round)}>
              Pick another game
            </Button>
            <Button className="px-8 py-3 text-lg" onClick={() => act('ParlorBeginAnyway', rules.round)}>
              Start now
            </Button>
          </div>
        )}
      </div>
      <p className="font-display mt-4 max-w-6xl text-3xl text-balance text-accent">🎯 {rules.aim}</p>
      <Steps steps={rules.steps} large />
      <ul className="mt-7 flex flex-wrap gap-3 text-xl" aria-label="Who has read it">
        {rules.readers.map((r) => (
          <li key={r.seatId} data-ready={r.ready} className={`rounded-full border px-5 py-2 transition ${r.ready ? 'border-accent bg-accent/15' : 'border-line bg-surface text-muted'}`}>
            {r.ready ? '✅' : '📖'} {r.name}
          </li>
        ))}
      </ul>
      <p className="mt-4 text-lg text-muted" role="status">
        {ready} of {rules.readers.length} have tapped “Got it”. It begins when everyone has.
      </p>
    </section>
  )
}

/** The same on each phone, with the button that says you've read it. */
export function RulesPhone({ rules, me, invoke }: { rules: RulesView; me: string; invoke: Invoke }) {
  const [error, setError] = useState<string | null>(null)
  const done = rules.readers.find((r) => r.seatId === me)?.ready ?? false
  const left = rules.readers.filter((r) => !r.ready).map((r) => r.name)
  const gotIt = () => {
    setError(null)
    invoke('ParlorHaveRead', rules.round).catch((e: Error) => setError(e.message))
  }
  return (
    <section className="space-y-4" data-testid="rules-phone">
      <div>
        <p className="text-xs font-semibold tracking-widest text-accent uppercase">How it goes</p>
        <h1 className="font-display text-3xl">
          {rules.game.icon} {rules.game.title}
        </h1>
      </div>
      <p className="font-display text-xl text-balance text-accent">🎯 {rules.aim}</p>
      <Steps steps={rules.steps} />
      {done ? (
        <p className="rounded-xl border border-line bg-surface px-4 py-3 text-sm text-muted" role="status">
          ✅ Thanks! Waiting for {listOf(left)}.
        </p>
      ) : (
        <Button className="w-full text-base" onClick={gotIt}>
          Got it
        </Button>
      )}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}

function Steps({ steps, large = false }: { steps: string[]; large?: boolean }) {
  return (
    <ol className={large ? 'mt-6 max-w-6xl space-y-4 text-2xl' : 'space-y-3'}>
      {steps.map((step, i) => (
        <li key={step} className="flex gap-4">
          <span aria-hidden className={`font-display grid shrink-0 place-items-center rounded-full border border-accent text-accent ${large ? 'size-11 text-2xl' : 'size-8'}`}>
            {i + 1}
          </span>
          <span className={large ? 'pt-1' : 'pt-0.5'}>{step}</span>
        </li>
      ))}
    </ol>
  )
}
