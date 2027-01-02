import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { ParlorStageView, PokerCardsView, PokerMove, PokerSeatView, PokerView } from '../lib/types'
import { Blinds } from './CardNight'
import { ChipCount, NextHandButton } from './CardPages'
import { count, handTitle, knockoutLine, pokerOutcome } from './cardText'
import { HintButton } from './HintButton'
import { ParlorClock } from './ParlorClock'
import { CardSlot, PlayingCard } from './PlayingCard'
import { useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/** How long the cards stay open before they turn themselves over again. */
const PEEK_MS = 6000

/** A player's phone in Poker (#165): their two cards, face down until they look, and what they can do when it's their turn. */
export function PokerPhone({ stage, game, cards, me, invoke }: { stage: ParlorStageView; game: PokerView; cards: PokerCardsView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const [error, setError] = useState<string | null>(null)
  const mine = game.players.find((p) => p.seatId === me)
  const over = game.stage === 'handOver'

  // They may be looking at the TV, or at each other.
  useEffect(() => {
    if (cards.isUp) navigator.vibrate?.(150)
  }, [cards.isUp, cards.turn])

  if (!mine) return null
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, cards.round, ...args).catch((e: Error) => setError(e.message))
  }
  const up = game.players.find((p) => p.seatId === game.up)
  const outcome = over ? pokerOutcome(game) : null
  const out = cards.cards.length === 0
  return (
    <section className="space-y-5" data-testid="poker-phone" data-up={cards.isUp} data-turn={cards.turn}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">{handTitle(game)}</p>
          <h1 className="font-display text-3xl leading-tight lining-nums">{outcome ? (mine.won > 0 ? `You won ${count(mine.won)}!` : outcome.title) : cards.isUp ? 'Your turn!' : `${up?.name}'s turn`}</h1>
          {outcome?.lines.map((line) => (
            <p key={line} className="text-sm text-muted">
              {line}
            </p>
          ))}
          {game.night?.knockouts.map((k) => (
            <p key={k.name} className="text-sm">
              💥 {knockoutLine(k)}
            </p>
          ))}
        </div>
        {!over && <ParlorClock seconds={seconds} />}
      </header>

      {game.night && (
        <p className="text-sm text-muted">
          <Blinds stage={stage} game={game} />
        </p>
      )}

      {out ? (
        // At a poker night their place at the table says it, and whether they can come back.
        !game.night && <p className="rounded-xl border border-line bg-surface px-4 py-3 text-muted">You're out of chips, so you're out of this game. Watch the faces on the others!</p>
      ) : (
        // Keyed on the hand, so new cards always start face down. Each key here says what it's for: two neighbours with the
        // same one, like hand 3 and turn 3, and React leaves old ones on the page (#172).
        <OwnCards key={`cards-${cards.hand}`} cards={cards} folded={mine.folded} />
      )}

      <dl className="grid grid-cols-2 gap-3">
        <div className="rounded-xl border border-line bg-surface px-4 py-2">
          <dt className="text-sm text-muted">Your chips</dt>
          <dd className="text-2xl">
            <ChipCount n={mine.chips} />
          </dd>
        </div>
        <div className="rounded-xl border border-line bg-surface px-4 py-2">
          <dt className="text-sm text-muted">In the pot</dt>
          <dd className="text-2xl">
            <ChipCount n={game.pot} />
          </dd>
        </div>
      </dl>

      {/* Keyed on the turn: what someone was about to raise last time isn't what they want now. */}
      {cards.isUp && <Turn key={`turn-${cards.turn}`} game={game} mine={mine} cards={cards} timeUp={seconds === 0} onMove={(move, to) => run('PokerPlay', cards.turn, move, to)} />}
      {cards.isUp && game.hints && <HintButton key={`hint-${cards.turn}`} ask={() => invoke('CardsHint')} secret />}
      {!over && mine.folded && !out && <p className="text-sm text-muted">You folded this one. You're back in the next hand.</p>}
      {!over && mine.allIn && <p className="text-sm text-muted">You're all in. Nothing left to do but hope.</p>}

      <div className="flex justify-between text-2xl" role="group" aria-label="Cards on the table">
        {[0, 1, 2, 3, 4].map((i) => (game.board[i] ? <PlayingCard key={i} card={game.board[i]} /> : <CardSlot key={i} />))}
      </div>

      {cards.canShow && (
        <Button className="w-full text-base" variant="ghost" onClick={() => run('PokerShow', cards.hand)}>
          Show everyone my cards
        </Button>
      )}
      {cards.canGoOn && <NextHandButton key={`next-${cards.hand}`} last={game.last} onPress={() => run('NextHand', cards.hand)} />}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}

/** Two cards, and what they make with the ones on the table. People sit side by side, so they're face down until tapped. */
function OwnCards({ cards, folded }: { cards: PokerCardsView; folded: boolean }) {
  const [open, setOpen] = useState(false)
  useEffect(() => {
    if (!open) return
    const timer = setTimeout(() => setOpen(false), PEEK_MS)
    return () => clearTimeout(timer)
  }, [open])
  return (
    <button
      onClick={() => setOpen(!open)}
      aria-expanded={open}
      data-testid="own-cards"
      className={`flex w-full items-center gap-4 rounded-2xl border border-line bg-surface p-4 text-left hover:border-accent ${folded ? 'opacity-60' : ''}`}
    >
      <span className="flex gap-2 text-4xl">
        {cards.cards.map((c, i) => (
          <PlayingCard key={i} card={open ? c : null} />
        ))}
      </span>
      <span className="min-w-0">
        <span className="block font-semibold">{open ? (cards.makes ? `You have ${cards.makes}` : 'Your cards') : 'Tap to look'}</span>
        <span className="block text-sm text-muted">{open ? 'Tap to hide them' : "Don't let anyone see"}</span>
      </span>
    </button>
  )
}

function Turn({ game, mine, cards, timeUp, onMove }: { game: PokerView; mine: PokerSeatView; cards: PokerCardsView; timeUp: boolean; onMove: (move: PokerMove, to: number) => void }) {
  const { toCall, raiseFrom: least, raiseTo: most } = cards
  const canRaise = least !== null && most !== null
  return (
    <div className="space-y-3">
      <div className={toCall > 0 ? 'grid grid-cols-2 gap-3' : ''}>
        {/* Nobody would fold when staying in is free, so that button isn't there to hit by mistake. */}
        {toCall > 0 && (
          <Button className="py-4 text-lg" variant="ghost" disabled={timeUp} onClick={() => onMove('fold', 0)}>
            Fold
          </Button>
        )}
        <Button className={`py-4 text-lg ${toCall > 0 ? '' : 'w-full'}`} disabled={timeUp} onClick={() => onMove(toCall > 0 ? 'call' : 'check', 0)}>
          {toCall === 0 ? 'Check' : toCall === mine.chips ? `All in: ${count(toCall)}` : `Call ${count(toCall)}`}
        </Button>
      </div>
      {canRaise && <Raise game={game} bet={mine.bet + toCall} toCall={toCall} least={least} most={most} timeUp={timeUp} onRaise={(to) => onMove('raise', to)} />}
    </div>
  )
}

/** How much to raise to. The slider goes up in big blinds, and its end is always exactly everything. */
function Raise({ game, bet, toCall, least, most, timeUp, onRaise }: { game: PokerView; bet: number; toCall: number; least: number; most: number; timeUp: boolean; onRaise: (to: number) => void }) {
  const steps = Math.ceil((most - least) / game.bigBlind)
  const amount = (i: number) => Math.min(least + i * game.bigBlind, most)
  const [to, setTo] = useState(least)
  // A raise by the pot: what's in it once you've called, on top of the bet.
  const byPot = (share: number) => Math.min(Math.max(bet + Math.round((game.pot + toCall) * share), least), most)
  const quick = [
    { label: 'Least', to: least },
    { label: 'Half the pot', to: byPot(0.5) },
    { label: 'The pot', to: byPot(1) },
    { label: 'All in', to: most },
  ].filter((q, i, all) => all.findIndex((x) => x.to === q.to) === i || q.label === 'All in')
  return (
    <div className="space-y-3 rounded-2xl border border-line bg-surface p-4">
      {steps > 0 && (
        <>
          <div className="grid grid-cols-4 gap-2">
            {quick.map((q) => (
              <button key={q.label} onClick={() => setTo(q.to)} className={`min-h-11 rounded-lg border px-1 text-xs ${to === q.to ? 'border-accent bg-accent/10' : 'border-line'}`}>
                {q.label}
              </button>
            ))}
          </div>
          <input
            type="range"
            className="w-full accent-accent"
            min={0}
            max={steps}
            value={to === most ? steps : Math.round((to - least) / game.bigBlind)}
            onChange={(e) => setTo(amount(Number(e.target.value)))}
            aria-label="How much to raise to"
            aria-valuetext={`${count(to)} chips`}
          />
        </>
      )}
      <Button className="w-full py-3 text-base" variant="ghost" disabled={timeUp} onClick={() => onRaise(to)}>
        {to === most ? `All in: ${count(to)}` : bet > 0 ? `Raise to ${count(to)}` : `Bet ${count(to)}`}
      </Button>
    </div>
  )
}
