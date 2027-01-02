import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { EightsHandView, EightsView, ParlorStageView, SuitCode } from '../lib/types'
import { NextHandButton } from './CardPages'
import { cardFace, eightsNews, eightsOutcome, handTitle, SUIT_CODES, suitFace } from './cardText'
import { HandOfCards } from './HandOfCards'
import { HintButton } from './HintButton'
import { ParlorClock } from './ParlorClock'
import { PlayingCard, SuitMark } from './PlayingCard'
import { useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/** A player's phone in Crazy Eights (#181): their cards, and what they can do with them. Tap one, then lay it. */
export function EightsPhone({ stage, game, hand, me, invoke }: { stage: ParlorStageView; game: EightsView; hand: EightsHandView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const [error, setError] = useState<string | null>(null)
  // With the turn it was picked in: what someone was about to lay last time isn't what they want now.
  const [pick, setPick] = useState({ turn: -1, card: -1 })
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
  const over = game.stage === 'handOver'
  const timeUp = seconds === 0
  const picked = pick.turn === hand.turn && hand.isUp ? pick.card : -1
  const card = picked >= 0 ? hand.cards[picked] : null
  const lay = (suit: SuitCode | null) => run('EightsLay', hand.turn, card, suit)
  return (
    <section className="space-y-4" data-testid="eights-phone" data-up={hand.isUp} data-turn={hand.turn}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">{handTitle(game)}</p>
          <h1 className="font-display text-3xl leading-tight">{over ? (game.wentOut === me ? "You're out of cards!" : eightsOutcome(game)) : hand.isUp ? 'Your turn!' : `${game.players.find((p) => p.seatId === game.up)?.name}'s turn`}</h1>
          <p className="text-sm text-muted">
            {over ? (mine.added === 0 ? 'Nothing counts against you.' : `${mine.added} against you${mine.against !== mine.added ? `, ${mine.against} in all` : ''}.`) : hand.drawn ? `You drew the ${cardFace(hand.drawn).name}.` : eightsNews(game)}
          </p>
        </div>
        {!over && <ParlorClock seconds={seconds} />}
      </header>

      {!over && (
        <div className="flex items-center gap-4 rounded-xl border border-line bg-surface px-4 py-3">
          <PlayingCard card={game.top} className="text-2xl" />
          {game.asked ? (
            <p className="flex items-center gap-2 text-lg">
              <SuitMark suit={game.asked} className="text-3xl" /> <span className="first-letter:uppercase">{suitFace(game.asked).name}, or an eight</span>
            </p>
          ) : (
            <p className="text-sm text-muted">The card to match: same suit, same rank, or an eight.</p>
          )}
        </div>
      )}

      {hand.cards.length > 0 && (
        <HandOfCards cards={hand.cards} picked={picked < 0 ? [] : [picked]} fits={(c) => hand.fits.includes(c)} onTap={hand.isUp && !timeUp ? (i) => setPick({ turn: hand.turn, card: i === picked ? -1 : i }) : undefined} />
      )}

      {hand.isUp && (
        <div className="space-y-3">
          {card?.[0] === '8' ? (
            <div role="group" aria-label="Which suit is next?">
              <p className="mb-2 font-semibold">Lay it, and ask for…</p>
              <div className="grid grid-cols-4 gap-2">
                {SUIT_CODES.map((s) => (
                  <Button key={s} className="px-0 py-3" variant="ghost" disabled={timeUp} onClick={() => lay(s)}>
                    <SuitMark suit={s} className="text-3xl" />
                  </Button>
                ))}
              </div>
            </div>
          ) : (
            <Button className="w-full py-4 text-lg" disabled={!card || timeUp} onClick={() => lay(null)}>
              {card ? `Lay the ${cardFace(card).name}` : hand.fits.length > 0 ? 'Tap a card to lay' : 'Nothing fits'}
            </Button>
          )}
          <Button className="w-full text-base" variant={hand.fits.length === 0 ? 'primary' : 'ghost'} disabled={timeUp} onClick={() => run('EightsDraw', hand.turn)}>
            {hand.canDraw ? 'Draw a card' : hand.drawn ? 'Keep it, and pass' : 'Pass'}
          </Button>
          {game.hints && <HintButton key={`hint-${hand.turn}`} ask={() => invoke('CardsHint')} secret />}
        </div>
      )}
      {hand.canGoOn && <NextHandButton key={`next-${hand.hand}`} last={game.last} onPress={() => run('NextHand', hand.hand)} />}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}
