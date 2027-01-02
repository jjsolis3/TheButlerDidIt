import type { CardCode, SuitCode } from '../lib/types'
import { cardFace, suitFace } from './cardText'

/** Sizes follow the font size, so a card fits wherever it's put: 2.5em by 3.5em. */
const SHAPE = 'relative inline-block h-[3.5em] w-[2.5em] shrink-0 rounded-[0.3em] shadow-md select-none'

/** A playing card (#165), drawn here: no pictures to load, and sharp at any size. Without a card, its back. */
export function PlayingCard({ card, className = '' }: { card: CardCode | null; className?: string }) {
  if (card === null)
    return (
      <span
        role="img"
        aria-label="a card, face down"
        className={`${SHAPE} border-[0.15em] border-[#f8f2e6] bg-[#6b2f2a] ${className}`}
        style={{ backgroundImage: 'repeating-linear-gradient(45deg, #ffa26055 0 0.12em, transparent 0.12em 0.4em), repeating-linear-gradient(-45deg, #ffa26055 0 0.12em, transparent 0.12em 0.4em)' }}
      />
    )
  const { rank, shape, name, red } = cardFace(card)
  return (
    <span role="img" aria-label={name} data-card={card} className={`${SHAPE} bg-[#f8f2e6] ${red ? 'text-[#b3261e]' : 'text-[#1d1a22]'} ${className}`}>
      <span aria-hidden className="absolute top-[0.12em] left-[0.22em] text-[1.05em] leading-none font-bold tracking-tighter">
        {rank}
      </span>
      <svg aria-hidden viewBox="0 0 20 20" className="absolute right-[0.22em] bottom-[0.22em] size-[1.5em] fill-current">
        <path d={shape} />
      </svg>
    </span>
  )
}

/** A suit on its own, as large as the letters around it. */
export function SuitMark({ suit, className = '' }: { suit: SuitCode; className?: string }) {
  const { shape, name, red } = suitFace(suit)
  return (
    <svg role="img" aria-label={name} viewBox="0 0 20 20" className={`inline-block size-[1em] fill-current ${red ? 'text-[#ff8a80]' : ''} ${className}`}>
      <path d={shape} />
    </svg>
  )
}

/** Where a card is still to come. */
export const CardSlot = ({ className = '' }: { className?: string }) => <span aria-hidden className={`${SHAPE} border-2 border-dashed border-line shadow-none ${className}`} />
