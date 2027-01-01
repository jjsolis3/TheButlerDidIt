import { useState } from 'react'
import { Button, ErrorText, inputClass } from '../components/ui'
import type { ButlerPartView, ButlerView, DoorKind, ParlorStageView } from '../lib/types'
import { DoorBoard } from './ButlerPages'
import { clueText, doorClass, giver, openers, pointingAt, sideText, STOP } from './butlerText'
import { savedDraft, saveDraft } from './drafts'
import { ParlorClock } from './ParlorClock'
import { SideName } from './SlipPages'
import { useHandInOnTime, useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>
type Props = { code: string; stage: ParlorStageView; game: ButlerView; part: ButlerPartView; me: string; invoke: Invoke }

/**
 * A player's phone in Mind the Butler (#166). Whoever gives the clues has the floor plan, covered until they tap it:
 * their team is sitting next to them. The others point at doors, and open one once enough of them agree. Two or three
 * players do both, in turn.
 */
export function ButlerPhone({ code, stage, game, part, me, invoke }: Props) {
  const seconds = useStepSeconds(stage)
  const mine = game.sides.findIndex((s) => s.seats.some((x) => x.seatId === me))
  const clue = game.stage === 'opening' ? game.clues.at(-1) : undefined
  const speaker = giver(game, game.up)
  const title =
    game.stage === 'choosing'
      ? part.asked
        ? 'Will you give the clues?'
        : `You're with the ${game.sides[mine].name}`
      : part.role === 'hints'
        ? clue
          ? 'Not a word now!'
          : 'Give a clue!'
        : part.role === 'opens'
          ? clue
            ? clueText(clue)
            : `${speaker} is thinking…`
          : `The ${game.sides[game.up].name}' turn`
  return (
    <section className="space-y-5" data-testid="butler-phone" data-role={part.role}>
      <header className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <p className={`text-xs font-semibold tracking-widest uppercase ${sideText(mine)}`}>
            {game.together ? `${game.turnsLeft} ${game.turnsLeft === 1 ? 'clue' : 'clues'} left` : <SideName side={{ name: game.sides[mine].name, team: true }} />}
          </p>
          <h1 className="font-display text-3xl leading-tight break-words">{title}</h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      {game.stage === 'choosing' && <Asked game={game} part={part} mine={mine} invoke={invoke} />}
      {game.stage === 'clue' && part.role === 'hints' && (
        // Keyed on the turn: a clue half typed never ends up in the next one.
        <GiveClue key={game.turn} draftKey={`butler:${code}:${part.round}:${game.turn}`} game={game} part={part} timeUp={seconds === 0} invoke={invoke} />
      )}
      {clue && part.role === 'hints' && (
        <p className="text-muted">
          You said “{clueText(clue)}”. {openers(game).map((s) => s.name).join(', ')} {openers(game).length === 1 ? 'is' : 'are'} looking. Keep a straight face!
        </p>
      )}
      {clue && part.role === 'opens' && <PickDoor game={game} part={part} me={me} timeUp={seconds === 0} invoke={invoke} />}
      {part.plan.length > 0 && <FloorPlan game={game} part={part} mine={mine} />}
      {game.stage !== 'choosing' && part.plan.length === 0 && !(clue && part.role === 'opens') && (
        <>
          <p className="text-sm text-muted">
            {part.role === 'waits' ? (clue ? `Their clue is “${clueText(clue)}”. Don't help them!` : 'They’re thinking of a clue.') : 'One word, and how many doors it’s about. Then it’s up to you.'}
          </p>
          <DoorBoard game={game} size="small" />
        </>
      )}
    </section>
  )
}

/** Runs what the player taps, and shows what went wrong. */
function useRun(invoke: Invoke) {
  const [error, setError] = useState<string | null>(null)
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, ...args).catch((e: Error) => setError(e.message))
  }
  return { error, run }
}

/** Before the round: whoever is asked says yes or no. The floor plan comes with the yes, so a no costs nothing. */
function Asked({ game, part, mine, invoke }: Pick<Props, 'game' | 'part' | 'invoke'> & { mine: number }) {
  const { error, run } = useRun(invoke)
  if (!part.asked)
    return (
      <p className="text-muted">
        {part.plan.length > 0
          ? 'Have a look at the floor plan while the other team makes up its mind.'
          : game.sides[mine].ready
            ? `${giver(game, mine)} gives your clues. You find the doors.`
            : `${giver(game, mine)} is asked to give your clues. You'll find the doors.`}
      </p>
    )
  return (
    <div className="space-y-3">
      <p className="text-muted">
        You'll see what's behind every door, and say one word at a time to point the {game.sides[mine].name} at theirs. You can't open doors with them then.
      </p>
      <Button className="w-full py-4 text-lg" onClick={() => run('ButlerTakePlan', part.round)}>
        Yes, show me the floor plan
      </Button>
      <Button className="w-full" variant="ghost" onClick={() => run('ButlerPassPlan', part.round)}>
        I'd rather guess
      </Button>
      <ErrorText>{error}</ErrorText>
    </div>
  )
}

function GiveClue({ draftKey, game, part, timeUp, invoke }: { draftKey: string; game: ButlerView; part: ButlerPartView; timeUp: boolean; invoke: Invoke }) {
  const left = game.sides[game.up].left
  const [text, setText] = useState(() => savedDraft(draftKey, ''))
  const [count, setCount] = useState(1)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const send = () => invoke('ButlerClue', part.round, game.turn, text, count)
  useHandInOnTime(timeUp, send)
  return (
    <form
      className="space-y-3"
      onSubmit={(e) => {
        e.preventDefault()
        if (!text.trim()) return
        setBusy(true)
        setError(null)
        send().catch((x: Error) => {
          setError(x.message)
          setBusy(false)
        })
      }}
    >
      <input
        value={text}
        onChange={(e) => {
          setText(e.target.value)
          saveDraft(draftKey, e.target.value)
        }}
        maxLength={24}
        placeholder="One word"
        aria-label="Your clue"
        autoComplete="off"
        className={`${inputClass} text-lg`}
      />
      <div role="radiogroup" aria-label="How many doors it's about" className="flex gap-1.5">
        {Array.from({ length: left }, (_, i) => i + 1).map((n) => (
          <label key={n} className={`grid min-h-11 flex-1 cursor-pointer place-items-center rounded-lg border text-lg ${n === count ? 'border-accent bg-accent/15' : 'border-line bg-surface'}`}>
            <input type="radio" name="butler-count" className="sr-only" checked={n === count} onChange={() => setCount(n)} />
            {n}
          </label>
        ))}
      </div>
      <p className="text-xs text-muted">Say it out loud too, and nothing else. They may open one door more than you say.</p>
      <ErrorText>{error}</ErrorText>
      <Button type="submit" className="w-full text-base" disabled={!text.trim() || busy || timeUp}>
        {busy || timeUp ? 'Sending it…' : `That's my clue, for ${count}`}
      </Button>
    </form>
  )
}

/**
 * Point at a door, for everyone to see on the TV. It opens with a second tap, once enough of them point at it. Playing
 * together, a player's own doors look like any other: marking them would show them to whoever sits next to them.
 */
function PickDoor({ game, part, me, timeUp, invoke }: { game: ButlerView; part: ButlerPartView; me: string; timeUp: boolean; invoke: Invoke }) {
  const { error, run } = useRun(invoke)
  const team = openers(game)
  const at = team.find((s) => s.seatId === me)?.pointing ?? null
  const point = (door: number) => run('ButlerPoint', part.round, game.turn, game.opened, door)
  const names = (door: number) =>
    pointingAt(game, door)
      .filter((s) => s.seatId !== me)
      .map((s) => s.name)
      .join(', ')
  const option = (door: number, label: string, className = '') => (
    <button
      key={door}
      aria-pressed={at === door}
      disabled={timeUp}
      onClick={() => point(door)}
      className={`min-h-12 rounded-lg border px-2 py-1.5 text-center leading-tight break-words disabled:opacity-50 ${at === door ? 'border-accent bg-accent/20 font-semibold' : 'border-line bg-surface'} ${className}`}
    >
      {label}
      {names(door) && <span className="block text-xs text-accent">👉 {names(door)}</span>}
    </button>
  )
  const count = at === null ? 0 : pointingAt(game, at).length
  return (
    <div className="space-y-3">
      <p className="text-sm text-muted">
        {game.opened === 0 ? 'Talk it over, out loud.' : `${game.opened} opened. ${game.opened > game.clues.at(-1)!.count - 1 ? 'You may open one more, or stop.' : 'Go on, or stop.'}`}
      </p>
      <div className="grid grid-cols-2 gap-2" role="group" aria-label="The doors">
        {game.doors.map((d, i) => !d.open && option(i, d.word))}
        {option(STOP, '✋ Let’s stop here', 'col-span-2')}
      </div>
      <ErrorText>{error}</ErrorText>
      {at !== null && (
        // Stays in sight: the door they picked may be at the top of a long list.
        <div className="sticky bottom-3 rounded-xl bg-bg shadow-lg">
          {part.canOpen ? (
            <Button key={`${game.opened}-${at}`} className="w-full py-4 text-lg" disabled={timeUp} onClick={() => run('ButlerOpen', part.round, game.turn, game.opened, at)}>
              {at === STOP ? 'Stop here' : `Open “${game.doors[at].word}”`}
            </Button>
          ) : (
            <p className="rounded-xl border border-line px-4 py-3 text-center" role="status">
              {count} of {team.length} for {at === STOP ? 'stopping here' : `“${game.doors[at].word}”`}. It takes {game.needed}.
            </p>
          )}
        </div>
      )}
    </div>
  )
}

/** What this player knows, covered until they tap it. It stays open then: a good clue takes a long look. */
function FloorPlan({ game, part, mine }: { game: ButlerView; part: ButlerPartView; mine: number }) {
  const [open, setOpen] = useState(false)
  const closed = (kind: DoorKind, side: number | null) => part.plan.filter((d) => d.kind === kind && (kind !== 'find' || d.side === side) && !game.doors[d.door].open)
  const groups: { title: string; kind: DoorKind; side: number | null }[] = [
    { title: game.together ? 'Yours, for the others to find' : 'Yours to find', kind: 'find', side: mine },
    { title: game.together ? 'The butler. Keep them away!' : 'The butler. Keep your team away!', kind: 'butler', side: null },
    ...(game.together ? [] : [{ title: `The ${game.sides[1 - mine].name}'`, kind: 'find' as const, side: 1 - mine }]),
    { title: 'Nothing there', kind: 'empty', side: null },
  ]
  if (!open)
    return (
      <button onClick={() => setOpen(true)} aria-expanded={false} data-testid="floor-plan" className="grid h-28 w-full place-items-center rounded-2xl border border-line bg-surface px-4 text-center hover:border-accent">
        <span>
          <span className="block text-3xl" aria-hidden>
            🗝️
          </span>
          <span className="font-semibold">{game.together ? 'Tap to see your doors' : 'Tap to see the floor plan'}</span>
          <span className="block text-sm text-muted">Don't let anyone look</span>
        </span>
      </button>
    )
  return (
    <div className="space-y-4 rounded-2xl border border-line p-4" data-testid="floor-plan">
      {groups.map(({ title, kind, side }) => {
        const doors = closed(kind, side)
        return (
          doors.length > 0 && (
            <div key={title}>
              <h2 className="text-sm text-muted">{title}</h2>
              <ul className="mt-1.5 flex flex-wrap gap-1.5" aria-label={title}>
                {doors.map((d) => (
                  <li key={d.door} className={`rounded-lg border px-3 py-1.5 ${kind === 'empty' || (kind === 'find' && side !== mine) ? 'text-sm' : 'text-lg'} ${doorClass(kind, side)}`}>
                    {game.doors[d.door].word}
                  </li>
                ))}
              </ul>
            </div>
          )
        )
      })}
      <Button className="w-full" variant="ghost" onClick={() => setOpen(false)} aria-expanded>
        🙈 Cover it
      </Button>
    </div>
  )
}
