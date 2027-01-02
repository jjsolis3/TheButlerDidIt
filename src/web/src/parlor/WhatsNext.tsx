import { Button } from '../components/ui'
import type { NextBy, Pace, ParlorStageView, PlanView, VoteView } from '../lib/types'
import { listNames } from './cardText'
import { NEXT_BY, PLAN_MINUTES } from './nextText'
import type { Act } from './RemovePlayer'

/** Who picks what's next (#196): the host, everybody, or a programme that was made at the beginning. */
export function NextByChoice({ nextBy, act }: { nextBy: NextBy; act: NonNullable<Act> }) {
  return (
    <div className="flex flex-wrap items-center gap-2" role="radiogroup" aria-label="Who picks what's next">
      {NEXT_BY.map((n) => (
        <label key={n.id} className={`flex min-h-11 cursor-pointer items-center rounded-lg border px-4 text-sm font-semibold ${nextBy === n.id ? 'border-accent bg-accent/10' : 'border-line bg-surface text-muted'}`}>
          <input type="radio" name="next-by" className="sr-only" checked={nextBy === n.id} onChange={() => act('ParlorPickNextBy', n.id)} />
          {n.title}
        </label>
      ))}
    </div>
  )
}

/** The vote on the TV: who still has hearts to give, and nothing about what anybody likes until they're counted. */
export function VoteTv({ vote, lobby, act }: { vote: VoteView; lobby: boolean; act: Act }) {
  const left = vote.voters.filter((v) => !v.voted)
  if (vote.counted) {
    const [winner, ...others] = vote.games
    const liked = others.filter((g) => g.hearts)
    return (
      <section className="fade-in rounded-2xl border border-accent bg-accent/10 px-6 py-5" data-testid="vote" data-counted="true" role="status">
        <p className="text-lg text-muted">{winner?.hearts ? 'You want to play' : 'Nobody minds, so let’s have'}</p>
        <p className="font-display text-4xl">
          {winner?.icon} {winner?.title} {winner?.hearts ? <Hearts n={winner.hearts} className="text-3xl" /> : null}
        </p>
        {liked.length > 0 && (
          <ul className="mt-3 flex flex-wrap gap-x-5 gap-y-1 text-lg text-muted">
            {liked.map((g) => (
              <li key={g.id}>
                {g.icon} {g.title} <Hearts n={g.hearts!} />
              </li>
            ))}
          </ul>
        )}
        {act && (
          <button className="mt-3 min-h-11 text-sm text-muted underline hover:text-ink" onClick={() => act('ParlorPickNextBy', 'vote')}>
            Vote again
          </button>
        )}
      </section>
    )
  }
  return (
    <section className="rounded-2xl border border-line bg-surface px-6 py-5" data-testid="vote">
      <h2 className="font-display text-4xl">What shall we play{lobby ? ' first' : ' next'}?</h2>
      <p className="mt-1 text-lg text-muted">Up to three hearts each, on your phones. Nobody sees what you like until they're counted.</p>
      {vote.voters.length > 0 && (
        <ul className="mt-4 flex flex-wrap gap-2 text-xl" aria-label="Who has voted">
          {vote.voters.map((v) => (
            <li key={v.seatId} data-done={v.voted} className={`rounded-full border px-4 py-1.5 ${v.voted ? 'border-accent bg-accent/15' : 'border-line text-muted'}`}>
              {v.voted ? '❤️' : '🤍'} {v.name}
            </li>
          ))}
        </ul>
      )}
      {act && (
        <Button className="mt-5 px-6 py-3 text-lg" variant={left.length === 0 ? 'primary' : 'ghost'} disabled={vote.voters.length === 0} onClick={() => act('ParlorCountHearts', vote.number)}>
          {left.length === 0 ? 'Count the hearts' : `Count the hearts (${left.length} still to vote)`}
        </Button>
      )}
    </section>
  )
}

const Hearts = ({ n, className = '' }: { n: number; className?: string }) => (
  <span className={`whitespace-nowrap tabular-nums ${className}`} aria-label={`${n} ${n === 1 ? 'heart' : 'hearts'}`}>
    ❤️ {n}
  </span>
)

/** The programme on the TV: what has been played and who won it, what's next, and about how long it will all take. */
export function PlanTv({ stage, pace, act }: { stage: ParlorStageView; pace: Pace; act: Act }) {
  const { plan } = stage
  const next = plan?.games.find((g) => g.winners === null)
  const alone = stage.players.length < 2
  return (
    <section className="rounded-2xl border border-line bg-surface px-6 py-5" data-testid="plan">
      <div className="flex flex-wrap items-baseline justify-between gap-3">
        <h2 className="font-display text-4xl">{!plan ? 'How long have you got?' : next ? "Tonight's programme" : 'That was the programme!'}</h2>
        {plan && next && <p className="text-lg text-muted">About {minutes(plan.left)} to go</p>}
      </div>
      {!plan && <p className="mt-1 text-lg text-muted">{act ? "We'll line up games that suit this many people, and change the mood every time." : 'The host is making a programme.'}</p>}
      {plan && plan.games.length > 0 && <PlanList plan={plan} pace={pace} act={act} />}
      {act && (
        <div className="mt-4 flex flex-wrap items-center gap-2">
          {plan && <span className="mr-1 text-sm text-muted">{next ? 'Another line-up, for' : 'Still awake? Another'}</span>}
          {PLAN_MINUTES.map((m) => (
            <Button key={m} variant="ghost" disabled={alone} onClick={() => act('ParlorPlan', m, pace)}>
              {minutes(m)}
            </Button>
          ))}
        </div>
      )}
      {act && alone && <p className="mt-2 text-sm text-muted">Wait for your guests: what you can play depends on how many you are.</p>}
    </section>
  )
}

function PlanList({ plan, pace, act }: { plan: PlanView; pace: Pace; act: Act }) {
  const next = plan.games.find((g) => g.winners === null)
  return (
    <ol className="mt-3 space-y-1 text-xl">
      {plan.games.map((g) => (
        <li key={g.id} data-testid="planned" data-next={g === next} className={`flex items-center gap-3 rounded-lg px-3 py-1.5 ${g === next ? 'bg-accent/10 outline outline-accent' : ''}`}>
          <span className={`min-w-0 flex-1 truncate ${g.winners ? 'text-muted' : ''}`}>
            {g.winners ? '✅' : g.icon} {g.title}
          </span>
          <span className="shrink-0 text-base text-muted">{g.winners ? (g.winners.length > 0 ? `👑 ${listNames(g.winners)}` : 'Played') : `${g.minutes} min`}</span>
          {act && !g.winners && (
            <span className="flex shrink-0">
              <button className="min-h-11 px-2 hover:text-accent" aria-label={`Something else instead of ${g.title}`} title="Something else" onClick={() => act('ParlorSwapPlanned', g.id, pace)}>
                🔄
              </button>
              <button className="min-h-11 px-2 text-base text-muted hover:text-red-300" aria-label={`Take ${g.title} off the programme`} title="Take it off" onClick={() => act('ParlorDropPlanned', g.id)}>
                ✕
              </button>
            </span>
          )}
        </li>
      ))}
    </ol>
  )
}

/** "30 minutes", "1½ hours". */
const minutes = (n: number) => (n < 60 ? `${n} minutes` : n < 70 ? '1 hour' : `${Math.floor(n / 60)}${n % 60 >= 45 ? '¾' : n % 60 >= 25 ? '½' : n % 60 >= 10 ? '¼' : ''} hours`)
