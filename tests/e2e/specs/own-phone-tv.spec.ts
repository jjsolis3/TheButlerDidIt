import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { draw, gathered, phone, startGame } from './parlor-play'

// A guest who isn't in the room opens the TV on their own phone (#192), and goes back to their own screen without losing
// anything. In a parlor game, a mystery and an escape room.

const SHOTS = 'screenshots/own-phone-tv'
mkdirSync(SHOTS, { recursive: true })

const seeTv = (p: Page) => p.getByRole('button', { name: '📺 See the TV' }).click()
const back = (p: Page) => p.getByRole('button', { name: '📱 Back to my phone' })
const news = (p: Page) => p.getByRole('button', { name: '📱 Something new on my phone' })
const palette = (p: Page) => p.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue('--theme-bg').trim())

test('a parlor game: a half-finished drawing is still there after a look at the TV', async ({ browser }) => {
  const { tv, phones } = await gathered(browser, 'Doodle Relay', 'No clock', ['Ada', 'Ben', 'Cy'])
  const [ada, ben, cy] = phones
  await startGame(tv, 'Doodle Relay')
  await draw(ada, [[[0.2, 0.2], [0.8, 0.8]], [[0.8, 0.2], [0.2, 0.8]]])
  const undo = ada.getByRole('button', { name: /Undo/ })
  await expect(undo).toBeEnabled()

  await seeTv(ada)
  await expect(back(ada)).toBeVisible()
  await expect(ada.getByRole('button', { name: /^Cheer/ }).first()).toBeVisible()
  // It's the TV, but not the host's: nothing here runs the game.
  await expect(ada.getByRole('button', { name: /Go on without|End the round|Stop this round/ })).toHaveCount(0)
  await ada.screenshot({ path: `${SHOTS}/1-parlor.png` })
  await back(ada).click()
  await expect(ada.getByTestId('paper')).toBeVisible()
  await expect(undo).toBeEnabled() // both lines are still on the page

  // While Cy looks at the TV, everybody else hands in: their own screen has something new, and the button says so.
  await seeTv(cy)
  await expect(back(cy)).toBeVisible()
  for (const p of [ada, ben]) {
    if (p === ben) await draw(ben, [[[0.3, 0.3], [0.6, 0.7]]])
    await p.getByRole('button', { name: "I'm done: pass it on" }).click()
  }
  await cy.screenshot({ path: `${SHOTS}/2-parlor-waiting.png` })
})

test('a mystery and an escape room: the same button, the same way back', async ({ browser }) => {
  test.setTimeout(150_000)
  const host = await (await browser.newContext({ viewport: { width: 1920, height: 1080 } })).newPage()
  host.on('dialog', (d) => d.accept())
  await host.goto('/login')
  await host.getByRole('button', { name: 'Create an account' }).click()
  await host.getByLabel('Your name').fill('Faraway Fern')
  await host.getByLabel('Email').fill(`own-tv-${Date.now()}@example.com`)
  await host.getByLabel('Password').fill('password123')
  await host.getByRole('button', { name: 'Create account' }).click()
  await host.waitForURL('**/host/new')

  const join = async (code: string, name: string) => {
    const p = await (await browser.newContext(phone)).newPage()
    await p.goto(`/join/${code}`)
    await p.getByLabel('Your name').fill(name)
    await p.getByRole('button', { name: 'Take my seat' }).click()
    await p.waitForURL(`**/play/${code}`)
    return p
  }

  // ---- The mystery. The phone keeps the story's colours either way.
  await host.getByLabel('Version', { exact: true }).selectOption('death-at-blackwood-manor')
  await host.getByRole('button', { name: 'Create party and get the invite code' }).click()
  await host.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const mystery = host.url().split('/').pop()!
  const guests = [await join(mystery, 'Ada'), await join(mystery, 'Ben'), await join(mystery, 'Cy')]
  const ada = guests[0]
  await expect(ada.getByText('Choose your character')).toBeVisible()
  const colours = await palette(ada)
  await seeTv(ada)
  await expect(back(ada)).toBeVisible()
  await expect(ada.getByText('3 of up to 8 guests')).toBeVisible()
  await expect(ada.getByRole('button', { name: 'Begin the evening' })).toHaveCount(0)
  await expect(ada.getByRole('button', { name: 'Add a pass-and-play guest' })).toHaveCount(0)
  expect(await palette(ada)).toBe(colours)

  await host.getByRole('button', { name: 'Begin the evening' }).click()
  await expect(ada.getByRole('heading', { name: 'The suspects', exact: true })).toBeVisible()
  await expect(ada.getByText(/Tap to (begin|continue)/)).toHaveCount(0) // the sound is the TV's: nothing to unlock here
  await ada.screenshot({ path: `${SHOTS}/3-mystery.png` })
  await news(ada).click()
  await expect(ada.getByRole('button', { name: 'Secrets' })).toBeVisible()
  expect(await palette(ada)).toBe(colours)

  // Somebody the host removes while they're looking at the TV is told so, on their own screen.
  await seeTv(guests[2])
  await host.getByRole('button', { name: '👥 Guests' }).click()
  await host.locator('li', { hasText: 'Cy' }).getByRole('button', { name: 'Had to leave' }).click()
  await host.getByRole('button', { name: 'Yes, Cy has gone' }).click()
  await expect(guests[2].getByRole('navigation', { name: 'Cheer' })).toHaveCount(0)
  await guests[2].screenshot({ path: `${SHOTS}/4-removed.png` })

  // ---- The escape room.
  await host.goto('/host/new')
  await host.getByRole('tab', { name: /Escape room/ }).click()
  await host.getByRole('button', { name: /The Workshop/ }).click()
  await host.getByRole('button', { name: 'Create the escape room and get the invite code' }).click()
  await host.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const room = host.url().split('/').pop()!
  const dee = await join(room, 'Dee')
  await seeTv(dee)
  await expect(back(dee)).toBeVisible()
  await expect(dee.getByRole('button', { name: /Start the clock/ })).toHaveCount(0)
  await dee.screenshot({ path: `${SHOTS}/5-escape.png` })
  await back(dee).click()
  await expect(dee.getByRole('navigation', { name: 'Cheer' })).toHaveCount(0)
})
