import { useState } from 'react'
import type { AiHostView } from '../lib/types'
import { useSpokenLines } from '../lib/useSpokenLines'

/**
 * What the butler says (#168), read out loud and written down. While a game is being played it's a caption at the
 * bottom that fades by itself, and taps go straight through it: the butler is never in the way. Between rounds and at
 * the end it stays, above the scores it's about.
 */
export function ButlerLine({ host, inPlay, muted, raised = false }: { host: AiHostView; inPlay: boolean; muted: boolean; raised?: boolean }) {
  const line = host.line
  // No line means it's no longer about what's on the TV. If it's still being read, that stops too.
  useSpokenLines(line ? [line] : [], host.voice, muted || !line)
  // One that was there when the page opened has been said already: no caption for it in the middle of a game.
  const [before] = useState(line?.id)
  if (!line || (inPlay && line.id === before)) return null

  // Keyed on the line, so each new one comes in by itself.
  if (inPlay)
    return (
      <div key={line.id} className={`caption-line pointer-events-none fixed inset-x-4 z-30 flex justify-center ${raised ? 'bottom-32' : 'bottom-6'}`} aria-live="polite">
        <p className="max-w-4xl rounded-2xl border border-accent/40 bg-bg/95 px-6 py-4 text-xl text-balance italic shadow-xl sm:text-2xl" data-testid="butler-line">
          🎩 {line.text}
        </p>
      </div>
    )
  return (
    <div key={line.id} className="fade-in mx-auto mb-8 max-w-4xl rounded-2xl border border-accent/40 bg-surface/80 px-6 py-4 text-center" aria-live="polite">
      <p className="text-xl text-balance italic sm:text-2xl" data-testid="butler-line">
        🎩 {line.text}
      </p>
    </div>
  )
}
