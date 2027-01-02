import { useEffect, useState, type ReactNode } from 'react'
import { Link, useParams } from 'react-router'
import { buttonClass } from '../components/buttonClass'
import { Shell } from '../components/ui'
import { api } from '../lib/api'
import { PARLOR_PALETTE, usePalette } from '../lib/theme'
import type { ParlorRecapPage } from '../lib/types'
import { useNoIndex } from '../lib/useNoIndex'
import { EveningTitles } from '../parlor/EveningTitles'
import { KeepsakeCard } from '../parlor/KeepsakeCard'
import { whoWon } from '../parlor/whoWon'

/**
 * The shared recap of an evening of parlor games (/parlor/recap/:slug, #167): who won, each round's best moments, and
 * the drawings and answers the host left on it. Reached by a private link the host chose to share; no sign-in.
 */
export default function ParlorRecap() {
  const { slug = '' } = useParams()
  const [page, setPage] = useState<ParlorRecapPage | null>(null)
  const [missing, setMissing] = useState(false)
  usePalette(PARLOR_PALETTE)
  useNoIndex()

  useEffect(() => {
    let cancelled = false
    api.publicParlorRecap(slug).then(
      (p) => !cancelled && setPage(p),
      () => !cancelled && setMissing(true),
    )
    return () => {
      cancelled = true
    }
  }, [slug])

  if (missing)
    return (
      <Shell>
        <h1 className="font-display mt-10 text-3xl">This recap isn't available</h1>
        <p className="mt-3 text-muted">The link may be mistyped, or the host has stopped sharing it.</p>
        <Link to="/" className={buttonClass('ghost', 'mt-6')}>
          See the games
        </Link>
      </Shell>
    )
  if (!page) return <p className="p-10 text-center text-muted">Finding the drawings…</p>

  const { recap: r, season } = page
  const played = new Date(page.playedAt).toLocaleDateString(undefined, { day: 'numeric', month: 'long', year: 'numeric' })
  return (
    <Shell wide>
      <header className="mt-6 text-center">
        <p className="text-xs tracking-widest text-accent uppercase">An evening of parlor games</p>
        <h1 className="font-display mt-2 text-4xl break-words sm:text-6xl">🏆 {whoWon(r.players)}</h1>
        <p className="mt-2 text-muted">
          Played {played} · hosted by {page.hostName}
        </p>
      </header>

      <div className={`mt-8 grid items-start gap-6 ${season ? 'lg:grid-cols-2' : 'mx-auto max-w-2xl'}`}>
        <Section title="The scores">
          <ol className="space-y-2" data-testid="recap-scores">
            {r.players.map((p) => (
              <li key={p.name} className={`flex items-center gap-3 rounded-xl border px-4 py-3 ${p.place === 1 && p.score > 0 ? 'border-accent bg-accent/10' : 'border-line bg-surface'}`}>
                <span className="w-6 shrink-0 text-right text-muted tabular-nums">{p.place}</span>
                {p.photoUrl && <img src={p.photoUrl} alt="" className="h-10 w-10 rounded-full border border-accent object-cover" />}
                <span className="min-w-0 flex-1">
                  <span className="block truncate font-semibold">{p.name}</span>
                  {p.roundsWon > 0 && (
                    <span className="text-xs text-muted">
                      Won {p.roundsWon} {p.roundsWon === 1 ? 'round' : 'rounds'}
                    </span>
                  )}
                </span>
                <span className="font-display tabular-nums">
                  {p.score} {p.score === 1 ? 'point' : 'points'}
                </span>
              </li>
            ))}
          </ol>
        </Section>
        {season && (
          <Section title={`${season.title}, season ${season.number}`}>
            <ol className="divide-y divide-line rounded-xl border border-line bg-surface px-4" data-testid="recap-season">
              {season.players.map((p) => (
                <li key={p.name} className="flex items-baseline gap-3 py-3">
                  <span className="w-6 shrink-0 text-right text-muted tabular-nums">{p.place}</span>
                  <span className="min-w-0 flex-1 truncate">{p.name}</span>
                  <span className="font-display tabular-nums">{p.points}</span>
                </li>
              ))}
            </ol>
            <p className="mt-2 text-sm text-muted">Where they stood after this evening.</p>
          </Section>
        )}
      </div>

      {r.titles.length > 0 && (
        <Section title="What everybody went home with">
          <EveningTitles titles={r.titles} large />
        </Section>
      )}

      {r.keepsakes.length > 0 && (
        <Section title="Worth keeping">
          <ul className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3" aria-label="Drawings and answers">
            {r.keepsakes.map((k) => (
              <li key={k.id} className="rounded-xl border border-line bg-surface p-4">
                <KeepsakeCard keepsake={k} />
              </li>
            ))}
          </ul>
        </Section>
      )}

      <Section title="Round by round">
        <ol className="space-y-3" data-testid="recap-rounds">
          {r.rounds.map((round) => (
            <li key={round.number} className="rounded-xl border border-line bg-surface p-4">
              <div className="flex flex-wrap items-baseline justify-between gap-2">
                <h3 className="font-display text-xl">
                  <span className="text-sm text-muted">{round.number} · </span>
                  {round.icon} {round.game}
                </h3>
                {round.winners.length > 0 && <p className="text-sm text-muted">👑 {round.winners.join(', ')}</p>}
              </div>
              {round.moments.length > 0 && (
                <ul className="mt-2 space-y-1">
                  {round.moments.map((m, i) => (
                    <li key={i} className="flex gap-2">
                      <span aria-hidden>{m.icon}</span>
                      <span className="min-w-0 break-words">{m.text}</span>
                    </li>
                  ))}
                </ul>
              )}
            </li>
          ))}
        </ol>
      </Section>

      <section className="my-12 rounded-2xl border border-line bg-surface p-6 text-center">
        <p className="font-display text-2xl">Your turn next?</p>
        <p className="mt-2 text-muted">One TV, everyone's phones, and no app to install.</p>
        <Link to="/" className={buttonClass('primary', 'mt-4')}>
          See the games
        </Link>
      </section>
    </Shell>
  )
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="mt-8">
      <h2 className="font-display mb-4 text-2xl break-words">{title}</h2>
      {children}
    </section>
  )
}
