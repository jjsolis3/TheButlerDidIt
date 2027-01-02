import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { CheatHandView, CheatView, ParlorStageView } from '../lib/types'
import { NextHandButton } from './CardPages'
import { capital, cardCount, cheatNews, countOf, handTitle, rankNames } from './cardText'
import { HandOfCards } from './HandOfCards'
import { HintButton } from './HintButton'
import { ParlorClock } from './ParlorClock'
import { PlayingCard } from './PlayingCard'
import { useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/**
 * A player's phone in Cheat (#181): their cards, what they have to say about them, and "Cheat!" for what the others put
 * down. It never says anything about what those really are, not even to whoever put them down: they know.
 */
export function CheatPhone({ stage, game, hand, me, invoke }: { stage: ParlorStageView; game: CheatView; hand: CheatHandView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const [error, setError] = useState<string | null>(null)
  // With the turn they were picked in, so that nothing is left of it the next time.
  const [pick, setPick] = useState<{ turn: number; cards: number[] }>({ turn: -1, cards: [] })
  const mine = game.players.find((p) => p.seatId === me)

  // They may be looking at the TV, or at each other.
  useEffect(() => {
    if (hand.isUp) navigator.vibrate?.(150)
  }, [hand.isUp, hand.turn])

  if (!mine) return null
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, hand.round, ...args).catch((e: Error) => setError(e.message))
  }
  const { claim } = game
  const over = game.stage === 'handOver'
  const timeUp = seconds === 0
  const picked = pick.turn === hand.turn && hand.isUp ? pick.cards : []
  const toggle = (i: number) => setPick({ turn: hand.turn, cards: picked.includes(i) ? picked.filter((x) => x !== i) : picked.length < hand.most ? [...picked, i] : picked })
  const news = cheatNews(game)
  const have = hand.rank === null ? 0 : hand.cards.filter((c) => c[0] === hand.rank).length
  const claimant = game.players.find((p) => p.seatId === claim?.seatId)
  return (
    <section className="space-y-4" data-testid="cheat-phone" data-stage={game.stage} data-up={hand.isUp} data-turn={hand.turn}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">{handTitle(game)}</p>
          <h1 className="font-display text-3xl leading-tight">{hand.isUp ? `Your turn: ${rankNames(game.rank)}` : over && game.wentOut === me ? "You're out of cards!" : news.title}</h1>
          <p className="text-sm text-muted">
            {over
              ? mine.added === 0
                ? news.line
                : `${cardCount(mine.added ?? 0)} left${mine.against !== mine.added ? `, ${mine.against} in all` : ''}.`
              : hand.isUp
                ? have > 0
                  ? `You have ${countOf(have, game.rank)}. Put them down, or something else: you'll say they're ${rankNames(game.rank)}.`
                  : `You have no ${rankNames(game.rank)}. Put down something else, and keep a straight face.`
                : game.stage === 'doubting' && claimant
                  ? claimant.seatId === me
                    ? 'Look innocent…'
                    : `${claimant.name} has ${claimant.count === 0 ? 'no cards' : cardCount(claimant.count)} left. Whoever is wrong takes ${cardCount(game.pile + claim!.count)}.`
                  : news.line}
          </p>
        </div>
        {(game.stage === 'playing' || game.stage === 'doubting') && <ParlorClock seconds={seconds} />}
      </header>

      {game.stage === 'turned' && claim?.cards && (
        <div className="fade-in flex flex-wrap gap-2 rounded-xl border border-line bg-surface p-3 text-2xl" role="group" aria-label="What it was">
          {claim.cards.map((c, i) => (
            <PlayingCard key={i} card={c} />
          ))}
        </div>
      )}

      {/* Keyed on the turn, so a button that has been used is a new one the next time. */}
      {hand.canDoubt && (
        <div key={`doubt-${hand.turn}`} className="grid grid-cols-2 gap-3">
          <Button className="py-5 text-xl" disabled={timeUp} onClick={() => run('CheatDoubt', hand.turn, true)}>
            Cheat!
          </Button>
          <Button className="py-5 text-xl" variant="ghost" disabled={timeUp} onClick={() => run('CheatDoubt', hand.turn, false)}>
            Let it go
          </Button>
        </div>
      )}

      {hand.isUp && (
        <Button className="w-full py-4 text-lg" disabled={picked.length === 0 || timeUp} onClick={() => run('CheatPutDown', hand.turn, picked.map((i) => hand.cards[i]))}>
          {picked.length === 0 ? 'Tap what you put down' : `Say “${capital(countOf(picked.length, game.rank))}”`}
        </Button>
      )}

      {hand.cards.length > 0 && <HandOfCards cards={hand.cards} picked={picked} onTap={hand.isUp && !timeUp ? toggle : undefined} />}

      {!hand.isUp && !over && hand.rank && hand.cards.length > 0 && (
        <p className="text-sm text-muted">
          Next time it's {rankNames(hand.rank)} for you{have > 0 ? `, and you have ${countOf(have, hand.rank)}` : ''}.
        </p>
      )}
      {(hand.isUp || hand.canDoubt) && game.hints && <HintButton key={`hint-${hand.turn}`} ask={() => invoke('CardsHint')} secret />}
      {hand.canGoOn && (
        <Button key={`on-${hand.turn}`} className="w-full text-base" variant="ghost" onClick={() => run('ParlorNext', hand.turn)}>
          Go on
        </Button>
      )}
      {hand.canStartNext && <NextHandButton key={`next-${hand.hand}`} last={game.last} onPress={() => run('NextHand', hand.hand)} />}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}
