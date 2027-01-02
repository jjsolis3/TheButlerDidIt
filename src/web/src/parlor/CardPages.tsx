import { useEffect, useState, type ReactNode } from 'react'
import { Button } from '../components/ui'
import type { BlackjackView, CheatView, EightsView, ParlorStageView, PokerView } from '../lib/types'
import { BreakButton } from './CardNight'
import { cardCount, count, listNames, ordinal } from './cardText'
import type { Act } from './RemovePlayer'

/** A number of chips, with a chip. */
export const ChipCount = ({ n, className = '' }: { n: number; className?: string }) => (
  <span className={`inline-flex items-center gap-[0.35em] whitespace-nowrap tabular-nums ${className}`}>
    <span aria-hidden className="inline-block size-[0.8em] rounded-full bg-accent shadow-[inset_0_0_0_0.14em_var(--theme-accent),inset_0_0_0_0.22em_var(--theme-bg)]" />
    {count(n)}
    <span className="sr-only"> chips</span>
  </span>
)

/**
 * On to the next hand, from a phone. It can't be pressed right away: it appears where the last button was, and a double
 * tap there would skip how the hand went.
 */
export function NextHandButton({ last, onPress }: { last: boolean; onPress: () => void }) {
  const [ready, setReady] = useState(false)
  useEffect(() => {
    const timer = setTimeout(() => setReady(true), 1500)
    return () => clearTimeout(timer)
  }, [])
  return (
    <Button className="w-full text-base" variant="ghost" disabled={!ready} onClick={onPress}>
      {last ? 'See the scores' : 'Next hand'}
    </Button>
  )
}

/** The host has had enough: the hand that's being played is the last. */
export function LastHandButton({ round, act }: { round: number; act: NonNullable<Act> }) {
  return (
    <Button variant="ghost" onClick={() => confirm('Make this the last hand? The scores come after it.') && act('HostLastHand', round)}>
      Make this the last hand
    </Button>
  )
}

/**
 * What the host can do at a card table: deal the next hand once this one is `over`, have a break, and call the last hand.
 * `children` is for while it's being played.
 */
export function HostButtons({ stage, game, over, act, children }: { stage: ParlorStageView; game: BlackjackView | PokerView | EightsView | CheatView; over: boolean; act: NonNullable<Act>; children: ReactNode }) {
  const pause = stage.break?.on ? stage.break : null
  return (
    <div className="mt-6 flex flex-wrap gap-4">
      {!over
        ? children
        : // With everybody away there's nobody to deal to.
          !pause?.nobody && (
            <Button className="px-6 py-3 text-lg" onClick={() => act('HostNextHand', stage.round, game.hand)}>
              {game.last ? 'See the scores' : pause ? 'Everybody back? Next hand' : 'Next hand'}
            </Button>
          )}
      {!game.last && <BreakButton stage={stage} over={over} act={act} />}
      {!game.last && <LastHandButton round={stage.round} act={act} />}
    </div>
  )
}

/** Beside the name of somebody the app plays for (#181). */
export const BotMark = () => (
  <span role="img" aria-label="played by the app" title="The app plays for this chair" className="ml-1.5 text-[0.8em]">
    🤖
  </span>
)

/**
 * How a card game ended: the most chips, or the fewest cards or points left, and what each place is worth to the evening.
 * After a whole night of it (#196): who won the tournament, or the most points at blackjack.
 */
export function CardGameResult({ game, me }: { game: BlackjackView | PokerView | EightsView | CheatView; me?: string }) {
  const poker = 'board' in game && game.night !== null
  const blackjack = 'decks' in game && game.night !== null
  const chips = 'board' in game || 'decks' in game
  const players = game.players
    .map((p) =>
      'chips' in p
        ? // In a tournament everybody else has nothing left: how long they lasted is what counts.
          { ...p, rank: 'place' in p && p.place !== null ? p.place : -p.chips, has: 'place' in p && p.place !== null ? ordinal(p.place) : <ChipCount n={p.chips} /> }
        : { ...p, rank: p.against, has: 'top' in game ? `${count(p.against)} ${p.against === 1 ? 'point' : 'points'} left` : `${cardCount(p.against)} left` },
    )
    // At a poker night somebody with a lot of knockouts can have more points than whoever came in before them.
    .sort((a, b) => (poker ? 0 : (b.points ?? 0) - (a.points ?? 0)) || a.rank - b.rank)
  const [best] = players
  const first = players.filter((p) => (poker ? p.rank === best.rank : blackjack ? !!p.points && p.points === best.points : p.points === 3)).map((p) => p.name)
  const wins = poker ? 'wins the poker night!' : blackjack ? 'wins the night!' : 'takes the table!'
  return (
    <section className="mb-8 space-y-4" data-testid="cards-result">
      <h2 className="font-display text-3xl">{first.length === 0 ? (blackjack ? 'The house wins the night!' : 'The table is empty!') : first.length > 1 ? `${listNames(first)} tie for first!` : `${first[0]} ${wins}`}</h2>
      <ul className="space-y-1 text-lg">
        {players.map((p) => (
          <li key={p.seatId} className="flex items-baseline justify-between gap-4 rounded-lg border border-line bg-surface px-4 py-2">
            <span className="min-w-0 flex-1 truncate">
              {p.name}
              {p.bot && <BotMark />}
              {p.seatId === me && ' (you)'}
            </span>
            <span className="text-muted tabular-nums">{p.has}</span>
            <span className={`w-10 text-right tabular-nums ${p.points && !p.bot ? 'text-accent' : 'text-muted'}`}>{p.bot ? '–' : `+${p.points ?? 0}`}</span>
          </li>
        ))}
      </ul>
      <p className="text-sm text-muted">
        {poker
          ? 'The first three places are worth 10, 6 and 3 points, except for whoever is last, and everybody you knocked out is worth one more. '
          : blackjack
            ? 'Every ten hands, whoever had won the most got 3, 2 and 1 points. '
            : 'The first three places are worth 3, 2 and 1 points, except for whoever is last. '}
        {players.some((p) => p.bot) && 'A bot takes a place, but no points. '}
        {chips && 'The chips stay here: the next game starts afresh.'}
      </p>
    </section>
  )
}
