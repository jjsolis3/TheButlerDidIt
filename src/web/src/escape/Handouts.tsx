import { useEffect, useState } from 'react'
import { buttonClass } from '../components/buttonClass'
import { ErrorText } from '../components/ui'
import { api } from '../lib/api'
import type { EscapeHandoutView, EscapeKitInfo, PartyInfo } from '../lib/types'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/**
 * A puzzle's handout (#153), on its card. With the kit printed, which envelope to open: the paper has the rest. On the
 * screens, what's on it: its picture, described for anyone who can't see it (tap it for full size on a phone), and its
 * text with the line breaks as written (a letter, a list, a row of symbols).
 */
export function HandoutCard({ handout: h, compact = false }: { handout: EscapeHandoutView; compact?: boolean }) {
  if (h.envelopeNumber != null)
    return (
      <p className="mt-2 rounded-lg border border-dashed border-accent/70 bg-accent/10 px-3 py-2 text-sm" data-testid="handout-envelope">
        📩 Open envelope {h.envelopeNumber}: <span className="font-semibold">{h.title}</span>
      </p>
    )
  return (
    <figure className="mt-2 rounded-lg border border-line bg-bg/60 p-2" data-testid="handout">
      <figcaption className="text-xs font-semibold tracking-wide text-accent uppercase">📜 {h.title}</figcaption>
      {h.pictureUrl && (
        <a href={h.pictureUrl} target="_blank" rel="noreferrer" className="mt-2 block">
          <img src={h.pictureUrl} alt={h.picture ?? ''} className={`w-full rounded object-contain ${compact ? 'max-h-40' : 'max-h-72'}`} />
        </a>
      )}
      {h.text && <p className={`mt-2 whitespace-pre-wrap ${compact ? 'text-sm leading-snug 2xl:text-base' : 'text-sm leading-relaxed'}`}>{h.text}</p>}
    </figure>
  )
}

/**
 * The host's escape kit (#153), in the TV's lobby: the PDF to print, how many envelopes it fills, and the choice between
 * envelopes and the screens. Only for a room with handouts, and never on a video call. The count comes from the server
 * for the host alone: players mustn't learn how many puzzles are still to be found.
 */
export function KitPanel({ info, printed, invoke }: { info: PartyInfo; printed: boolean; invoke: Invoke }) {
  const [kit, setKit] = useState<EscapeKitInfo | null>(null)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    api.escapeKit(info.code).then(setKit, () => setKit(null))
  }, [info.code])
  if (!kit || kit.envelopes === 0 || info.mode === 'remote') return null
  const set = (on: boolean) => {
    setError(null)
    invoke('EscapeHandouts', info.code, on).catch((e: Error) => setError(e.message))
  }
  const link = 'text-sm text-muted underline hover:text-ink'
  return (
    <section className="mt-8 max-w-2xl rounded-xl border border-line bg-surface p-4" data-testid="kit-panel">
      <h2 className="font-display text-xl">📩 The escape kit</h2>
      {printed ? (
        <>
          <p className="mt-1 text-sm text-ink/90">
            {kit.envelopes} handout{kit.envelopes === 1 ? '' : 's'} to print, each sealed in its own numbered envelope. Don't peek: the screens say when to open
            each one. Print a new kit for every party, since the puzzles change.
          </p>
          <div className="mt-3 flex flex-wrap items-center gap-x-5 gap-y-2">
            <a href={api.escapeKitUrl(info.code)} download className={buttonClass('primary')} data-testid="kit-download">
              ⬇️ Download the kit (PDF)
            </a>
            <button className={link} onClick={() => set(false)}>
              Show them on the screens instead
            </button>
          </div>
        </>
      ) : (
        <>
          <p className="mt-1 text-sm text-ink/90">
            Some puzzles here come with a letter or a picture. They'll show on the screens. Or print them, to open from envelopes as you play.
          </p>
          <button className={`mt-2 ${link}`} onClick={() => set(true)}>
            Play with the printed kit
          </button>
        </>
      )}
      <ErrorText>{error}</ErrorText>
    </section>
  )
}

/** While the clock runs with the kit printed: the host puts every handout on the screens, say when an envelope goes missing. */
export function HandoutsToScreens({ code, invoke }: { code: string; invoke: Invoke }) {
  const [error, setError] = useState<string | null>(null)
  const go = () => {
    if (!confirm("Put every handout on the screens? The envelopes can't come back in this game.")) return
    setError(null)
    invoke('EscapeHandouts', code, false).catch((e: Error) => setError(e.message))
  }
  return (
    <>
      <button onClick={go} className="rounded-full border border-line bg-surface/80 px-3 py-1 text-sm text-muted hover:text-ink" data-testid="handouts-to-screens">
        📄 Handouts on the screens
      </button>
      {error && <span className="text-xs text-red-300">{error}</span>}
    </>
  )
}
