import type { ParlorPlayerView, RelayPadView, RelayPageView, RelayResultView } from '../lib/types'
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
  const marks = (
    <>
      {page.right !== null && <span title={page.right ? 'Right' : 'Not quite'}> {page.right ? '✅' : '❌'}</span>}
      {favorite && <span title="Favorite page"> ❤️</span>}
    </>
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
        ✏️ {page.name} drew{marks}
      </figcaption>
      <Sketch drawing={page.drawing!} by={page.name} seconds={seconds} className={drawing} />
    </figure>
  ) : (
    <figure className={className}>
      <figcaption className={`mb-2 text-muted ${caption}`}>
        💬 {page.name} thought it was{marks}
      </figcaption>
      <blockquote className={`font-display break-words ${words}`}>“{page.text}”</blockquote>
    </figure>
  )
}

/** What a pad's last page brings, on the TV and the phones: who was right, and whose page its owner liked best. Every line is a star. */
export function PadStars({ pad, className = '' }: { pad: RelayPadView; className?: string }) {
  const guesses = pad.pages.flatMap((p, i) => {
    // The drawing it's about is the last page before it with anything on it.
    const artist = pad.pages.slice(0, i).filter((x) => x.kind !== 'blank').at(-1)
    return p.right === null || !artist ? [] : [{ right: p.right, guesser: p.name, artist: artist.name }]
  })
  if (guesses.length === 0 && pad.favorite === null) return null
  return (
    <ul className={`space-y-2 ${className}`} data-testid="pad-stars">
      {guesses.map((g, i) => (
        <li key={i}>{g.right ? `✅ ${g.guesser} got ${g.artist}'s drawing. ⭐ for both!` : `❌ ${g.guesser} didn't get ${g.artist}'s drawing.`}</li>
      ))}
      {pad.favorite !== null && (
        <li>
          ❤️ {pad.ownerName}'s favorite: ⭐ for {pad.pages[pad.favorite].name}!
        </li>
      )}
    </ul>
  )
}

/** How a round of Doodle Relay ended: where everyone's stars came from, and what they were worth. */
export function RelayResult({ results, me }: { results: RelayResultView[]; me?: string }) {
  const number = 'py-1 pl-3 text-right tabular-nums'
  return (
    <section className="mb-8" data-testid="relay-result">
      <h2 className="font-display mb-3 text-3xl">This round</h2>
      <table className="w-full text-lg">
        <thead className="text-xs text-muted sm:text-sm">
          <tr>
            {/* This column takes whatever the others leave. */}
            <th className="w-full py-1 text-left font-normal">⭐ for</th>
            {['Guesses', 'Drawings', 'Favorites', 'Points'].map((title) => (
              <th key={title} className={`${number} font-normal`}>
                {title}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {results.map((r) => (
            <tr key={r.seatId}>
              <th className="max-w-0 truncate py-1 text-left font-normal" scope="row">
                {r.name}
                {r.seatId === me && <span className="text-muted"> (you)</span>}
              </th>
              {[r.guessed, r.drawn, r.favorites].map((stars, i) => (
                <td key={i} className={`${number} ${stars ? '' : 'text-muted'}`}>
                  {stars}
                </td>
              ))}
              <td className={`${number} ${r.points ? 'text-accent' : 'text-muted'}`}>+{r.points}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="mt-2 text-sm text-muted">A star for every right guess, every drawing somebody got, and every favorite page. Most stars takes 3 points, then 2, then 1.</p>
    </section>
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
