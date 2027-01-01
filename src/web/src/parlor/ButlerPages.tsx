import type { ButlerView, DoorView } from '../lib/types'
import { behind, clueText, doorClass, outcomeText, pointingAt, sideText } from './butlerText'
import { SideName } from './SlipPages'

/** A word as large as it can be and still fit its door. */
const wordSize = (word: string) => (Math.max(...word.split(/[ -]/).map((w) => w.length)) > 9 ? 'text-lg xl:text-xl' : 'text-xl xl:text-2xl')

/** The twenty doors. What's behind one is on it once it's open, and on all of them once the round is over. */
export function DoorBoard({ game, size }: { game: ButlerView; size: 'tv' | 'small' }) {
  const tv = size === 'tv'
  return (
    <ul className={`grid content-start ${tv ? 'grid-cols-5 gap-3' : 'grid-cols-4 gap-1.5 sm:grid-cols-5'}`} aria-label="The doors">
      {game.doors.map((d, i) => (
        <Door key={d.word} game={game} door={d} names={pointingAt(game, i).map((s) => s.name)} tv={tv} />
      ))}
    </ul>
  )
}

function Door({ game, door, names, tv }: { game: ButlerView; door: DoorView; names: string[]; tv: boolean }) {
  const what = door.kind && behind(game, door.kind, door.side)
  return (
    <li
      data-open={door.open}
      data-kind={door.kind ?? undefined}
      className={`relative grid place-items-center rounded-lg border text-center leading-tight transition ${tv ? `h-[5.5rem] px-2 ${wordSize(door.word)}` : 'min-h-12 px-1 py-1.5 text-xs'} ${
        names.length > 0 ? 'border-ink bg-raised' : doorClass(door.kind, door.side)
      } ${!door.open && door.kind ? 'opacity-60' : ''}`}
    >
      <span className={`max-w-full text-balance break-words ${door.open && tv ? 'fade-in' : ''} ${door.open && door.kind === 'empty' ? 'line-through' : ''}`}>
        {what && what.icon !== '·' && <span aria-hidden>{what.icon} </span>}
        {door.word}
        {what && <span className="sr-only">: {what.label}</span>}
      </span>
      {tv && names.length > 0 && <span className="absolute inset-x-1 bottom-1 truncate text-sm text-accent">👉 {names.join(', ')}</span>}
    </li>
  )
}

/** How a round of Mind the Butler ended, with what was behind every door. */
export function ButlerResult({ game, me }: { game: ButlerView; me?: string }) {
  const last = game.clues.at(-1)
  const left = game.sides.reduce((n, s) => n + s.left, 0)
  return (
    <section className="mb-8 space-y-4" data-testid="butler-result">
      <h2 className="font-display text-3xl">{outcomeText(game)}</h2>
      {game.outcome === 'outOfClues' && (
        <p className="text-muted">
          {left} {left === 1 ? 'door was' : 'doors were'} still to find.
        </p>
      )}
      {game.outcome === 'caught' && last && <p className="text-muted">The last clue was “{clueText(last)}”.</p>}
      <DoorBoard game={game} size="small" />
      <ul className="space-y-3 text-lg">
        {game.sides.map(
          (side, i) =>
            side.seats.length > 0 && (
              <li key={side.clueGiver} className="rounded-xl border border-line bg-surface px-4 py-3">
                {!game.together && (
                  <span className="flex justify-between gap-3">
                    <span className={`font-display text-2xl ${sideText(i)}`}>
                      <SideName side={{ name: side.name, team: true }} />
                    </span>
                    <span className="text-base text-muted">{side.left === 0 ? 'Found them all' : `${side.left} left`}</span>
                  </span>
                )}
                {side.seats.map((s) => (
                  <span key={s.seatId} className="flex justify-between gap-3 text-base text-muted">
                    <span className="min-w-0 truncate">
                      {s.name}
                      {s.seatId === me && ' (you)'}
                      {!game.together && s.seatId === side.clueGiver && ' 🗝️'}
                    </span>
                    <span className={`tabular-nums ${s.points ? 'text-accent' : ''}`}>+{s.points ?? 0}</span>
                  </span>
                ))}
              </li>
            ),
        )}
      </ul>
      {game.outcome !== 'calledOff' && (
        <p className="text-sm text-muted">
          {game.together
            ? 'Finding everything is worth 3 points each, and at least half of it 1. Nothing if the butler catches you.'
            : 'Winning is worth 3 points each. The other team takes 1, unless the butler caught them.'}
        </p>
      )}
    </section>
  )
}
