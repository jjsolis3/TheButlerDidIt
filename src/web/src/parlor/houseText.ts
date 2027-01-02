import type { HousePart, HousePartView, HouseStageName, HouseView } from '../lib/types'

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

/** The parts of a night and a day, in the order they come round (#187). The TV shows which one it is. */
export const STEPS: { stage: HouseStageName; title: string }[] = [
  { stage: 'night', title: '🕯️ Night: tap a name' },
  { stage: 'day', title: '☀️ Day: talk, then vote' },
  { stage: 'verdict', title: '🔒 Somebody goes to the cellar' },
]

/** How a game goes, for people who have never played it: on the TV before the first night, and on every phone at any time. */
export const howItGoes = (nights: number) => [
  { icon: '🕯️', title: 'At night', text: 'everybody taps a name on their phone, whoever they are. What your tap does is on your secret card.' },
  { icon: '📰', title: 'In the morning', text: 'the TV says what has been stolen, and who was locked in the cellar. Whoever is down there can’t vote any more.' },
  { icon: '🗳️', title: 'By day', text: `you talk it over, out loud, and vote. Most votes goes to the cellar, and the TV says who they were. Then it’s night again: ${nights} nights in all.` },
]

/** Who wins, and when. */
export const whoWins = (culprits: number, nights: number) => [
  { icon: '🔎', title: 'The guests win', text: culprits > 1 ? 'as soon as both culprits are in the cellar.' : 'as soon as the culprit is in the cellar.' },
  { icon: '🦝', title: culprits > 1 ? 'The culprits win' : 'The culprit wins', text: `${culprits > 1 ? 'if one of them is' : 'if they’re'} still free after night ${nights}, or when there aren’t enough guests left to outvote them.` },
]

/**
 * What to do now (#187), the same words for everybody: whoever looks at somebody else's phone must not learn anything from
 * it. What's different for each part is on their card.
 */
export function whatToDo({ stage, nights, night }: HouseView, { inCellar, done }: { inCellar: boolean; done: boolean }): string[] {
  if (stage === 'briefing')
    return done
      ? ['The first night begins when everyone has read their card.', 'You can look at yours again at any time.']
      : ['Tap the card. It says who you are, what you can do and how you win. Don’t let anyone see it!', 'Read how it goes, on the TV or below.', 'Then tap the button. The first night begins when everyone is ready.']
  if (stage === 'night') {
    if (inCellar) return ['Nothing tonight: you’re locked up.', 'In the morning you can knock for whoever you suspect, and the TV shows it. You still win with your side.']
    return done ? ['Say nothing. The morning comes when everyone has tapped a name.'] : ['Look at your card: it says what your tap does tonight.', 'Pick a name below, and tap the button. Everybody does this, so nobody can tell who’s who.']
  }
  if (stage === 'day') {
    if (inCellar) return ['Listen to the others, and knock for whoever you suspect. The TV shows it to everybody.', 'You can’t vote, but you still win with your side.']
    return done
      ? ['You can still talk the others into something, or out of it.', 'When everyone has voted, the TV says who goes to the cellar.']
      : ['Look at the TV: what happened in the night?', 'Talk about it, out loud. Who do you suspect, and why? Somebody here is lying.', 'Then vote below. Most votes goes to the cellar. With a tie, nobody does.']
  }
  return [night >= nights ? 'The storm is over: this was the last vote.' : 'If anyone who did it is still free, another night begins.']
}

/** Something to start talking with, for a room that has nothing to go on. */
export const talkAbout = (night: number) =>
  ['Nothing to go on yet? Ask everyone whose name they tapped last night, and why. Somebody has to make something up.', 'Who was very sure yesterday, and who only went along? Who changed the subject?'][night - 1] ??
  'Who has hardly been suspected by anyone? Who would want the people in the cellar out of the way?'

/** What's on a player's card: who they are, what to do with it right now, and how they win. About as much for each of them. */
export function onTheCard({ stage, culprits }: HouseView, { part, practice }: HousePartView): string[] {
  const more = culprits > 1
  const who = {
    culprit: 'It was you! You take the silver, and lock people in the cellar.',
    inspector: 'Every night you find out whether one of the others did it.',
    housekeeper: 'Every night you keep one of the others out of the cellar.',
    guest: 'You had nothing to do with it. Help the others find out who did.',
  }[part]
  const tonight = {
    culprit: practice ? 'The first night, only the silver goes: tap anyone. After that, whoever you tap is locked up.' : 'Tap who should be locked in the cellar tonight.',
    inspector: practice ? 'You start on the second night: on the first one, tap anyone.' : 'Tap whoever you want to know about. The answer is on this card in the morning.',
    housekeeper: practice ? 'The first night everyone is safe: tap anyone. After that, whoever you tap can’t be locked up.' : 'Tap who you want to keep safe tonight. Somebody else every night, and never yourself.',
    guest: 'At night, tap whoever you suspect. The TV says in the morning who was suspected most.',
  }[part]
  const today = {
    culprit: 'Look innocent. Suspect somebody else, out loud, and get the others to vote for them.',
    inspector: 'What you know is on this card. Use it, but if you say who you are, you may be the next to go.',
    housekeeper: 'Nobody locked up last night? That may have been you. Be careful who you tell.',
    guest: 'Ask questions. Who is too quiet, and who is too sure? Get the others to vote with you.',
  }[part]
  const wins = part === 'culprit' ? (more ? 'You win if one of you is still free when the storm is over.' : 'You win if you’re still free when the storm is over.') : more ? 'You win when both culprits are in the cellar.' : 'You win when the culprit is in the cellar.'
  return stage === 'briefing' ? [who, tonight, wins] : stage === 'night' ? [tonight, wins] : [today, wins]
}

/** What the vote decided, in a sentence. */
export const verdictOf = ({ sent, culprits }: HouseView) => (sent ? `${sent.name} goes to the cellar, and was ${aPart(sent.part, culprits)}.` : 'You couldn’t agree, so nobody goes to the cellar.')

/** What the TV reads out loud. Before the first night it sets the scene, unless the butler does. */
export function houseAloud(house: HouseView, butler: boolean): string | null {
  const { stage, news, culprits } = house
  if (stage === 'briefing') return butler ? null : `Welcome to ${house.house}. ${house.why} Nobody leaves this house tonight. Look at your card, and say when you're ready.`
  if (stage === 'night') return 'Lights out. Everybody tap a name.'
  if (stage === 'day' && news)
    return [news.line, news.taken && news.part ? `${news.taken} was ${aPart(news.part, culprits)}.` : '', `And something is missing: ${house.loot.at(-1)}.`, 'Who did it? Talk it over, and then vote.'].filter(Boolean).join(' ')
  return stage === 'verdict' ? verdictOf(house) : null
}
