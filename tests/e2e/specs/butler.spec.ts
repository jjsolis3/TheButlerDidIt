import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening } from './parlor-play'

// Mind the Butler (#166): one of each team has the floor plan, covered until they tap it, and the others open doors
// together. Two players take turns at both.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

async function evening(browser: Parameters<typeof newEvening>[0], names: string[]) {
  const tv = await newEvening(browser)
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const phones: Record<string, Page> = {}
  for (const name of names) phones[name] = await joinAs(browser, code, name)
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Mind the Butler/).first().click()
  return { tv, phones }
}

const words = (page: Page, title: string | RegExp) => page.getByTestId('floor-plan').getByRole('list', { name: title }).getByRole('listitem').allInnerTexts()

/** The door's word and nothing more, but for who else points at it: a "Toast" can be on the table with a "Toaster". */
const choice = (page: Page, door: string) =>
  page.getByRole('group', { name: 'The doors' }).getByRole('button', { name: door === '✋' ? /^✋/ : new RegExp(`^${door}(\\s*👉.*)?$`) })

/** Points at a door, or at stopping. */
const point = (page: Page, door: string) => choice(page, door).click()

async function open(page: Page, door: string) {
  await point(page, door)
  await page.getByRole('button', { name: door === '✋' ? 'Stop here' : `Open “${door}”`, exact: true }).click()
  await expect(choice(page, door)).toHaveCount(0) // their phone has heard that it's open: what they point at before that doesn't count
}

async function clue(page: Page, word: string, count: number) {
  await page.getByLabel('Your clue').fill(word)
  await page.getByRole('radiogroup', { name: 'How many doors' }).getByText(String(count), { exact: true }).click()
  await page.getByRole('button', { name: `That's my clue, for ${count}` }).click()
}

test('mind the butler: the floor plan is for one of each team, and doors open when the others agree', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones } = await evening(browser, ['Ada', 'Ben', 'Cleo', 'Dev', 'Eve'])
  await expect(tv.getByText('2 minutes a clue, and 2 to open doors')).toBeVisible()
  await tv.getByRole('button', { name: 'Start Mind the Butler' }).click()

  // Whoever is asked can say no, and hasn't seen anything by then.
  await expect(tv.getByRole('heading', { name: 'Who gives the clues?' })).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/101-butler-teams-tv.png` })
  const foxes = tv.getByRole('list', { name: 'The teams' }).locator('> li').filter({ hasText: 'Foxes' })
  const asked = async (team: string) => (await tv.getByRole('list', { name: 'The teams' }).locator('> li').filter({ hasText: team }).getByRole('status').innerText()).match(/Asking (\w+)/)![1]
  const first = await asked('Foxes')
  await expect(phones[first].getByRole('heading', { name: 'Will you give the clues?' })).toBeVisible()
  await phones[first].screenshot({ path: `${SHOTS}/101-butler-asked-phone.png`, fullPage: true })
  await expect(phones[first].getByTestId('floor-plan')).toHaveCount(0)
  await phones[first].getByRole('button', { name: "I'd rather guess" }).click()
  await expect(foxes.getByRole('status')).not.toContainText(first)
  const [fox, owl] = [await asked('Foxes'), await asked('Owls')]
  for (const name of [fox, owl]) {
    await phones[name].getByRole('button', { name: 'Yes, show me the floor plan' }).click()
    await expect(phones[name].getByTestId('floor-plan')).toHaveText(/Tap to see the floor plan/)
  }

  // Covered until it's tapped. Nobody else has one, and the TV doesn't know what's behind the doors.
  await expect(tv.getByRole('heading', { name: `${fox}, one word!` })).toBeVisible()
  await expect(tv.locator('[data-kind]')).toHaveCount(0)
  await phones[fox].getByTestId('floor-plan').click()
  const mine = await words(phones[fox], 'Yours to find')
  const theirs = await words(phones[fox], /^The Owls/)
  const [butler] = await words(phones[fox], /^The butler/)
  const empty = await words(phones[fox], 'Nothing there')
  expect([mine.length, theirs.length, empty.length]).toEqual([7, 6, 6])
  for (const [name, page] of Object.entries(phones)) if (name !== fox && name !== owl) await expect(page.getByTestId('floor-plan')).toHaveCount(0)
  await phones[fox].screenshot({ path: `${SHOTS}/101-butler-clue-phone.png`, fullPage: true })

  await phones[fox].getByLabel('Your clue').fill(mine[0])
  await phones[fox].getByRole('button', { name: "That's my clue, for 1" }).click()
  await expect(phones[fox].getByText('on the board')).toBeVisible()
  await clue(phones[fox], 'zigzag', 2)

  // Two Foxes guess, and both have to agree. Who's pointing where is on the TV.
  await expect(tv.getByRole('heading', { name: 'zigzag, for 2' })).toBeVisible()
  const foxGuessers = (await foxGuessersOn(tv)).filter((n) => n !== fox)
  expect(foxGuessers).toContain(first)
  const [a, b] = foxGuessers.map((n) => phones[n])
  await point(a, mine[0])
  await expect(a.getByText(`1 of 2 for “${mine[0]}”. It takes 2.`)).toBeVisible()
  await expect(tv.getByText(`👉 ${foxGuessers[0]}`)).toBeVisible()
  await expect(b.getByText(`👉 ${foxGuessers[0]}`)).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/101-butler-pointing-tv.png` })
  await a.screenshot({ path: `${SHOTS}/101-butler-pointing-phone.png`, fullPage: true })
  await open(b, mine[0])
  await expect(tv.locator('[data-open=true]')).toHaveText([new RegExp(mine[0])])
  await expect(tv.locator('[data-open=true]')).toHaveAttribute('data-kind', 'find')

  // An empty door ends their turn.
  await point(a, empty[0])
  await open(b, empty[0])
  await expect(tv.getByRole('heading', { name: `${owl}, one word!` })).toBeVisible()
  await expect(a.getByRole('heading', { name: "The Owls' turn" })).toBeVisible()
  await a.screenshot({ path: `${SHOTS}/101-butler-waiting-phone.png`, fullPage: true })

  // The Owls' one guesser opens alone. They find one of theirs, and stop.
  const owlGuesser = Object.keys(phones).find((n) => ![fox, owl, ...foxGuessers].includes(n))!
  await clue(phones[owl], 'nimble', 3)
  await open(phones[owlGuesser], theirs[0])
  await expect(tv.locator('[data-open=true]')).toHaveCount(3)
  await open(phones[owlGuesser], '✋')
  await expect(tv.getByRole('heading', { name: `${fox}, one word!` })).toBeVisible()

  // And then the Foxes open the wrong one.
  await clue(phones[fox], 'brave', 1)
  await expect(tv.getByRole('list', { name: 'Foxes: clues so far' })).toContainText(/zigzag\s*1 of 2/)
  await tv.screenshot({ path: `${SHOTS}/101-butler-clues-tv.png` })
  await point(a, butler)
  await open(b, butler)
  await expect(tv.getByTestId('butler-result')).toContainText('The butler caught the Foxes! The Owls win.')
  await expect(tv.getByTestId('butler-result').locator('[data-kind]')).toHaveCount(20)
  await tv.screenshot({ path: `${SHOTS}/101-butler-scores-tv.png`, fullPage: true })
  await a.screenshot({ path: `${SHOTS}/101-butler-scores-phone.png`, fullPage: true })
  await expect(tv.getByTestId('scores').getByRole('listitem').first()).toContainText('3')
})

/** The names in the Foxes' panel, without the key of who gives the clues or the host's ✕. */
async function foxGuessersOn(tv: Page) {
  const names = await tv.getByRole('list', { name: 'The sides' }).locator('> li').first().locator('p > span.inline-block').allInnerTexts()
  return names.map((n) => n.replace(/[^A-Za-z]/g, ''))
}

test('mind the butler for two: each has doors of their own for the other to find', async ({ browser }) => {
  test.setTimeout(120_000)
  const { tv, phones } = await evening(browser, ['Ada', 'Ben'])
  await tv.getByRole('button', { name: 'Start Mind the Butler' }).click()
  const plans: Record<string, { mine: string[]; butler: string[] }> = {}
  for (const [name, page] of Object.entries(phones)) {
    await expect(page.getByTestId('floor-plan')).toHaveText(/Tap to see your doors/)
    await page.getByTestId('floor-plan').click()
    plans[name] = { mine: await words(page, /^Yours/), butler: await words(page, /^The butler/) }
    expect([plans[name].mine.length, plans[name].butler.length]).toEqual([5, 1])
    await page.getByRole('button', { name: 'Cover it' }).click()
  }

  // Five each: with two or three to a clue, four clues do it.
  for (let turn = 0; (await tv.getByTestId('butler-tv').count()) > 0 && turn < 7; turn++) {
    await expect(tv.getByTestId('butler-tv')).toHaveAttribute('data-turn', String(turn))
    await expect(tv.getByText(`${7 - turn} clues left, this one included`)).toBeVisible()
    const giver = (await tv.getByTestId('butler-tv').getByRole('heading').innerText()).split(',')[0]
    const other = Object.keys(phones).find((n) => n !== giver)!
    const find = plans[giver].mine.splice(0, 3)
    await clue(phones[giver], `clue${'abcdefg'[turn]}x`, find.length)
    if (turn === 0) {
      // Your own are for the other to find.
      await point(phones[other], plans[other].mine[0])
      await expect(phones[other].getByText("You know what's behind that one")).toBeVisible()
      await phones[other].screenshot({ path: `${SHOTS}/101-butler-two-phone.png`, fullPage: true })
      await tv.screenshot({ path: `${SHOTS}/101-butler-two-tv.png` })
    }
    for (const door of find) await open(phones[other], door)
    if (plans[giver].mine.length > 0) await open(phones[other], '✋')
    await expect(tv.locator(`[data-turn="${turn}"]`)).toHaveCount(0)
  }
  await expect(tv.getByTestId('butler-result')).toContainText('You found everything!')
  await expect(tv.getByTestId('scores')).toContainText('3')
  await tv.screenshot({ path: `${SHOTS}/101-butler-two-scores-tv.png`, fullPage: true })
})
