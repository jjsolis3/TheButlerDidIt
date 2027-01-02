import type { RecordView } from '../lib/types'
import { listNames } from './cardText'

type Title = { name: string; icon: string; title: string; why: string }

/** What everybody goes home with (#196). One after another, so there's time to cheer for each. */
export function EveningTitles({ titles, me, large = false, slowly = false }: { titles: Title[]; me?: string; large?: boolean; slowly?: boolean }) {
  return (
    <ul className={`grid gap-3 ${large ? 'sm:grid-cols-2 xl:grid-cols-3' : ''}`} data-testid="titles">
      {titles.map((t, i) => (
        <li
          key={t.name}
          className={`flex items-center gap-4 rounded-xl border px-4 py-3 ${t.name === me ? 'border-accent bg-accent/10' : 'border-line bg-surface'} ${slowly ? 'fade-in' : ''}`}
          style={slowly ? { animationDelay: `${0.5 + i * 0.9}s` } : undefined}
        >
          <span aria-hidden className={large ? 'text-5xl' : 'text-3xl'}>
            {t.icon}
          </span>
          <span className="min-w-0">
            <span className={`font-display block leading-tight ${large ? 'text-2xl' : 'text-lg'}`}>{t.title}</span>
            <span className={`block break-words ${large ? 'text-lg' : 'text-sm'}`}>
              <span className="text-accent">{t.name}:</span> <span className="text-muted">{t.why}</span>
            </span>
          </span>
        </li>
      ))}
    </ul>
  )
}

/** "It was 7, by Ada." */
const before = (r: RecordView) => `It was ${r.was}${r.wasWho && r.wasWho.length > 0 ? `, by ${listNames(r.wasWho)}` : ''}.`

/** A group's records that were broken tonight (#196). */
export function NewRecords({ records, large = false }: { records: RecordView[]; large?: boolean }) {
  if (records.length === 0) return null
  return (
    <section className="fade-in rounded-2xl border border-accent bg-accent/10 px-5 py-4" data-testid="new-records">
      <h2 className={`font-display ${large ? 'text-3xl' : 'text-xl'}`}>📜 {records.length === 1 ? 'A new record!' : 'New records!'}</h2>
      <ul className={`mt-2 space-y-2 ${large ? 'text-xl' : 'text-sm'}`}>
        {records.map((r) => (
          <li key={r.title}>
            {r.icon} {r.title}: <strong className="text-accent">{r.value}</strong>, by {listNames(r.who)}. <span className="text-muted">{before(r)}</span>
          </li>
        ))}
      </ul>
    </section>
  )
}

/** On somebody's own phone: what they've never done better. */
export function OwnBests({ bests }: { bests: RecordView[] }) {
  if (bests.length === 0) return null
  return (
    <section className="rounded-xl border border-accent bg-accent/10 px-4 py-3" data-testid="own-bests">
      <h2 className="font-display text-xl">⭐ Better than you've ever done</h2>
      <ul className="mt-1 space-y-1 text-sm">
        {bests.map((r) => (
          <li key={r.title}>
            {r.icon} {r.title}: <strong className="text-accent">{r.value}</strong> <span className="text-muted">It was {r.was}.</span>
          </li>
        ))}
      </ul>
    </section>
  )
}
