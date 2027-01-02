import type { GoalView } from '../lib/types'

/** A guest's goal and how it turned out, the same on the TV, the phones and the recap. `children`: buttons to vote with. */
export function GoalCard({ goal: g, large = false, children }: { goal: GoalView; large?: boolean; children?: React.ReactNode }) {
  const mark = g.done === null ? '…' : g.done ? '✓' : '✗'
  return (
    <li className={`rounded-xl border bg-surface ${large ? 'p-5' : 'p-3'} ${g.done ? 'border-accent' : 'border-line'}`} data-done={g.done ?? 'open'}>
      <div className="flex items-start gap-3">
        <span
          aria-hidden
          // Keyed, so that the stamp lands again when the table changes its mind.
          key={mark}
          className={`reveal-pop grid shrink-0 place-items-center rounded-full border-2 ${large ? 'h-11 w-11 text-2xl' : 'h-7 w-7 text-sm'} ${g.done ? 'border-accent bg-accent text-bg' : 'border-line text-muted'}`}
        >
          {mark}
        </span>
        <div className="min-w-0 flex-1">
          <p className={large ? 'font-display text-2xl leading-snug' : 'text-sm leading-relaxed'}>{g.text}</p>
          <p className={`mt-1 text-muted ${large ? 'text-base' : 'text-xs'}`}>
            <span className={g.done ? 'text-accent' : ''}>{g.done === null ? (g.yes + g.no === 0 ? 'The table decides' : '') : g.done ? 'Pulled off: 1 point' : 'Not this time'}</span>
            {g.why && <> · {g.why}</>}
            {g.yes + g.no > 0 && (
              <>
                {' '}
                · 👍 {g.yes} 👎 {g.no}
              </>
            )}
          </p>
          {children}
        </div>
      </div>
    </li>
  )
}
