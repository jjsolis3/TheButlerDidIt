import { Button } from '../components/ui'
import type { EightsView, ParlorStageView } from '../lib/types'
import { LastHandButton } from './CardPages'
import { CardSeats } from './CardSeats'
import { eightsNews, eightsOutcome, handTitle, suitFace } from './cardText'
import { ParlorClock } from './ParlorClock'
import { CardSlot, PlayingCard, SuitMark } from './PlayingCard'
import type { Act } from './RemovePlayer'
import { useStepSeconds } from './useStepSeconds'

/** Crazy Eights on the TV (#181): the card to match, whose turn it is, and how many cards everyone still has. */
export function EightsTv({ stage, game, act }: { stage: ParlorStageView; game: EightsView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const over = game.stage === 'handOver'
  const up = game.players.find((p) => p.seatId === game.up)
  return (
    <section data-testid="eights-tv" data-stage={game.stage}>
      <div className="flex flex-wrap items-start justify-between gap-6">
        <div>
          <p className="text-lg text-muted">{handTitle(game)}</p>
          <div role="status">
            <h1 className="font-display text-5xl leading-tight">{over ? eightsOutcome(game) : `${up?.name}'s turn`}</h1>
            <p className="text-2xl text-muted">{over ? 'What you have left counts against you: 50 for an eight, 10 for a picture, 1 for an ace.' : eightsNews(game)}</p>
          </div>
          {over && seconds !== null && (
            <p className="mt-1 text-xl text-muted">
              {game.last ? 'The scores' : 'The next hand'} in {seconds}
            </p>
          )}
        </div>
        {!over && <ParlorClock seconds={seconds} large />}
      </div>

      {!over && (
        <div className="mt-5 flex flex-wrap items-center gap-x-10 gap-y-4">
          <div className="text-6xl" role="group" aria-label="The card to match" data-testid="top-card">
            <PlayingCard key={`${game.top}-${game.lastPlay?.seatId}`} card={game.top} className="fade-in" />
          </div>
          {game.asked && (
            <p className="fade-in flex items-center gap-4 rounded-2xl border border-accent bg-accent/10 px-6 py-4" data-testid="asked">
              <SuitMark suit={game.asked} className="text-6xl" />
              <span className="font-display text-4xl first-letter:uppercase">{suitFace(game.asked).name}, please</span>
            </p>
          )}
          <div className="flex items-center gap-4 text-4xl">
            {game.stock > 0 ? <PlayingCard card={null} /> : <CardSlot />}
            <span className="text-lg text-muted">
              {game.stock} to draw from
              {game.stock === 0 && <span className="block">The pile is shuffled when somebody needs it</span>}
            </span>
          </div>
        </div>
      )}

      <CardSeats players={game.players} up={game.up} first={over ? game.wentOut : null} unit="point" act={act} status={(p) => (p.seatId === game.up && game.hasDrawn ? 'Drew a card…' : '')} />

      {act && (
        <div className="mt-6 flex flex-wrap gap-4">
          {over ? (
            <Button className="px-6 py-3 text-lg" onClick={() => act('HostNextHand', stage.round, game.hand)}>
              {game.last ? 'See the scores' : 'Next hand'}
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
