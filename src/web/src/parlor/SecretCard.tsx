import { useEffect, useState } from 'react'

/**
 * A player's secret, face down until they tap it, and again after a few seconds. People sit side by side, so make sure
 * what's on it looks alike whatever it is: the card keeps its size and its colors.
 */
export function SecretCard({ above, title, below, tall = false, seconds = 6 }: { above: string; title: string; below: string[]; tall?: boolean; seconds?: number }) {
  const [open, setOpen] = useState(false)
  useEffect(() => {
    if (!open) return
    const timer = setTimeout(() => setOpen(false), seconds * 1000)
    return () => clearTimeout(timer)
  }, [open, seconds])
  return (
    <button
      onClick={() => setOpen(!open)}
      aria-expanded={open}
      data-testid="role-card"
      className={`grid w-full place-items-center overflow-y-auto rounded-2xl border border-line bg-surface px-4 text-center hover:border-accent ${tall ? 'h-72 py-3' : 'h-32'}`}
    >
      {open ? (
        <span>
          <span className="block text-sm text-muted">{above}</span>
          <span className="font-display block text-3xl leading-tight">{title}</span>
          {below.map((line, i) => (
            <span key={i} className={`block text-sm text-muted ${tall ? 'mt-1.5 text-balance' : ''}`}>
              {line}
            </span>
          ))}
        </span>
      ) : (
        <span>
          <span className="block text-3xl" aria-hidden>
            🃏
          </span>
          <span className="font-semibold">Tap to see your card</span>
          <span className="block text-sm text-muted">Don't let anyone look</span>
        </span>
      )}
    </button>
  )
}
