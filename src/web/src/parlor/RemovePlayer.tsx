/** Runs a host action for this party. Undefined for anyone who isn't the host, and then so are the buttons. */
export type Act = ((method: string, ...args: unknown[]) => void) | undefined

/** The host's way to take someone out: they left, or typed a name that isn't right for this party. */
export function RemovePlayer({ name, seatId, act }: { name: string; seatId: string; act: Act }) {
  if (!act) return null
  return (
    <button className="ml-3 text-base text-muted hover:text-red-300" aria-label={`Remove ${name}`} onClick={() => confirm(`Remove ${name} from the party?`) && act('RemoveSeat', seatId)}>
      ✕
    </button>
  )
}
