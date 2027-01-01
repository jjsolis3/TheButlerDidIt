import type { ParlorPlayerView, RelayPageView } from '../lib/types'
import { Sketch } from './Sketch'

/** How big a page is shown: in a list, on a phone, or alone on the TV, read from across the room. */
const SIZES = {
  small: { caption: 'text-xs', words: 'text-lg', drawing: 'w-40' },
  phone: { caption: 'text-sm', words: 'text-3xl', drawing: 'w-full' },
  tv: { caption: 'text-xl', words: 'text-5xl leading-tight xl:text-7xl', drawing: 'w-full' },
}

/** One page that has been turned: a drawing, what someone thought it was, or nothing at all. */
export function PageShown({ page, favorite = false, size = 'phone', seconds = 0, className = '' }: { page: RelayPageView; favorite?: boolean; size?: keyof typeof SIZES; seconds?: number; className?: string }) {
  const { caption, words, drawing } = SIZES[size]
  const star = favorite && (
    <span className="text-accent" title="Favorite page">
      {' '}
      ⭐
    </span>
  )
  if (page.hidden || page.kind === 'blank')
    return (
      <div className={`rounded-xl border border-dashed border-line p-4 text-center text-muted ${caption} ${className}`}>
        {page.hidden ? `🙈 ${page.name}'s page is hidden` : `⌛ ${page.name}'s page is blank`}
      </div>
    )
  return page.kind === 'drawing' ? (
    <figure className={className}>
      <figcaption className={`mb-2 text-muted ${caption}`}>
        ✏️ {page.name} drew{star}
      </figcaption>
      <Sketch drawing={page.drawing!} by={page.name} seconds={seconds} className={drawing} />
    </figure>
  ) : (
    <figure className={className}>
      <figcaption className={`mb-2 text-muted ${caption}`}>
        💬 {page.name} thought it was{star}
      </figcaption>
      <blockquote className={`font-display break-words ${words}`}>“{page.text}”</blockquote>
    </figure>
  )
}

/** Everyone's points, best first. Equal points share a place. */
export function Scoreboard({ players, me, large = false }: { players: ParlorPlayerView[]; me?: string; large?: boolean }) {
  const ranked = [...players].sort((a, b) => b.score - a.score)
  const best = ranked[0]?.score ?? 0
  return (
    <ol className={`space-y-2 ${large ? 'text-2xl' : ''}`} data-testid="scores">
      {ranked.map((p) => (
        <li
          key={p.seatId}
          className={`flex items-center justify-between gap-4 rounded-xl border px-4 py-3 ${p.score === best && best > 0 ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}
        >
          <span className="min-w-0 truncate">
            {p.score === best && best > 0 ? '👑 ' : ''}
            {p.name}
            {p.seatId === me && <span className="text-muted"> (you)</span>}
          </span>
          <span className="font-display tabular-nums">
            {p.score} {p.score === 1 ? 'point' : 'points'}
          </span>
        </li>
      ))}
    </ol>
  )
}
