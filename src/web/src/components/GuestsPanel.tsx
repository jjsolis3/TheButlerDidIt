import { useState } from 'react'
import type { StageView } from '../lib/types'

/** Whether people can still come and go: until the truth is out, when everyone's part is over. */
const open = (stage: StageView) => stage.phase !== 'lobby' && stage.phase !== 'reveal' && stage.phase !== 'awards' && stage.phase !== 'finished'

/**
 * For the host, once the evening has begun: who's playing whom, a guest who has to go home early (the narrator takes
 * over their character, and their private clues go to the table), and how somebody who arrives late gets in.
 */
export function GuestsPanel({ stage, code, busy, call }: { stage: StageView; code: string; busy: boolean; call: (method: string, ...args: unknown[]) => Promise<void> }) {
  // Who the host is being asked about. Asked here rather than with a pop-up, which some TV browsers don't show.
  const [leaving, setLeaving] = useState<string | null>(null)
  if (!open(stage)) return null
  return (
    <section data-testid="guests-panel">
      <h2 className="text-xs font-semibold tracking-widest text-accent uppercase">👥 Guests</h2>
      <ul className="mt-2 divide-y divide-line text-sm">
        {stage.players.map((p) => {
          const character = stage.cast.find((c) => c.characterId === p.characterId)?.name
          return (
            <li key={p.seatId} className="flex min-h-11 flex-wrap items-center justify-between gap-x-3 gap-y-1 py-1.5">
              <span>
                {p.name}
                <span className="text-muted">{character ? ` as ${character}` : ', still choosing a character'}</span>
              </span>
              {leaving === p.seatId ? (
                <span className="flex flex-wrap items-center gap-3">
                  <span className="text-muted">{character ? `The narrator takes over ${character}?` : 'Take them off the list?'}</span>
                  <button
                    type="button"
                    disabled={busy}
                    className="min-h-9 text-red-300 underline"
                    onClick={() => {
                      setLeaving(null)
                      void call('RemoveSeat', p.seatId)
                    }}
                  >
                    Yes, {p.name} has gone
                  </button>
                  <button type="button" className="min-h-9 text-muted underline" onClick={() => setLeaving(null)}>
                    No
                  </button>
                </span>
              ) : (
                <button type="button" className="min-h-9 text-muted underline hover:text-ink" onClick={() => setLeaving(p.seatId)}>
                  Had to leave
                </button>
              )}
            </li>
          )
        })}
      </ul>
      {stage.lateGuestsWelcome && (
        <p className="mt-2 text-xs text-muted">
          Somebody arriving late? They join with the code <span className="font-mono text-ink">{code}</span> as usual, and take over a character nobody is playing.
        </p>
      )}
    </section>
  )
}
