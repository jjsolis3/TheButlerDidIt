import { useState } from 'react'

/** Runs one thing the player sends, with the button busy meanwhile and what went wrong under it. */
export function useSend(send: () => Promise<unknown>) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const run = async () => {
    setBusy(true)
    setError(null)
    try {
      await send()
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }
  return { busy, error, run }
}
