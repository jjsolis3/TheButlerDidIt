import { useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { ParlorStageView, WitPartView, WitView } from '../lib/types'
import { ParlorClock } from './ParlorClock'
import { useStepSeconds } from './useStepSeconds'
import { WriteAnswer } from './WriteAnswer'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/** A player's phone in Best Served Witty (#177): their prompts, one at a time, and then their vote on everybody else's. */
export function WitPhone({ code, stage, wit, part, invoke }: { code: string; stage: ParlorStageView; wit: WitView; part: WitPartView; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const [error, setError] = useState<string | null>(null)
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, part.round, ...args).catch((e: Error) => setError(e.message))
  }
  const writing = wit.stage === 'writing'
  const next = part.toWrite.at(0)
  const mine = wit.answers.find((a) => a.number === part.mine)
  const voted = wit.answers.find((a) => a.number === part.vote)

  return (
    <section className="space-y-5" data-testid="wit-phone" data-stage={wit.stage}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">
            {!writing ? `Course ${wit.number + 1} of ${wit.count}` : next ? `Prompt ${part.prompts - part.toWrite.length + 1} of ${part.prompts}` : 'Best Served Witty'}
          </p>
          <h1 className="font-display text-3xl leading-tight text-balance">{writing ? (next?.prompt ?? 'All written!') : wit.prompt}</h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      {writing && next && (
        <WriteAnswer
          key={`${part.round}-${next.course}`}
          draft={`wit:${code}:${part.round}:${next.course}`}
          max={80}
          label="Your funny answer"
          placeholder="Something funny"
          timeUp={seconds === 0}
          send={(text) => invoke('WitServe', part.round, next.course, text)}
          button={part.toWrite.length > 1 ? 'Serve it, and on to the next' : 'Serve it'}
          pass="Nothing comes to mind"
        />
      )}
      {writing && !next && <p className="rounded-xl border border-line bg-surface p-5 text-center text-muted">The others are still writing. Practice your innocent face.</p>}

      {wit.stage === 'voting' && part.canVote && (
        <div className="space-y-3" data-testid="wit-choices">
          <p className="text-muted">Which one's funnier?</p>
          {wit.answers
            .filter((a) => a.number !== part.mine && !a.hidden)
            .map((a) => (
              <Button key={a.number} className="h-auto w-full py-4 text-lg break-words whitespace-normal" variant="ghost" disabled={seconds === 0} onClick={() => run('WitVote', wit.number, a.number)}>
                {a.text}
              </Button>
            ))}
        </div>
      )}
      {wit.stage === 'voting' && !part.canVote && (
        <div className="space-y-2 rounded-xl border border-line bg-surface p-5 text-center" data-testid="wit-waiting">
          {voted ? (
            <p className="text-muted">
              You voted for <span className="font-display block text-2xl text-ink">“{voted.text ?? '🙈'}”</span>
            </p>
          ) : mine ? (
            <>
              <p className="font-display text-2xl">“{mine.text ?? '🙈'}”</p>
              <p className="text-muted">That's yours up there. Keep a straight face!</p>
            </>
          ) : (
            <p className="text-muted">The others are voting.</p>
          )}
        </div>
      )}
      {wit.stage === 'counted' && (
        <ul className="space-y-3">
          {wit.answers.map((a) => (
            <li key={a.number} className={`rounded-xl border p-4 ${a.number === part.mine ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
              <p className="font-display text-xl break-words">{a.hidden ? '🙈 Hidden' : a.blank ? '…' : a.text}</p>
              <p className="mt-1 flex justify-between gap-3 text-sm text-muted">
                <span>
                  {a.by}
                  {a.number === part.mine && ' (you)'}
                </span>
                <span aria-label={`${a.laughs} ${a.laughs === 1 ? 'laugh' : 'laughs'}`}>😂 {a.laughs}</span>
              </p>
            </li>
          ))}
        </ul>
      )}
      {part.canGoOn && (
        <Button className="w-full text-base" onClick={() => run('ParlorNext', wit.number)}>
          {wit.number + 1 < wit.count ? 'Next course' : 'See the scores'}
        </Button>
      )}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}
