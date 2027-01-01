import { formatSeconds } from '../lib/clock'

export function ParlorClock({ seconds, large = false }: { seconds: number | null; large?: boolean }) {
  if (seconds === null) return null
  return (
    <span className={`font-display tabular-nums ${large ? 'text-6xl sm:text-7xl' : 'text-3xl'} ${seconds <= 10 ? 'text-red-300' : 'text-ink'}`} aria-label="Time left">
      {seconds === 0 ? "Time's up" : formatSeconds(seconds)}
    </span>
  )
}
