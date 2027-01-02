import { useEffect, useState } from 'react'
import type { RingView } from '../lib/types'

/**
 * How many words of the question are up (#176). It's worked out from the server's clock on every screen, the same way
 * the server does when somebody rings, so the TV and the phones are in step, and the question stops where people saw it stop.
 */
export function useWordsUp({ question, askedAt, msPerWord }: RingView, serverNow: string): number {
  const total = question?.split(' ').length ?? 0
  const [now, setNow] = useState(0)
  useEffect(() => {
    if (!askedAt) return
    const offset = Date.parse(serverNow) - Date.now()
    const done = Date.parse(askedAt) + total * msPerWord
    const id = setInterval(() => {
      setNow(Date.now() + offset)
      if (Date.now() + offset > done) clearInterval(id)
    }, 80)
    return () => clearInterval(id)
  }, [askedAt, serverNow, total, msPerWord])

  if (!askedAt) return total
  const elapsed = Math.max(now, Date.parse(serverNow)) - Date.parse(askedAt)
  return Math.min(total, Math.max(1, Math.floor(elapsed / msPerWord) + 1))
}
