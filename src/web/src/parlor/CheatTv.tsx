import { Button } from '../components/ui'
import type { CheatView, ParlorStageView } from '../lib/types'
import { LastHandButton } from './CardPages'
import { CardSeats } from './CardSeats'
import { cardCount, cheatNews, handTitle } from './cardText'
import { ParlorClock } from './ParlorClock'
import { CardSlot, PlayingCard } from './PlayingCard'
import type { Act } from './RemovePlayer'
import { useStepSeconds } from './useStepSeconds'

/** Cheat on the TV (#181): what somebody says they've put down, the pile it's for, and the truth once it's been turned over. */
export function CheatTv({ stage, game, act }: { stage: ParlorStageView; game: CheatView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const { claim } = game
  const over = game.stage === 'handOver'
  const turned = game.stage === 'turned'
  const up = game.players.find((p) => p.seatId === game.up)
  const waitingFor = game.players.filter((p) => !p.done)
  const { title, line } = cheatNews(game)
  return (
    <section data-testid="cheat-tv" data-stage={game.stage}>
      <div className="flex flex-wrap items-start justify-between gap-6">
        <div>
          <p className="text-lg text-muted">{handTitle(game)}</p>
          <div role="status">
            <h1 className={`font-display text-5xl leading-tight ${turned && !claim?.true ? 'text-red-300' : ''}`}>{title}</h1>
            <p className="min-h-8 text-2xl text-muted">{line}</p>
          </div>
          {over && seconds !== null && (
            <p className="mt-1 text-xl text-muted">
              {game.last ? 'The scores' : 'The next hand'} in {seconds}
            </p>
          )}
        </div>
        {(game.stage === 'playing' || game.stage === 'doubting') && <ParlorClock seconds={seconds} large />}
      </div>

      {!over && (
        // The same height with and without cards on it, so that the players below don't jump around all evening.
        <div className="mt-5 flex min-h-[13.5rem] flex-wrap items-center gap-x-12 gap-y-4">
          <div className="flex items-center gap-4 text-5xl" data-testid="pile" data-count={game.pile}>
            {game.pile > 0 ? <PlayingCard card={null} /> : <CardSlot />}
            <span className="text-xl text-muted">{game.pile > 0 ? `${cardCount(game.pile)} in the pile` : turned ? 'All gone' : 'No pile yet'}</span>
          </div>
          {claim && (
            <div key={`${game.turn}-${turned}`} className="fade-in flex text-6xl" role="group" aria-label={turned ? 'What it was' : 'What was put down'} data-testid="claim">
              {Array.from({ length: claim.count }, (_, i) => (
                <PlayingCard key={i} card={claim.cards?.[i] ?? null} className={i > 0 ? (claim.count > 4 ? '-ml-[1.5em]' : 'ml-3') : ''} />
              ))}
            </div>
          )}
        </div>
      )}

      <CardSeats
        players={game.players}
        up={game.stage === 'playing' ? game.up : (claim?.seatId ?? null)}
        first={over ? game.wentOut : null}
        unit="card"
        act={act}
        status={(p) => (game.stage !== 'doubting' || p.bot ? '' : p.seatId === claim?.seatId ? 'Looks innocent' : p.away ? '' : p.done ? 'Lets it go' : 'Thinking…')}
      />

      {act && (
        <div className="mt-6 flex flex-wrap gap-4">
          {over ? (
            <Button className="px-6 py-3 text-lg" onClick={() => act('HostNextHand', stage.round, game.hand)}>
              {game.last ? 'See the scores' : 'Next hand'}
            </Button>
          ) : turned ? (
            <Button className="px-6 py-3 text-lg" onClick={() => act('ParlorHostNext', stage.round, game.turn)}>
              Go on
            </Button>
          ) : game.stage === 'doubting' ? (
            <Button variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0 || waitingFor.length === 0}>
              {seconds === 0 || waitingFor.length === 0 ? 'Nobody else?' : `Go on without ${waitingFor.length === 1 ? waitingFor[0].name : `the other ${waitingFor.length}`}`}
            </Button>
          ) : (
            <Button variant="ghost" onClick={() => act('ParlorCallTime')} disabled={seconds === 0 || up?.bot}>
              {seconds === 0 ? 'Time’s up…' : up?.bot ? `${up.name} is thinking…` : `Time's up for ${up?.name}`}
            </Button>
          )}
          {!game.last && <LastHandButton round={stage.round} act={act} />}
        </div>
      )}
      {late.length > 0 && <p className="mt-4 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
    </section>
  )
}
