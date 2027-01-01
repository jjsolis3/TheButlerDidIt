import type { BlendResultView, BlendView } from '../lib/types'
import { outcomeText } from './blendText'

/** The words on the board. Once the round is over, the secret one lights up, and the impostor's wrong guess is struck out. */
export function WordBoard({ words, secret, guess, large = false }: { words: string[]; secret?: string | null; guess?: string | null; large?: boolean }) {
  return (
    <ul className={`grid grid-cols-4 ${large ? 'gap-3' : 'gap-1.5'}`} aria-label="The words on the board">
      {words.map((w) => (
        <li
          key={w}
          className={`grid place-items-center rounded-lg border text-center leading-tight text-balance ${large ? 'min-h-20 px-3 py-3 text-2xl' : 'min-h-12 px-1 py-1.5 text-xs'} ${
            w === secret ? 'border-accent bg-accent/25 font-semibold' : w === guess ? 'border-line bg-surface text-muted line-through' : 'border-line bg-surface'
          }`}
        >
          {w}
        </li>
      ))}
    </ul>
  )
}

/** Who voted for whom, a line for each player somebody voted for. */
export function Votes({ result }: { result: BlendResultView }) {
  const accused = [...new Map(result.votes.map((v) => [v.for, v.forName]))].map(([id, name]) => ({ id, name, from: result.votes.filter((v) => v.for === id).map((v) => v.from) }))
  accused.sort((a, b) => b.from.length - a.from.length)
  if (accused.length === 0) return <p className="text-muted">Nobody voted.</p>
  return (
    <ul className="space-y-2" aria-label="The votes">
      {accused.map((a) => (
        <li key={a.id}>
          <span className="font-semibold">
            {a.id === result.impostor && '🕵️ '}
            {a.name}: {a.from.length} {a.from.length === 1 ? 'vote' : 'votes'}
          </span>
          <span className="block text-sm text-muted">from {a.from.join(', ')}</span>
        </li>
      ))}
    </ul>
  )
}

/** How a round of Blend In ended. */
export function BlendResult({ blend, me }: { blend: BlendView; me?: string }) {
  const result = blend.result
  if (!result) return null
  const scored = blend.seats.filter((s) => result.points[s.seatId])
  return (
    <section className="mb-8 space-y-4" data-testid="blend-result">
      <h2 className="font-display text-3xl">{outcomeText(result)}</h2>
      <p className="text-xl">
        The word was <span className="font-display text-accent">{result.word}</span>
        <span className="text-muted"> ({blend.topic})</span>
      </p>
      {result.outcome !== 'calledOff' && <Votes result={result} />}
      {scored.length > 0 && (
        <ul className="space-y-1 text-lg" aria-label="Points this round">
          {scored.map((s) => (
            <li key={s.seatId} className="flex justify-between gap-3">
              <span className="min-w-0 truncate">
                {s.name}
                {s.seatId === me && <span className="text-muted"> (you)</span>}
              </span>
              <span className="text-accent tabular-nums">+{result.points[s.seatId]}</span>
            </li>
          ))}
        </ul>
      )}
      <p className="text-sm text-muted">Spotting the impostor is worth a point, and another if they can't name the word. An impostor who gets away takes 3, or 2 for naming it.</p>
    </section>
  )
}
