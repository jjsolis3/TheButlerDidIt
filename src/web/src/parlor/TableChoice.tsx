import { inputClass } from '../components/ui'
import type { ParlorGame } from '../lib/types'
import { DECKS, HANDS, type CardTable } from './cardText'

const KEEP_PLAYING = 'keep-playing'

/**
 * How long a card game goes on, how many empty chairs the app plays for (#181), for Blackjack how many decks it's played
 * with (#173; the others have what they need), and whether phones give hints. `chairs` is how many are still empty.
 */
export function TableChoice({ game: { id: game }, table, chairs, onChange }: { game: ParlorGame; table: CardTable; chairs: number; onChange: (table: CardTable) => void }) {
  return (
    <div className="flex flex-wrap items-center gap-x-8 gap-y-3">
      <label className="flex items-center gap-3">
        <span className="text-sm font-semibold whitespace-nowrap">🃏 Hands</span>
        <select
          className={`${inputClass} w-auto`}
          value={table.hands ?? KEEP_PLAYING}
          onChange={(e) => onChange({ ...table, hands: e.target.value === KEEP_PLAYING ? null : Number(e.target.value) })}
        >
          {HANDS[game].map((n) => (
            <option key={n} value={n}>
              {n}
            </option>
          ))}
          <option value={KEEP_PLAYING}>{game === 'poker' ? 'Until one of you has it all' : 'Keep playing until I stop it'}</option>
        </select>
      </label>
      {chairs > 0 && (
        <label className="flex items-center gap-3">
          <span className="text-sm font-semibold whitespace-nowrap">🤖 Bots</span>
          <select className={`${inputClass} w-auto`} value={Math.min(table.bots, chairs)} onChange={(e) => onChange({ ...table, bots: Number(e.target.value) })}>
            {Array.from({ length: chairs + 1 }, (_, n) => (
              <option key={n} value={n}>
                {n === 0 ? 'None' : n}
              </option>
            ))}
          </select>
        </label>
      )}
      {game === 'blackjack' && (
        <label className="flex items-center gap-3">
          <span className="text-sm font-semibold">Decks</span>
          <select className={`${inputClass} w-auto`} value={table.decks} onChange={(e) => onChange({ ...table, decks: Number(e.target.value) })}>
            {DECKS.map((n) => (
              <option key={n} value={n}>
                {n}
              </option>
            ))}
          </select>
        </label>
      )}
      <label className="flex min-h-11 cursor-pointer items-center gap-3">
        <input type="checkbox" className="accent-[var(--theme-accent)]" checked={table.hints} onChange={(e) => onChange({ ...table, hints: e.target.checked })} />
        <span className="text-sm">
          <span className="font-semibold">💡 Hints</span> <span className="text-muted">on the phones, for who's learning</span>
        </span>
      </label>
    </div>
  )
}
