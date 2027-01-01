import { useEffect, useRef } from 'react'
import { narrator } from './speech'
import type { SpokenLine, VoiceProfile } from './types'

/**
 * Says each new line out loud, once: its recording if it has one, or else in the browser's own voice. Lines that were
 * already there when the page opened were heard before (or missed), so they aren't replayed. `quiet` keeps new lines
 * silent, and stops one that's being read.
 */
export function useSpokenLines(lines: SpokenLine[], voice: VoiceProfile | null, quiet: boolean) {
  const heard = useRef<Set<number> | null>(null)
  const playing = useRef<HTMLAudioElement | null>(null)

  useEffect(() => {
    if (heard.current === null) {
      heard.current = new Set(lines.map((l) => l.id))
      return
    }
    for (const l of lines) {
      if (heard.current.has(l.id)) continue
      heard.current.add(l.id)
      if (quiet) continue
      if (!l.audioUrl) void narrator.speak(l.text, voice)
      else {
        playing.current = new Audio(l.audioUrl)
        void playing.current.play().catch(() => narrator.speak(l.text, voice))
      }
    }
  }, [lines, voice, quiet])

  useEffect(() => {
    if (!quiet) return
    playing.current?.pause()
    narrator.stop()
  }, [quiet])
}
