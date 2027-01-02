import type { SeatGone } from '../lib/hub'
import { Button } from './ui'

/** What a phone shows when it has no seat any more (#188), in every game. Getting it back starts at the door, with the same name. */
export function LostSeat({ gone, fatal, onLeave }: { gone: SeatGone | null; fatal: string | null; onLeave: () => void }) {
  const moved = gone === 'moved'
  return (
    <div className="mx-auto max-w-md space-y-4 p-6 text-center" data-testid="lost-seat">
      <p className="font-display text-2xl">{moved ? 'You’re playing on another phone now.' : gone === 'removed' ? 'The host removed your seat.' : 'We lost your seat.'}</p>
      <p className="text-muted">{moved ? 'Everything you had is there. You can put this one away.' : gone ? null : fatal}</p>
      <Button variant={moved ? 'ghost' : 'primary'} onClick={onLeave}>
        {moved ? 'Play on this phone instead' : 'Join again'}
      </Button>
    </div>
  )
}
