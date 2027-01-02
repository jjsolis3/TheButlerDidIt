import { useCallback, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { EscapeStage } from '../escape/EscapeStage'
import { OwnPhoneContext } from '../lib/hub'
import type { StoredSeat, WatchingAs } from '../lib/seats'
import type { PartyInfo } from '../lib/types'
import { StageScreen } from '../pages/Stage'
import { ParlorStage } from '../parlor/ParlorStage'

/**
 * A guest's phone with the TV a tap away (#192), for whoever isn't in the room with it. Their own screen stays where it is,
 * only hidden, so a half-finished drawing or answer is still there when they come back, and time running out still
 * hands it in.
 */
export function WithTv({ party, seat, children }: { party: PartyInfo; seat: StoredSeat; children: ReactNode }) {
  // What's on their own screen now, and what was there when they went to look at the TV. Null while the TV isn't open.
  const [own, setOwn] = useState<string | null>(null)
  const [left, setLeft] = useState<string | null>(null)
  const scrolled = useRef(0)
  const tv = left !== null
  const onOwnPhone = useCallback((now: string | null) => {
    setOwn(now)
    // Their seat is gone. Their own screen says why, and what to do about it.
    if (now === null) setLeft(null)
  }, [])

  // Each screen has its own height: start the TV at the top, and come back to where they were.
  // (In braces: newer browsers return a promise from scrollTo, and React would take that for the effect's clean-up.)
  useLayoutEffect(() => {
    window.scrollTo(0, tv ? 0 : scrolled.current)
  }, [tv])

  const open = () => {
    scrolled.current = window.scrollY
    setLeft(own)
  }
  const watcher: WatchingAs = { name: seat.name, onLeave: () => setLeft(null), onRemoved: () => setLeft(null), phone: { news: own !== left } }
  // A phone is never the host's TV, not even the host's own phone: no host buttons here.
  const info = { ...party, isHost: false }

  return (
    <>
      <div hidden={tv}>
        {own !== null && (
          <div className="mx-auto flex max-w-xl justify-end px-4 pt-2">
            <button onClick={open} className="min-h-11 text-sm text-muted underline hover:text-ink">
              📺 See the TV
            </button>
          </div>
        )}
        <OwnPhoneContext value={onOwnPhone}>{children}</OwnPhoneContext>
      </div>
      {tv &&
        (party.kind === 'escapeRoom' ? (
          <EscapeStage info={info} token={seat.token} watcher={watcher} />
        ) : party.kind === 'parlor' ? (
          <ParlorStage info={info} token={seat.token} watcher={watcher} />
        ) : (
          <StageScreen info={info} token={seat.token} watcher={watcher} />
        ))}
    </>
  )
}
