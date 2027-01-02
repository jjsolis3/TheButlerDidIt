import { useEffect, useRef, useState } from 'react'
import { narrator } from '../lib/speech'
import type { CueView } from '../lib/types'
import { SceneCard } from './Scene'

interface Shot {
  src: string | null
  caption: string | null
  effect: string | null
}

const wait = (ms: number) => new Promise((r) => setTimeout(r, ms))

/** Plays a recording to its end. Resolves with false if it can't be played (it's gone, or the network is). */
function playAudio(el: HTMLAudioElement, src: string): Promise<boolean> {
  return new Promise((resolve) => {
    el.src = src
    el.onended = () => resolve(true)
    el.onerror = () => resolve(false)
    el.play().catch(() => resolve(false))
  })
}

/**
 * Plays a cinematic: a list of cues shown and spoken one after another.
 *
 *   image     → becomes the current shot (with optional pan/zoom)
 *   narration → subtitle + narrator voice (the audio file if there's one that plays, else browser speech)
 *   line      → an NPC's line, spoken in their voice
 *   music     → background loop that keeps playing
 *   sfx       → one-shot sound
 *   video     → full-screen clip, waits until it ends
 *
 * `runKey` restarts playback when the scene changes. An older run notices it
 * has been superseded and stops, which avoids two narrations talking over each
 * other when the host skips ahead.
 */
export function CuePlayer({
  cues,
  runKey,
  muted,
  enabled,
  onFinished,
}: {
  cues: CueView[]
  runKey: string
  muted: boolean
  enabled: boolean
  onFinished?: () => void
}) {
  const [shot, setShot] = useState<Shot>({ src: null, caption: null, effect: 'kenburns' })
  const [subtitle, setSubtitle] = useState<{ text: string; speaker: string | null } | null>(null)
  const [video, setVideo] = useState<string | null>(null)
  const [toast, setToast] = useState<{ text: string; alternative: string | null } | null>(null)
  const [playing, setPlaying] = useState(false)
  const [replayCount, setReplayCount] = useState(0)
  // The latest cues and callback, read when a run starts. Keeping them in a ref (not the
  // effect's dependencies) means a new array or callback identity from the parent doesn't
  // restart the scene; only `runKey`, `enabled` or a replay does.
  const latest = useRef({ cues, onFinished })
  useEffect(() => {
    latest.current = { cues, onFinished }
  })
  const voiceRef = useRef<HTMLAudioElement>(null)
  const musicRef = useRef<HTMLAudioElement>(null)
  const sfxRef = useRef<HTMLAudioElement>(null)
  const videoRef = useRef<HTMLVideoElement>(null)
  const mutedRef = useRef(muted)

  useEffect(() => {
    mutedRef.current = muted
    // Muted rather than paused, so the scene keeps its pace and comes back in the right place.
    for (const el of [musicRef.current, voiceRef.current, sfxRef.current, videoRef.current]) if (el) el.muted = muted
    if (muted) narrator.stop()
  }, [muted])

  useEffect(() => {
    if (!enabled) return
    // Each run has its own flag. The cleanup below sets it when the scene changes, so an
    // older run notices it was superseded and stops talking over the new one.
    let cancelled = false
    const active = () => !cancelled
    let clip: HTMLVideoElement | null = null // the video this run is playing, to stop it if the scene changes
    const { cues, onFinished } = latest.current

    const run = async () => {
      setPlaying(true)
      setVideo(null)
      const firstImage = cues.find((c) => c.type === 'image')
      setShot({ src: firstImage?.src ?? null, caption: firstImage?.text ?? null, effect: firstImage?.effect ?? 'kenburns' })

      for (const cue of cues) {
        if (!active()) return
        switch (cue.type) {
          case 'image':
            setShot({ src: cue.src, caption: cue.text, effect: cue.effect })
            await wait(1500)
            break
          case 'narration':
          case 'line': {
            setSubtitle({ text: cue.text ?? '', speaker: cue.type === 'line' ? cue.speakerName : null })
            const played = cue.src && voiceRef.current && !mutedRef.current && (await playAudio(voiceRef.current, cue.src))
            if (!active()) return
            if (!played) {
              if (narrator.supported && !mutedRef.current) await narrator.speak(cue.text ?? '', cue.voice)
              else await wait(Math.max(3000, (cue.text?.length ?? 0) * 55)) // reading time when silent
            }
            await wait(500)
            break
          }
          case 'toast': {
            // A drinking-game moment: big on screen, with the non-alcoholic option beside it.
            setSubtitle(null)
            setToast({ text: cue.text ?? '', alternative: cue.alternative })
            if (narrator.supported && !mutedRef.current) await narrator.speak(cue.text ?? '', cue.voice)
            await wait(4000)
            setToast(null)
            break
          }
          case 'music':
            if (cue.src && musicRef.current) {
              musicRef.current.src = cue.src
              musicRef.current.loop = true
              musicRef.current.volume = 0.35
              musicRef.current.muted = mutedRef.current
              void musicRef.current.play().catch(() => {})
            }
            break
          case 'sfx':
            if (cue.src && sfxRef.current && !mutedRef.current) {
              sfxRef.current.src = cue.src
              void sfxRef.current.play().catch(() => {})
            }
            break
          case 'video':
            if (cue.src) {
              setVideo(cue.src)
              await new Promise<void>((resolve) => {
                const check = () => (videoRef.current ? attach(videoRef.current) : setTimeout(check, 50))
                const attach = (el: HTMLVideoElement) => {
                  clip = el
                  el.muted = mutedRef.current
                  el.onended = () => resolve()
                  el.onerror = () => resolve()
                  // A browser may refuse to start a video with sound until someone clicks on this page.
                  // Then it plays muted rather than not at all (anyone can unmute it with the sound switch).
                  el.play().catch(() => {
                    if (el.muted) return resolve()
                    el.muted = true
                    el.play().catch(() => resolve())
                  })
                }
                check()
              })
              setVideo(null)
            }
            break
        }
      }
      if (!active()) return
      setSubtitle(null)
      setPlaying(false)
      onFinished?.()
    }
    void run()

    const voice = voiceRef.current
    return () => {
      cancelled = true
      narrator.stop()
      voice?.pause()
      clip?.pause()
    }
  }, [runKey, enabled, replayCount])

  return (
    <div className="space-y-4">
      <div className="relative">
        {video ? (
          <video ref={videoRef} src={video} className="aspect-video w-full rounded-2xl bg-black" playsInline />
        ) : (
          <SceneCard key={shot.src ?? shot.caption ?? ''} src={shot.src} caption={subtitle ? null : shot.caption} effect={shot.effect} />
        )}
        {toast && (
          <div className="absolute inset-x-6 top-1/2 -translate-y-1/2 rounded-2xl border-2 border-accent bg-black/85 p-6 text-center shadow-2xl sm:inset-x-20">
            <p className="text-4xl">🥂</p>
            <p className="font-display mt-2 text-2xl text-accent sm:text-3xl">{toast.text}</p>
            {toast.alternative && <p className="mt-3 text-sm text-muted">{toast.alternative}</p>}
          </div>
        )}
        {subtitle && (
          <div className="absolute right-4 bottom-4 left-4 rounded-xl bg-black/75 px-5 py-4 backdrop-blur-sm sm:right-10 sm:left-10">
            {subtitle.speaker && <p className="mb-1 text-xs font-semibold tracking-widest text-accent uppercase">{subtitle.speaker}</p>}
            <p className="font-display text-lg leading-snug text-ink sm:text-2xl">{subtitle.text}</p>
          </div>
        )}
      </div>
      {!playing && enabled && cues.length > 0 && (
        <div className="flex justify-center">
          <button onClick={() => setReplayCount((n) => n + 1)} className="text-sm text-muted underline hover:text-ink">
            Replay scene
          </button>
        </div>
      )}
      <audio ref={voiceRef} hidden />
      <audio ref={musicRef} hidden />
      <audio ref={sfxRef} hidden />
    </div>
  )
}
