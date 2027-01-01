import type { ButlerClueView, ButlerView, DoorKind } from '../lib/types'

/** Pointing at this means: let's stop here (MindTheButler.Stop). */
export const STOP = -1

/** Each side's color, by its place. Never the only thing that says whose a door is: there's an icon or a name with it. */
const SIDES = [
  { door: 'border-accent bg-accent/20', text: 'text-accent' },
  { door: 'border-sky-400 bg-sky-400/20', text: 'text-sky-300' },
  { door: 'border-emerald-400 bg-emerald-400/20', text: 'text-emerald-300' },
]
export const sideText = (side: number) => SIDES[side].text
export const sideDoor = (side: number) => SIDES[side].door

/** How a door looks once what's behind it may be known. */
export const doorClass = (kind: DoorKind | null, side: number | null) =>
  kind === 'butler' ? 'border-red-400 bg-red-500/25' : kind === 'find' && side !== null ? sideDoor(side) : kind === 'empty' ? 'border-dashed border-line text-muted' : 'border-line bg-surface'

/** What's behind a door, for the icon next to its word and for who can't see it. */
export function behind(game: ButlerView, kind: DoorKind, side: number | null): { icon: string; label: string } {
  if (kind === 'butler') return { icon: '🛎️', label: 'the butler' }
  if (kind === 'empty' || side === null) return { icon: '·', label: 'nothing' }
  const { name } = game.sides[side]
  return game.together ? { icon: '🔑', label: `${name}'s` } : { icon: name === 'Foxes' ? '🦊' : '🦉', label: `the ${name}'` }
}

/** "ocean, for 3". A clue the host hid keeps its number. */
export const clueText = (c: ButlerClueView) => `${c.hidden ? '🙈 Hidden' : c.text}, for ${c.count}`

/** The name of who gives a side's clues. */
export const giver = (game: ButlerView, side: number) => game.sides[side].seats.find((s) => s.seatId === game.sides[side].clueGiver)?.name ?? ''

/** Everyone who may open doors this turn (MindTheButler.Openers). */
export const openers = (game: ButlerView) =>
  game.together ? game.sides.flatMap((s, i) => (i === game.up ? [] : s.seats)) : game.sides[game.up].seats.filter((s) => s.seatId !== game.sides[game.up].clueGiver)

/** Who's pointing at a door, or at stopping here. */
export const pointingAt = (game: ButlerView, door: number) => openers(game).filter((s) => s.pointing === door)

/** How it ended, in a sentence. */
export function outcomeText(game: ButlerView) {
  const [won, lost] = game.winner === null ? [null, null] : [game.sides[game.winner], game.sides[1 - game.winner]]
  switch (game.outcome) {
    case 'allFound':
      return won ? `The ${won.name} win!` : 'You found everything!'
    case 'caught':
      return lost && won ? `The butler caught the ${lost.name}! The ${won.name} win.` : 'The butler caught you!'
    case 'outOfClues':
      return 'Out of clues!'
    default:
      return 'The round was called off.'
  }
}
