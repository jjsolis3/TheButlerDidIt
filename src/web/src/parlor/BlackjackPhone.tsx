import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { BlackjackNightView, BlackjackSeatView, BlackjackTurnView, BlackjackView, ParlorStageView } from '../lib/types'
import { ChipCount, NextHandButton } from './CardPages'
import { BLACKJACK_MOVES, BLACKJACK_RESULTS, count, handTitle, handTotal, houseTitle, isBlackjack, signed } from './cardText'
import { HintButton } from './HintButton'
import { ParlorClock } from './ParlorClock'
import { PlayingCard } from './PlayingCard'
import { useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

const BETS = [10, 25, 50, 100]

/** A player's phone in Blackjack (#165): put chips down, play the hand, see how it went. */
export function BlackjackPhone({ stage, game, turn, me, invoke }: { stage: ParlorStageView; game: BlackjackView; turn: BlackjackTurnView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const [error, setError] = useState<string | null>(null)
  const mine = game.players.find((p) => p.seatId === me)
  if (!mine) return null
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, turn.round, turn.hand, ...args).catch((e: Error) => setError(e.message))
  }
  const settled = game.stage === 'settled'
  const title = turn.canBet
    ? 'Place your bet'
    : game.stage === 'betting'
      ? 'Your bet is in'
      : settled
        ? houseTitle(game)
        : turn.active !== null
          ? mine.hands.length > 1
            ? `Your ${turn.active === 0 ? 'first' : 'second'} hand`
            : 'Hit or stand?'
          : mine.hands.length === 0
            ? 'Sitting this one out'
            : mine.hands.every((h) => h.total > 21)
              ? 'Too many!'
              : isBlackjack(mine.hands)
                ? 'Blackjack!'
                : 'Done! Fingers crossed…'
  return (
    <section className="space-y-5" data-testid="blackjack-phone" data-stage={game.stage}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">{handTitle(game)}</p>
          <h1 className="font-display text-3xl leading-tight lining-nums">{title}</h1>
        </div>
        {!settled && <ParlorClock seconds={seconds} />}
      </header>

      <p className="flex items-baseline justify-between rounded-xl border border-line bg-surface px-4 py-3">
        <span className="text-sm text-muted">Your chips</span>
        <span className="text-2xl">
          <ChipCount n={mine.chips} />
        </span>
      </p>
      {game.night && <NightSoFar night={game.night} mine={mine} />}

      {turn.canBet && <Bet mine={mine} least={turn.leastBet} timeUp={seconds === 0} onBet={(chips) => run('BlackjackBet', chips)} />}
      {game.stage === 'betting' && !turn.canBet && <p className="text-sm text-muted">{count(mine.bet ?? 0)} chips on this hand. The cards come when everyone has bet.</p>}

      {game.stage !== 'betting' && (
        <>
          {mine.hands.map((h, i) => (
            <div key={i} className={`rounded-2xl border p-4 ${turn.active === i ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`} data-testid="my-hand">
              <div className="flex flex-wrap gap-2 text-3xl">
                {h.cards.map((c, j) => (
                  <PlayingCard key={j} card={c} className="fade-in" />
                ))}
              </div>
              <p className="mt-3 flex items-baseline justify-between gap-3">
                <span className="font-display text-3xl lining-nums">{handTotal(h)}</span>
                <span className="text-sm text-muted">
                  {h.result ? `${BLACKJACK_RESULTS[h.result]} · ` : ''}Bet <ChipCount n={h.bet} />
                </span>
              </p>
            </div>
          ))}
          {settled && mine.change !== null && (
            <p className={`font-display text-4xl lining-nums ${mine.change > 0 ? 'text-accent' : 'text-muted'}`} role="status">
              {signed(mine.change)}
            </p>
          )}
          {turn.active !== null && <Moves key={`moves-${turn.hand}`} turn={turn} timeUp={seconds === 0} bet={mine.hands[turn.active].bet} onMove={(move) => run('BlackjackPlay', turn.step, move)} />}
          {turn.active !== null && game.hints && <HintButton key={`hint-${turn.hand}-${turn.step}`} ask={() => invoke('CardsHint')} />}
          <div className="flex items-center gap-3" role="group" aria-label="The house's cards">
            <span className="text-sm text-muted">The house</span>
            <span className="flex gap-1 text-lg">
              {game.house.map((c, i) => (
                <PlayingCard key={i} card={c} />
              ))}
              {!settled && <PlayingCard card={null} />}
            </span>
            {game.houseTotal !== null && <span className="font-display text-xl lining-nums">{game.houseTotal}</span>}
          </div>
        </>
      )}
      {turn.canGoOn && <NextHandButton key={`next-${turn.hand}`} last={game.last} onPress={() => run('NextHand')} />}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}

/** A blackjack night (#196): how they're doing in these ten hands, or how the last ten went. */
function NightSoFar({ night, mine }: { night: BlackjackNightView; mine: BlackjackSeatView }) {
  const last = night.justScored ? night.last.find((p) => p.seatId === mine.seatId) : undefined
  return night.justScored ? (
    <p className={`rounded-xl border px-4 py-3 ${last?.points ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`} data-testid="my-ten-hands">
      {last?.points ? `That's ${last.points} ${last.points === 1 ? 'point' : 'points'} for you, with ${signed(last.won)}!` : 'No points for you this time. The next ten hands start from nothing.'}
    </p>
  ) : (
    <p className="flex items-baseline justify-between text-sm text-muted">
      <span>
        These ten hands: <span className={(mine.soFar ?? 0) > 0 ? 'text-accent' : ''}>{signed(mine.soFar ?? 0)}</span>
      </span>
      <span>{night.toGo === 1 ? 'The score comes after this one' : `${night.toGo} to go`}</span>
    </p>
  )
}

function Bet({ mine, least, timeUp, onBet }: { mine: BlackjackSeatView; least: number; timeUp: boolean; onBet: (chips: number) => void }) {
  const [chips, setChips] = useState(Math.min(Math.max(25, least), mine.chips))
  const choices = [...BETS.filter((n) => n < mine.chips), mine.chips]
  return (
    <div className="space-y-4">
      {mine.onTheHouse && <p className="rounded-xl border border-accent bg-accent/10 px-4 py-3 text-sm">You had run out, so the house gave you {count(mine.chips)} chips to play on with.</p>}
      <div className="grid grid-cols-3 gap-2" role="radiogroup" aria-label="Your bet">
        {choices.map((n) => (
          <label key={n} className={`cursor-pointer rounded-xl border py-4 text-center text-lg has-focus-visible:outline-2 ${chips === n ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
            <input type="radio" name="bet" className="sr-only" checked={chips === n} onChange={() => setChips(n)} />
            {n === mine.chips ? `All ${count(n)}` : count(n)}
          </label>
        ))}
      </div>
      <Button className="w-full py-4 text-lg" disabled={timeUp} onClick={() => onBet(chips)}>
        {timeUp ? 'No more bets' : `Bet ${count(chips)}`}
      </Button>
      <p className="text-xs text-muted">Chips only keep the score. Nobody can buy them, and nobody can cash them in.</p>
    </div>
  )
}

/**
 * The buttons for the hand. They come up where "Bet" was, so they wait a moment: a double tap on that one shouldn't draw a
 * card.
 */
function Moves({ turn, timeUp, bet, onMove }: { turn: BlackjackTurnView; timeUp: boolean; bet: number; onMove: (move: string) => void }) {
  const [ready, setReady] = useState(false)
  useEffect(() => {
    const timer = setTimeout(() => setReady(true), 600)
    return () => clearTimeout(timer)
  }, [])
  return (
    <div className="grid grid-cols-2 gap-3">
      {turn.moves.map((m) => (
        <Button key={m} className="py-5 text-xl" variant={m === 'hit' || m === 'stand' ? 'primary' : 'ghost'} disabled={!ready || timeUp} onClick={() => onMove(m)}>
          {BLACKJACK_MOVES[m]}
          {(m === 'double' || m === 'split') && <span className="ml-2 text-sm opacity-80">(+{count(bet)})</span>}
        </Button>
      ))}
    </div>
  )
}
