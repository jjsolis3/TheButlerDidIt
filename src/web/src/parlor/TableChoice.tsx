import { inputClass } from '../components/ui'
import { DECKS, HANDS, type CardTable } from './cardText'

const KEEP_PLAYING = 'keep-playing'

/** How long a card game goes on, and for Blackjack how many decks it's played with (#173). Poker always has one. */
export function TableChoice({ game, table, onChange }: { game: string; table: CardTable; onChange: (table: CardTable) => void }) {
  return (
    <div className="flex flex-wrap items-center gap-x-8 gap-y-3">
      <label className="flex items-center gap-3">
        <span className="text-sm font-semibold whitespace-nowrap">🃏 Hands</span>
        <select
          className={`${inputClass} w-auto`}
          value={table.hands ?? KEEP_PLAYING}
          onChange={(e) => onChange({ ...table, hands: e.target.value === KEEP_PLAYING ? null : Number(e.target.value) })}
        >
          {HANDS.map((n) => (
            <option key={n} value={n}>
              {n}
            </option>
          ))}
          <option value={KEEP_PLAYING}>{game === 'poker' ? 'Until one of you has it all' : 'Keep playing until I stop it'}</option>
        </select>
      </label>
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
    </div>
  )
}
