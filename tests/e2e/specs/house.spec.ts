import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { gathered } from './parlor-play'

// A game of Nobody Leaves This House (#178): two nights, a wrong vote, a knock from the cellar, and the culprit is caught.
// What anybody is shows on their own card, while it's open, and nowhere else.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

const NAMES = ['Ada', 'Ben', 'Cleo', 'Dev', 'Eve']

test('nobody leaves this house: taps in the dark, a vote by day, and the cellar knocks', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones } = await gathered(browser, 'Nobody Leaves This House', 'No clock', NAMES)
  await tv.screenshot({ path: `${SHOTS}/99-house-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Nobody Leaves This House' }).click()
  const board = tv.getByTestId('house-tv')
  // First of all, how it goes (#187), and time to read a card.
  await expect(board).toContainText('Before the first night')
  await expect(board).toContainText('The culprit wins if they’re still free after night 3')
  await expect(board).toContainText('0 of 5 are ready')
  await tv.screenshot({ path: `${SHOTS}/99-house-briefing-tv.png` })

  const seat = (name: string) => phones[NAMES.indexOf(name)]
  const parts = new Map<string, string>()
  for (const name of NAMES) {
    const card = seat(name).getByTestId('role-card')
    await card.click()
    await expect(card).toContainText('You are')
    const text = await card.innerText()
    const part = ['culprit', 'inspector', 'housekeeper', 'A guest'].find((p) => text.split('\n').some((line) => line.includes(p) && line.length < 20))!
    parts.set(name, part)
    await seat(name).screenshot({ path: `${SHOTS}/99-house-card-${part.replace('A ', '')}-phone.png`, fullPage: true })
    await card.click()
  }
  const the = (part: string) => NAMES.filter((n) => parts.get(n) === part)
  const [culprit] = the('culprit')
  const [keeper] = the('housekeeper')
  const [guest, other] = the('A guest')
  expect([the('culprit').length, the('inspector').length, the('housekeeper').length, the('A guest').length]).toEqual([1, 1, 1, 2])

  // With the cards face down, all the phones look the same but for the names on them.
  const allAlike = async () => {
    const screens = await Promise.all(phones.map((p) => p.getByTestId('house-phone').evaluate((e) => e.innerHTML)))
    const plain = screens.map((html) => NAMES.reduce((h, n) => h.replaceAll(n, '?'), html).replace(/value="[^"]*"/g, ''))
    expect(new Set(plain).size).toBe(1)
  }
  await allAlike()
  await phones[0].screenshot({ path: `${SHOTS}/99-house-briefing-phone.png`, fullPage: true })
  for (const p of phones.slice(0, 4)) await p.getByRole('button', { name: /I'm ready/ }).click()
  await expect(board).toContainText('4 of 5 are ready')
  await expect(phones[0].getByText('1 still reading…')).toBeVisible()
  await phones[4].getByRole('button', { name: /I'm ready/ }).click()
  await expect(board).toContainText('Night 1 of 3')
  await expect(board).toContainText('0 of 5 have tapped')
  await tv.screenshot({ path: `${SHOTS}/99-house-night-tv.png` })
  for (const p of phones) await expect(p.getByTestId('what-now')).toContainText('it says what your tap does tonight')
  await allAlike()
  await phones[0].screenshot({ path: `${SHOTS}/99-house-night-phone.png`, fullPage: true })

  const tap = async (name: string, target: string) => {
    await seat(name).getByRole('radiogroup', { name: "Who's on your mind tonight?" }).getByText(target, { exact: true }).click()
    await seat(name).getByRole('button', { name: `Tap ${target}` }).click()
    await expect(seat(name).getByRole('heading', { name: /Good night|Who did it/ })).toBeVisible()
  }
  const vote = async (name: string, target: string) => {
    await seat(name).getByRole('radiogroup', { name: 'Who goes to the cellar?' }).getByText(target, { exact: true }).click()
    await seat(name).getByRole('button', { name: /^Vote for/ }).click()
  }
  const anyone = (name: string) => NAMES.find((n) => n !== name && n !== culprit)!

  // The first night: one thing is gone, and nobody is missing.
  for (const name of NAMES) await tap(name, name === guest || name === other ? culprit : anyone(name))
  await expect(board).toContainText('Day 1 of 3')
  await expect(board).toContainText(`the guests suspected ${culprit} most`)
  await expect(board.getByTestId('what-now')).toContainText('Talk it over, out loud')
  await allAlike()
  await expect(tv.getByRole('region', { name: 'Upstairs' }).getByRole('listitem')).toHaveCount(5)
  await expect(tv.getByRole('region', { name: 'In the cellar' })).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/99-house-day-tv.png` })
  await seat(guest).screenshot({ path: `${SHOTS}/99-house-vote-phone.png`, fullPage: true })

  // They get the wrong one.
  for (const name of NAMES) await vote(name, name === other ? culprit : name === guest ? 'Nobody, today' : guest)
  await expect(board.getByRole('heading', { name: `${guest} goes to the cellar` })).toBeVisible()
  await expect(board).toContainText('They were a guest.')
  await tv.screenshot({ path: `${SHOTS}/99-house-verdict-tv.png` })
  await seat(other).getByRole('button', { name: 'Go on' }).click()

  // The second night: the one in the cellar has nothing to tap, and the housekeeper picks the wrong door.
  await expect(board).toContainText('Night 2 of 3')
  await expect(seat(guest).getByRole('heading', { name: 'It’s dark down here' })).toBeVisible()
  const [inspector] = the('inspector')
  await tap(culprit, other)
  await tap(other, culprit)
  await tap(keeper, inspector)
  await expect(board).toContainText('3 of 4 have tapped')
  await tap(inspector, culprit)
  await expect(board).toContainText('Day 2 of 3')
  await expect(board).toContainText(`${other} was a guest.`)
  await expect(tv.getByRole('region', { name: 'In the cellar' }).getByRole('listitem')).toHaveCount(2)

  // The inspector has found out. It's on their card, and on no other.
  const card = seat(inspector).getByTestId('role-card')
  await card.click()
  await expect(card).toContainText(`Night 2: ${culprit} did it!`)
  await seat(inspector).screenshot({ path: `${SHOTS}/99-house-inspector-phone.png`, fullPage: true })
  await expect(tv.getByText('did it!')).toHaveCount(0)

  // The cellar knocks, and can change its mind.
  const suspects = seat(guest).getByRole('group', { name: 'Who do you suspect?' })
  await suspects.getByRole('button', { name: keeper }).click()
  await expect(board).toContainText(`knocks for ${keeper}`)
  await suspects.getByRole('button', { name: culprit }).click()
  await expect(board).toContainText(`knocks for ${culprit}`)
  await expect(board).not.toContainText(`knocks for ${keeper}`)
  await seat(guest).screenshot({ path: `${SHOTS}/99-house-cellar-phone.png`, fullPage: true })
  await tv.screenshot({ path: `${SHOTS}/99-house-day2-tv.png` })

  await vote(inspector, culprit)
  await vote(keeper, culprit)
  await vote(culprit, 'Nobody, today')
  await expect(board.getByRole('heading', { name: `${culprit} goes to the cellar` })).toBeVisible()
  await expect(board).toContainText('They were the culprit!')
  await tv.getByRole('button', { name: 'Go on' }).click()

  const result = tv.getByTestId('house-result')
  await expect(result).toContainText(`It was ${culprit}!`)
  await expect(result).toContainText('on day 2. The guests win!')
  const points = async (page: Page, name: string) => (await page.getByTestId('house-result').getByRole('listitem').filter({ hasText: name }).innerText()).match(/\+(\d)/)![1]
  expect([await points(tv, culprit), await points(tv, other), await points(tv, guest), await points(tv, keeper)]).toEqual(['0', '2', '3', '3'])
  await expect(seat(guest).getByTestId('house-result')).toContainText(`${guest} (guest) (you)`)
  await tv.screenshot({ path: `${SHOTS}/99-house-result-tv.png` })
})
