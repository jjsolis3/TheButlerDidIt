import type { GameChoice } from '../lib/types'

const GAMES: { id: keyof GameChoice; label: string }[] = [
  { id: 'mysteries', label: '🔍 Murder mysteries' },
  { id: 'escapeRooms', label: '🔐 Escape rooms' },
  { id: 'parlor', label: '✏️ Parlor games' },
]

/** For the admin: which of the games a host may start (#189). */
export function GamesPicker({ label, value, onChange }: { label: string; value: GameChoice; onChange: (games: GameChoice) => void }) {
  return (
    <fieldset>
      <legend className="text-sm font-semibold">{label}</legend>
      <div className="mt-1 flex flex-wrap gap-x-6">
        {GAMES.map((g) => (
          <label key={g.id} className="flex min-h-11 items-center gap-2 text-sm">
            <input type="checkbox" checked={value[g.id]} onChange={(e) => onChange({ ...value, [g.id]: e.target.checked })} />
            {g.label}
          </label>
        ))}
      </div>
    </fieldset>
  )
}
