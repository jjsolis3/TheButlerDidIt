import { Button } from '../components/ui'
import type { ParlorStageView, PokerSeatView, PokerView } from '../lib/types'
import { ChipCount } from './CardPages'
import { pokerOutcome, pokerStatus } from './cardText'
import { ParlorClock } from './ParlorClock'
import { CardSlot, PlayingCard } from './PlayingCard'
import { RemovePlayer, type Act } from './RemovePlayer'
import { useStepSeconds } from './useStepSeconds'

/**
 * Poker on the TV (#165): the cards on the table, the pot, whose turn it is and what everyone has done. Nobody's own two
 * cards are here until they're shown.
 */
export function PokerTv({ stage, game, act }: { stage: ParlorStageView; game: PokerView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const over = game.stage === 'handOver'
  const up = game.players.find((p) => p.seatId === game.up)
  const outcome = over ? pokerOutcome(game) : null
  const few = game.players.length <= 6 // room for larger cards
  const last = game.hand === game.hands || (over && game.players.filter((p) => p.chips > 0).length < 2)
  return (
    <section data-testid="poker-tv" data-stage={game.stage}>
      <div className="flex flex-wrap items-start justify-between gap-6">
        <div>
          <p className="text-lg text-muted">
            {game.hand === game.hands ? 'The last hand' : `Hand ${game.hand} of ${game.hands}`} · Blinds {game.smallBlind} and {game.bigBlind}
          </p>
          <div role="status">
            <h1 className="font-display text-5xl leading-tight lining-nums">{outcome ? outcome.title : `${up?.name}'s turn`}</h1>
            {outcome?.lines.map((line) => (
              <p key={line} className="text-2xl text-accent">
                {line}
              </p>
            ))}
          </div>
          {over && seconds !== null && (
            <p className="mt-1 text-xl text-muted">
              {last ? 'The scores' : 'The next hand'} in {seconds}
            </p>
          )}
        </div>
        {!over && <ParlorClock seconds={seconds} large />}
      </div>

      <div className="mt-5 flex flex-wrap items-center gap-x-10 gap-y-4">
        <div className={`flex gap-3 ${few ? 'text-6xl' : 'text-4xl'}`} role="group" aria-label="Cards on the table" data-testid="board">
          {[0, 1, 2, 3, 4].map((i) => (game.board[i] ? <PlayingCard key={i} card={game.board[i]} className="fade-in" /> : <CardSlot key={i} />))}
        </div>
        <p>
          <span className="block text-lg text-muted">In the pot</span>
          <ChipCount n={game.pot} className="font-display text-5xl lining-nums" />
        </p>
      </div>

      <ul className={`mt-5 grid gap-3 ${few ? 'grid-cols-2 lg:grid-cols-3' : 'grid-cols-2 lg:grid-cols-4'}`} aria-label="Players">
        {game.players.map((p) => (
          <Seat key={p.seatId} p={p} up={p.seatId === game.up} over={over} few={few} act={act} />
        ))}
      </ul>

      {act && (
        <div className="mt-6 flex flex-wrap gap-4">
          {over ? (
            <Button className="px-6 py-3 text-lg" onClick={() => act('HostNextHand', stage.round, game.hand)}>
              {last ? 'See the scores' : 'Next hand'}
            </Button>
          ) : (
            <Button variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
              {seconds === 0 ? 'Time’s up…' : `Time's up for ${up?.name}`}
            </Button>
          )}
          {!last && (
            <Button variant="ghost" onClick={() => confirm('Make this the last hand? The scores come after it.') && act('PokerLastHand', stage.round)}>
              Make this the last hand
            </Button>
          )}
        </div>
      )}
      {late.length > 0 && <p className="mt-4 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
    </section>
  )
}

function Seat({ p, up, over, few, act }: { p: PokerSeatView; up: boolean; over: boolean; few: boolean; act: Act }) {
  const won = over && p.won > 0
  const gone = !p.inHand || (p.folded && !won)
  return (
    <li
      data-up={up}
      data-testid="poker-seat"
      className={`flex items-center justify-between gap-3 rounded-xl border px-4 py-3 ${up || won ? 'border-accent bg-accent/10' : 'border-line bg-surface'} ${gone ? 'opacity-60' : ''}`}
    >
      <div className="min-w-0">
        <p className="flex items-baseline gap-2 text-xl">
          <span className="truncate">{p.name}</span>
          {p.button && (
            <span className="shrink-0 self-center rounded-full bg-ink px-2 text-sm font-bold text-bg" title="The dealer button">
              D<span className="sr-only">ealer</span>
            </span>
          )}
          <RemovePlayer name={p.name} seatId={p.seatId} act={act} />
        </p>
        <p className="text-lg text-muted">
          <ChipCount n={p.chips} />
        </p>
        <p className={`min-h-7 truncate text-lg first-letter:uppercase ${won ? 'text-accent' : ''}`}>
          {won ? (
            <>Won {p.won.toLocaleString()}</>
          ) : over ? (
            (p.shows ?? pokerStatus(p))
          ) : (
            <>
              {pokerStatus(p)}
              {p.bet > 0 && !p.folded && (
                <>
                  {pokerStatus(p) ? ': ' : 'In for '}
                  {p.bet.toLocaleString()}
                </>
              )}
              {p.away && ' 💤'}
            </>
          )}
        </p>
      </div>
      {p.inHand && (p.cards || !p.folded) && (
        <div className={`flex shrink-0 gap-1 ${few ? 'text-3xl' : 'text-xl'}`}>
          {[0, 1].map((i) => (
            <PlayingCard key={i} card={p.cards?.[i] ?? null} className={p.cards ? 'fade-in' : ''} />
          ))}
        </div>
      )}
    </li>
  )
}
