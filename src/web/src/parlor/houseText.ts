import type { HousePart, HouseView } from '../lib/types'

/** What everyone can be in Nobody Leaves This House. */
export const PARTS: Record<HousePart, { icon: string; name: string }> = {
  guest: { icon: '🍰', name: 'guest' },
  culprit: { icon: '🦝', name: 'culprit' },
  inspector: { icon: '🔎', name: 'inspector' },
  housekeeper: { icon: '🗝️', name: 'housekeeper' },
}

/** "a guest", "the inspector", and "one of the culprits" when there are two. */
export const aPart = (part: HousePart, culprits: number) => (part === 'guest' ? 'a guest' : part === 'culprit' && culprits > 1 ? 'one of the culprits' : `the ${PARTS[part].name}`)

export const listOf = (names: string[]) => (names.length < 2 ? names.join('') : `${names.slice(0, -1).join(', ')} and ${names.at(-1)}`)

/** What the vote decided, in a sentence. */
export const verdictOf = ({ sent, culprits }: HouseView) => (sent ? `${sent.name} goes to the cellar, and was ${aPart(sent.part, culprits)}.` : 'You couldn’t agree, so nobody goes to the cellar.')

/** What the TV reads out loud. The first night it sets the scene, unless the butler does. */
export function houseAloud(house: HouseView, butler: boolean): string | null {
  const { stage, night, news, culprits } = house
  if (stage === 'night') return night > 1 ? 'Lights out. Everybody tap a name.' : butler ? null : `Welcome to ${house.house}. ${house.why} Nobody leaves this house tonight.`
  if (stage === 'day' && news)
    return [news.line, news.taken && news.part ? `${news.taken} was ${aPart(news.part, culprits)}.` : '', `And something is missing: ${house.loot.at(-1)}.`].filter(Boolean).join(' ')
  return stage === 'verdict' ? verdictOf(house) : null
}
