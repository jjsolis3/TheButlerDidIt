import { useState } from 'react'
import type { RelayGuessView, RelayPadView } from '../lib/types'
import { Sketch } from './Sketch'

/**
 * Which guesses were right (#174), decided by everyone but whoever made them or drew them. A yes or a no for each, and
 * the last answer sends them all: with three players there's only ever one guess to vote on, and that's one tap.
 */
export function RelayVote({ pad, guesses, send }: { pad: RelayPadView; guesses: RelayGuessView[]; send: (right: number[]) => void }) {
  const [answers, setAnswers] = useState<Record<number, boolean>>({})
  const answer = (page: number, right: boolean) => {
    const all = { ...answers, [page]: right }
    setAnswers(all)
    if (guesses.every((g) => g.page in all)) send(guesses.filter((g) => all[g.page]).map((g) => g.page))
  }
  return (
    <div className="space-y-3" data-testid="relay-vote">
      <h2 className="font-display text-2xl">{guesses.length === 1 ? 'Did they get it?' : 'Who got it?'}</h2>
      <p className="text-sm text-muted">Close enough counts, if you say so. A right guess is a star for whoever guessed it, and one for whoever drew it.</p>
      <ul className="space-y-3">
        {guesses.map((g) => {
          const [drawing, guess] = [pad.pages[g.drawing], pad.pages[g.page]]
          return (
            <li key={g.page} className="rounded-xl border border-line bg-surface p-3">
              <div className="flex gap-3">
                <Sketch drawing={drawing.drawing!} by={drawing.name} className="w-32 shrink-0" />
                <dl className="min-w-0 space-y-2 text-sm">
                  <div>
                    <dt className="text-muted">{drawing.name} had to draw</dt>
                    <dd className="font-display text-lg leading-tight break-words">“{g.words}”</dd>
                  </div>
                  <div>
                    <dt className="text-muted">{guess.name} thought it was</dt>
                    <dd className="font-display text-lg leading-tight break-words">“{guess.text}”</dd>
                  </div>
                </dl>
              </div>
              <div className="mt-3 grid grid-cols-2 gap-2" role="group" aria-label={`Was ${guess.name} right?`}>
                {[true, false].map((right) => (
                  <button
                    key={String(right)}
                    aria-pressed={answers[g.page] === right}
                    onClick={() => answer(g.page, right)}
                    className={`min-h-12 rounded-lg border font-semibold hover:border-accent ${answers[g.page] === right ? 'border-accent bg-accent/15' : 'border-line'}`}
                  >
                    {right ? '✅ Got it' : '❌ Not quite'}
                  </button>
                ))}
              </div>
            </li>
          )
        })}
      </ul>
      {guesses.length > 1 && <p className="text-sm text-muted">Your vote goes in once you've answered them all.</p>}
    </div>
  )
}
