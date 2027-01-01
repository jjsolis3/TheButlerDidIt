import { useEffect, useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { CardHint } from '../lib/types'

/** How long a hint that gives away someone's cards stays up. Long enough to read it twice. */
const SECRET_MS = 20_000

/**
 * "What would you do?" (#175): asks the server, and shows the answer on this phone only. Give it a key for the turn, so that
 * it goes when the move is made. `secret` is for a hint that says what's in somebody's hand: it goes by itself after a while.
 */
export function HintButton({ ask, secret = false }: { ask: () => Promise<CardHint | null>; secret?: boolean }) {
  const [hint, setHint] = useState<CardHint | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    if (!hint || !secret) return
    const timer = setTimeout(() => setHint(null), SECRET_MS)
    return () => clearTimeout(timer)
  }, [hint, secret])

  const get = () => {
    setBusy(true)
    setError(null)
    ask()
      .then(setHint, (e: Error) => setError(e.message))
      .finally(() => setBusy(false))
  }
  return (
    <div className="space-y-2">
      {hint ? (
        <button onClick={() => setHint(null)} data-testid="hint" className="fade-in block w-full rounded-2xl border border-accent bg-accent/10 p-4 text-left">
          <span role="status">
            <span className="font-display block text-2xl lining-nums">💡 {hint.title}</span>
            <span className="mt-1 block text-sm leading-relaxed">{hint.why}</span>
          </span>
          <span className="mt-2 block text-xs text-muted">Only on your phone. Tap to hide it.</span>
        </button>
      ) : (
        <Button className="w-full text-base" variant="ghost" disabled={busy} onClick={get}>
          {busy ? 'Thinking…' : '💡 Hint: what would you do?'}
        </Button>
      )}
      <ErrorText>{error}</ErrorText>
    </div>
  )
}
