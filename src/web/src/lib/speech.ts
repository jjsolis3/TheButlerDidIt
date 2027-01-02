import type { VoiceProfile } from './types'

// The voice of the evening when no Voice provider is set up: the browser's own text-to-speech. It's free and works
// offline, but voices vary by device. Anything with a recording (an audio `src`) plays that instead.

let voicesCache: SpeechSynthesisVoice[] = []

function loadVoices(): SpeechSynthesisVoice[] {
  if (typeof speechSynthesis === 'undefined') return []
  if (voicesCache.length === 0) voicesCache = speechSynthesis.getVoices()
  return voicesCache
}

if (typeof speechSynthesis !== 'undefined') {
  // Chrome loads voices asynchronously.
  speechSynthesis.onvoiceschanged = () => {
    voicesCache = speechSynthesis.getVoices()
  }
}

function pickVoice(lang: string): SpeechSynthesisVoice | undefined {
  const voices = loadVoices()
  return (
    voices.find((v) => v.lang === lang) ??
    voices.find((v) => v.lang.startsWith(lang.split('-')[0])) ??
    voices.find((v) => v.default)
  )
}

/** About ten seconds of speech. Chrome's online voices go silent, without a word of warning, after about fifteen. */
const LONGEST = 160
/** A full stop after these isn't the end of a sentence. */
const TITLES = /\b(?:Mr|Mrs|Ms|Dr|St|Prof|Lt|Col|Capt|Sgt|Rev|No)\.$/

/** Cuts a long text where a reader would take a breath: after sentences, or after commas in a very long one. */
function breaths(text: string): string[] {
  const cut = (t: string, where: RegExp) => {
    const parts: string[] = []
    for (const piece of t.replace(where, '$1\n').split('\n')) {
      const last = parts[parts.length - 1]
      // Short sentences stay together: a voice sounds better with more than three words to say.
      if (last !== undefined && (TITLES.test(last) || last.length + piece.length < LONGEST)) parts[parts.length - 1] = `${last} ${piece}`
      else parts.push(piece)
    }
    return parts
  }
  if (text.length <= LONGEST) return [text]
  return cut(text, /([.!?…]["”’)]*)\s+/g).flatMap((p) => (p.length <= LONGEST ? [p] : cut(p, /([,;:])\s+/g)))
}

/** What `announce` is waiting to say, and the recording it's playing now. */
let queue: Promise<void> = Promise.resolve()
let round = 0
let playing: { audio: HTMLAudioElement; done: () => void } | null = null

/** Plays a recording to its end, or until `stop`. Resolves with false if it couldn't be played at all. */
function play(src: string): Promise<boolean> {
  return new Promise((resolve) => {
    const audio = new Audio(src)
    const finish = (ok: boolean) => {
      playing = null
      resolve(ok)
    }
    playing = { audio, done: () => finish(true) }
    audio.onended = () => finish(true)
    audio.onerror = () => finish(false)
    audio.play().catch(() => finish(false))
    // Safety net: a recording that stops arriving half-way would hold up everyone waiting to speak.
    setTimeout(() => playing?.audio === audio && narrator.stop(), 60_000)
  })
}

export const narrator = {
  supported: typeof speechSynthesis !== 'undefined',

  /** Speaks the text and resolves when finished (or immediately if speech is unavailable or muted). */
  speak(text: string, voice?: VoiceProfile | null, muted = false): Promise<void> {
    if (!narrator.supported || muted || !text) return Promise.resolve()
    return new Promise((resolve) => {
      const lang = voice?.accent ?? 'en-GB'
      const v = pickVoice(lang)
      const parts = text.trim() ? breaths(text) : [text] // a blank one is how a tap unlocks the sound
      parts.forEach((part, i) => {
        const u = new SpeechSynthesisUtterance(part)
        u.lang = lang
        if (v) u.voice = v
        u.pitch = voice?.pitch ?? 0.9
        u.rate = (voice?.rate ?? 0.95) * 0.95
        // The browser says them in order. Only the last one ends the speech; a stop cancels them all.
        if (i === parts.length - 1) u.onend = () => resolve()
        u.onerror = () => i === parts.length - 1 && resolve()
        speechSynthesis.speak(u)
      })
      // Safety net: some browsers never fire onend.
      setTimeout(resolve, Math.max(4000, text.length * 110))
    })
  },

  /**
   * Says something outside a scene, such as a character's answer to a question: its recording if it has one, or else in
   * the browser's voice. One at a time, in the order they came, so two guests' questions aren't answered over each other.
   */
  announce(text: string, voice?: VoiceProfile | null, src?: string | null): Promise<void> {
    const mine = round
    queue = queue.then(async () => {
      if (mine !== round) return // stopped while it waited its turn
      if (src && ((await play(src)) || mine !== round)) return
      await narrator.speak(text, voice)
    })
    return queue
  },

  /** Silence, now: whatever is being said, and everything waiting to be. */
  stop() {
    round++
    playing?.audio.pause()
    playing?.done()
    if (narrator.supported) speechSynthesis.cancel()
  },
}
