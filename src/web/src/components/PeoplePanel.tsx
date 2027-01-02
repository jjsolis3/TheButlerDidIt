import { useState } from 'react'
import { AWAY_SECONDS, type Person } from '../lib/usePeople'
import { Button } from './ui'

/** Runs a host action for this party. */
type Call = (method: string, ...args: unknown[]) => void

/**
 * For the host, in every game and at any time (#188): who's at the party, whose phone is away, and a way to take
 * somebody out. A small button in the page's header, whose list opens as a pop-over. `leaves` says what removing
 * somebody does in this game, or is null once it's too late for that.
 */
export function PeoplePanel({ people, call, leaves }: { people: Person[]; call: Call; leaves: ((person: Person) => string) | null }) {
  // Who the host is being asked about. Asked here rather than with a pop-up, which some TV browsers don't show.
  const [asking, setAsking] = useState<string | null>(null)
  const [open, setOpen] = useState(false)
  const away = people.filter((p) => !p.online).length
  return (
    <details data-testid="people" className="relative" onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary className="cursor-pointer list-none rounded-full border border-line bg-surface/80 px-3 py-1 text-sm text-muted hover:text-ink">
        👥 {people.length}
        {away > 0 && <span className="text-accent"> · 📵 {away} away</span>}
        <span className="sr-only"> people</span>
      </summary>
      <div className="absolute top-full right-0 z-40 mt-2 max-h-[70dvh] w-[min(24rem,90vw)] overflow-y-auto rounded-xl border border-line bg-surface p-4 text-left shadow-2xl">
        <p className="text-sm text-muted">Somebody lost their connection? Their phone comes back by itself. On another phone, they join again with the same name and have their seat back.</p>
        {people.length === 0 && <p className="mt-3 text-sm">Nobody has joined yet.</p>}
        <ul className="mt-2 divide-y divide-line" aria-label="Who's here">
          {(open ? people : []).map((p) => (
            <li key={p.seatId} className="flex min-h-11 flex-wrap items-center justify-between gap-x-3 gap-y-1 py-1.5 text-sm">
              <span className="min-w-0 truncate">
                <span aria-hidden>{p.online ? '🟢' : '📵'} </span>
                {p.name}
                <span className="text-muted">{p.isLocal ? ', on this device' : p.online ? '' : `, away ${howLong(p.awayFor)}`}</span>
              </span>
              {leaves && asking === p.seatId ? (
                <span className="flex w-full flex-wrap items-center gap-x-5">
                  <span className="w-full text-muted">{leaves(p)}</span>
                  <button
                    type="button"
                    className="min-h-9 text-red-300 underline"
                    onClick={() => {
                      setAsking(null)
                      call('RemoveSeat', p.seatId)
                    }}
                  >
                    Yes, remove {p.name}
                  </button>
                  <button type="button" className="min-h-9 text-muted underline" onClick={() => setAsking(null)}>
                    No
                  </button>
                </span>
              ) : (
                leaves && (
                  <button type="button" className="min-h-9 text-muted underline hover:text-ink" aria-label={`Take ${p.name} out`} onClick={() => setAsking(p.seatId)}>
                    Remove
                  </button>
                )
              )}
            </li>
          ))}
        </ul>
      </div>
    </details>
  )
}

const howLong = (seconds: number) => (seconds < 60 ? 'for a moment' : seconds < 120 ? 'for a minute' : `for ${Math.floor(seconds / 60)} minutes`)

/**
 * What can't wait until the host opens the list: somebody on a new phone wants their seat back, or, in a parlor game,
 * the round is waiting for somebody whose phone is away. `inRound` says who's being waited for.
 */
export function PeopleAsking({ people, call, inRound = [] }: { people: Person[]; call: Call; inRound?: string[] }) {
  const back = people.filter((p) => p.wantsBack)
  const gone = people.filter((p) => !p.online && p.awayFor >= AWAY_SECONDS && inRound.includes(p.seatId))
  if (back.length === 0 && gone.length === 0) return null
  return (
    <div className="mb-4 space-y-2" role="alert" data-testid="people-asking">
      {back.map((p) => (
        <Ask key={p.seatId} text={`${p.name} wants their seat back, on another phone. Is it them?`}>
          <Button onClick={() => call('LetBackIn', p.seatId, true)}>Let {p.name} back in</Button>
          <Button variant="ghost" onClick={() => call('LetBackIn', p.seatId, false)}>
            No
          </Button>
        </Ask>
      ))}
      {gone.map((p) => (
        <Ask key={p.seatId} text={`📵 ${p.name}’s phone is away. Wait for them, or go on?`}>
          <Button variant="ghost" onClick={() => call('ParlorSitOut', p.seatId)}>
            Go on without {p.name}
          </Button>
        </Ask>
      ))}
    </div>
  )
}

function Ask({ text, children }: { text: string; children: React.ReactNode }) {
  return (
    <div className="fade-in flex flex-wrap items-center justify-between gap-3 rounded-xl border border-accent/60 bg-accent/10 px-4 py-3">
      <p className="text-lg">{text}</p>
      <div className="flex flex-wrap gap-2">{children}</div>
    </div>
  )
}
