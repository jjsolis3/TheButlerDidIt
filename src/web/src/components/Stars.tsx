/** One to five stars to tap: a radio group, so it also works with a keyboard and a screen reader. */
export function Stars({ label, value, onChange, size = 'text-3xl' }: { label: string; value: number; onChange: (stars: number) => void; size?: string }) {
  return (
    <div className="flex gap-1" role="radiogroup" aria-label={label}>
      {[1, 2, 3, 4, 5].map((n) => (
        <button
          key={n}
          type="button"
          role="radio"
          aria-checked={value === n}
          aria-label={`${n} star${n === 1 ? '' : 's'}`}
          onClick={() => onChange(n)}
          className={`min-h-11 min-w-11 leading-none ${size} ${n <= value ? 'text-accent' : 'text-line'}`}
        >
          ★
        </button>
      ))}
    </div>
  )
}
