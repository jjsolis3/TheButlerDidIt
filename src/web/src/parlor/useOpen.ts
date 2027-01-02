import { useEffect, useState } from 'react'

/**
 * Whether the moment the server set has come (#186), worked out from the server's clock, so every screen opens its answers
 * together. `at` null: it has. `since` is that moment on this device's own clock, to count from.
 */
export function useOpen(at: string | null, serverNow: string): { open: boolean; since: number | null; wait: number } {
  const [opened, setOpened] = useState<{ at: string; since: number } | null>(null)
  // Worked out once for each moment: later updates bring a newer serverNow for the same one.
  const wait = at ? Math.max(0, Date.parse(at) - Date.parse(serverNow)) : 0
  const [first, setFirst] = useState({ at, wait })
  if (first.at !== at) setFirst({ at, wait })
  useEffect(() => {
    if (!at) return
    const id = setTimeout(() => setOpened({ at, since: performance.now() }), first.wait)
    return () => clearTimeout(id)
  }, [at, first.wait])
  const open = !at || opened?.at === at
  return { open, since: at && opened?.at === at ? opened.since : null, wait: first.wait }
}

/** How long it has been since then, or null when it never opened on this screen. */
export const msSince = (since: number | null) => (since === null ? null : Math.round(performance.now() - since))
