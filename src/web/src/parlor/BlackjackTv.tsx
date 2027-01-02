import { Button } from '../components/ui'
import type { BlackjackSeatView, BlackjackView, ParlorStageView } from '../lib/types'
import { Latecomers, TenHands } from './CardNight'
import { BotMark, ChipCount, HostButtons } from './CardPages'
import { BLACKJACK_RESULTS, count, handTitle, handTotal, houseTitle, isBlackjack, signed } from './cardText'
import { ParlorClock } from './ParlorClock'
import { PlayingCard } from './PlayingCard'
import { RemovePlayer, type Act } from './RemovePlayer'
import { useStepSeconds } from './useStepSeconds'

/**
 * Blackjack on the TV (#165): the house's cards, and everyone's own around them. All but the house's second card are face
 * up, so the whole room can groan along.
 */
export function BlackjackTv({ stage, game, act }: { stage: ParlorStageView; game: BlackjackView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const settled = game.stage === 'settled'
  const betting = game.stage === 'betting'
  const few = game.players.length <= 6 // room for larger cards
  const waitingFor = game.players.filter((p) => !p.done).length
  return (
    <section data-testid="blackjack-tv" data-stage={game.stage}>
      <div className="flex flex-wrap items-start justify-between gap-6">
        <div>
          <p className="text-lg text-muted">
            {handTitle(game)} · {game.decks} decks{game.cardsLeft > 0 && `, ${count(game.cardsLeft)} cards left in the shoe`}
            {game.night && ` · ${game.night.toGo === 1 ? 'The score comes after this hand' : `The next score in ${game.night.toGo} hands`}`}
          </p>
          <div role="status">
            <h1 className="font-display text-5xl leading-tight lining-nums">{betting ? 'Place your bets!' : settled ? houseTitle(game) : 'Hit or stand?'}</h1>
          </div>
          <p className="mt-1 text-xl text-muted">
            {betting
              ? 'On your phone, all at once. You play against the house, not each other.'
              : settled
                ? seconds !== null
                  ? `${game.last ? 'The scores' : 'The next hand'} in ${seconds}`
                  : ''
                : 'As close to 21 as you dare, and not over. The house draws until it has 17.'}
          </p>
        </div>
        {/* Beside the title, so that a table of twelve still fits on a small TV. */}
        {!betting && (
          <div className="flex items-center gap-5" aria-label="The house's cards" role="group">
            <p className="font-display text-2xl text-muted">The house</p>
            <div className="flex text-4xl">
              {game.house.map((c, i) => (
                <PlayingCard key={i} card={c} className={`fade-in ${i === 0 ? 'mr-2' : i > 1 ? '-ml-[1.2em]' : ''}`} />
              ))}
              {!settled && <PlayingCard card={null} />}
            </div>
            {game.houseTotal !== null && <p className="font-display text-5xl lining-nums">{game.houseTotal}</p>}
          </div>
        )}
        {!settled && <ParlorClock seconds={seconds} large />}
      </div>

      {game.night?.justScored && <TenHands night={game.night} />}

      <ul className={`mt-6 grid gap-3 ${few ? 'grid-cols-2 lg:grid-cols-3' : 'grid-cols-2 lg:grid-cols-4'}`} aria-label="Players">
        {game.players.map((p) => (
          <Seat key={p.seatId} p={p} game={game} few={few} act={act} />
        ))}
      </ul>

      {act && (
        <HostButtons stage={stage} game={game} over={settled} act={act}>
          <Button variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0}>
            {seconds === 0 ? 'Time’s up…' : betting ? `Deal now (${waitingFor} still to bet)` : `Call time (${waitingFor} still playing)`}
          </Button>
        </HostButtons>
      )}
      <Latecomers stage={stage} open={game.night && !game.last} />
    </section>
  )
}

function Seat({ p, game, few, act }: { p: BlackjackSeatView; game: BlackjackView; few: boolean; act: Act }) {
  const betting = game.stage === 'betting'
  const settled = game.stage === 'settled'
  const ahead = settled && (p.change ?? 0) > 0
  const bust = p.hands.length > 0 && p.hands.every((h) => h.total > 21)
  return (
    <li data-done={p.done} data-testid="blackjack-seat" className={`rounded-xl border px-4 py-3 ${p.resting ? 'opacity-60' : ''} ${ahead || (!settled && p.done && p.bet !== null && !bust) ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
      <p className="flex items-baseline justify-between gap-3 text-xl">
        <span className="min-w-0 truncate">
          {p.name}
          {p.bot ? <BotMark /> : <RemovePlayer name={p.name} seatId={p.seatId} act={act} />}
        </span>
        <span className="shrink-0">
          {p.soFar !== null && p.soFar !== 0 && <span className={`mr-3 text-base tabular-nums ${p.soFar > 0 ? 'text-accent' : 'text-muted'}`}>{signed(p.soFar)}</span>}
          <ChipCount n={p.chips} className="text-muted" />
        </span>
      </p>
      {betting || p.hands.length === 0 ? (
        <p className="mt-1 text-lg text-muted">
          {p.resting ? 'Stepped away' : betting ? p.bet !== null ? <>Bet <ChipCount n={p.bet} className="text-ink" /></> : p.onTheHouse ? 'A few chips from the house…' : p.bot ? 'Bets when you all have' : 'Thinking…' : 'Sitting this one out'}
        </p>
      ) : (
        p.hands.map((h, i) => (
          <div key={i} className="mt-2 flex items-center justify-between gap-3">
            <div className={`flex min-w-0 ${few ? 'text-3xl' : 'text-xl'}`}>
              {h.cards.map((c, j) => (
                // Overlapping from the third on, so that a long hand still fits.
                <PlayingCard key={j} card={c} className={`fade-in ${j > 0 ? (h.cards.length > 2 ? '-ml-[1.4em]' : 'ml-1') : ''}`} />
              ))}
            </div>
            <p className="shrink-0 text-right leading-tight">
              <span className={`font-display block lining-nums ${few ? 'text-4xl' : 'text-3xl'} ${h.total > 21 ? 'text-red-300' : ''}`}>{handTotal(h)}</span>
              <span className={`text-base ${ahead ? 'text-accent' : 'text-muted'}`}>{h.result ? `${BLACKJACK_RESULTS[h.result]}${p.hands.length === 1 ? ` ${signed(p.change ?? 0)}` : ''}` : h.total > 21 ? 'Too many' : isBlackjack(p.hands) ? 'Blackjack!' : h.done ? 'Done' : <ChipCount n={h.bet} />}</span>
            </p>
          </div>
        ))
      )}
      {settled && p.change !== null && p.hands.length > 1 && <p className={`mt-1 text-right text-lg tabular-nums ${ahead ? 'text-accent' : 'text-muted'}`}>{signed(p.change)}</p>}
    </li>
  )
}
