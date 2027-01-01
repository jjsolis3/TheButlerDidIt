import { expect, test } from '@playwright/test'
import { mkdirSync, readFileSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening, phone } from './parlor-play'

// A host's own decks (#164): the AI writes one about their evening (here the fake AI, which always writes the same), the
// games deal from it, and the host can read it, change it, write another by hand, and swap decks on the TV.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

const written = JSON.parse(readFileSync('../../src/ButlerDidIt.Ai/Fake/FakeParlorDeck.json', 'utf8')) as { title: string; doodleRelay: string[]; slipUp: string[] }

test('parlor decks: one written about the evening is dealt, and one by hand takes over', async ({ browser }) => {
  test.setTimeout(120_000)
  const tv = await newEvening(browser)

  // Nothing of their own yet: the games' cards are picked.
  await expect(tv.getByRole('radio', { name: /come with the games/ })).toBeChecked()
  await tv.getByRole('button', { name: /Write a deck about your group/ }).click()
  await expect(tv.getByRole('button', { name: 'Write my deck' })).toBeDisabled()
  await tv.getByLabel("What's the evening about?").fill('Our trip to Mexico, where Dad lost the car keys twice')
  await tv.getByRole('button', { name: 'Write my deck' }).click()
  await expect(tv.getByText("It's picked for this evening.")).toBeVisible({ timeout: 30_000 })
  await expect(tv.getByRole('radio', { name: new RegExp(written.title) })).toBeChecked()
  await tv.screenshot({ path: `${SHOTS}/99-decks-written.png`, fullPage: true })
  await tv.setViewportSize(phone.viewport)
  await tv.screenshot({ path: `${SHOTS}/99-decks-written-phone.png`, fullPage: true })

  // One more, by hand, from My decks. A board without enough words can't be saved, and nothing typed is lost.
  await tv.goto('/parlor/decks')
  await expect(tv.getByRole('list', { name: 'Your decks' })).toContainText(written.title)
  await expect(tv.getByTestId('cards-seen')).toContainText("haven't had any")
  await tv.getByRole('link', { name: /Write one myself/ }).click()
  await tv.getByLabel('Name').fill("Grandma's 70th")
  await tv.getByLabel(/Something to draw/).fill('Grandma on a motorbike\nThe burnt birthday cake')
  await tv.getByRole('button', { name: '+ Add a board' }).click()
  await tv.getByLabel('Topic').fill('Cousins')
  await tv.getByLabel(/Words: 0 of 16/).fill('Ana\nLuis')
  await expect(tv.getByLabel(/Words: 2 of 16/)).toBeVisible()
  await tv.getByRole('button', { name: 'Save' }).click()
  await expect(tv.getByRole('alert')).toContainText('“Cousins” needs 16 words, and has 2')
  await tv.screenshot({ path: `${SHOTS}/99-decks-editor-phone.png`, fullPage: true })
  await tv.getByRole('button', { name: 'Remove this board' }).click()

  // Trivia needs its three wrong answers (#176).
  const trivia = tv.getByRole('group', { name: 'Ring for Service' })
  await trivia.getByRole('button', { name: '+ Add a question' }).click()
  await tv.getByLabel('Question', { exact: true }).fill('Where did Grandma learn to drive?')
  await tv.getByLabel('The right answer').fill('In a tractor')
  await tv.getByLabel(/Wrong answers: 0 of 3/).fill('In a taxi\nIn a car park')
  await tv.getByRole('button', { name: 'Save' }).click()
  await expect(tv.getByRole('alert')).toContainText('needs 3 wrong answers')
  await tv.getByLabel(/Wrong answers: 2 of 3/).fill('In a taxi\nIn a car park\nShe never did')
  await trivia.scrollIntoViewIfNeeded()
  await tv.screenshot({ path: `${SHOTS}/99-decks-trivia-phone.png` })
  await tv.getByRole('button', { name: 'Save' }).click()
  await tv.waitForURL('**/parlor/decks')
  await expect(tv.getByRole('list', { name: 'Your decks' }).getByRole('listitem').first()).toContainText('2 to draw · 1 trivia question')
  await tv.screenshot({ path: `${SHOTS}/99-decks-mine-phone.png`, fullPage: true })

  // "Play it" opens the party page with that deck picked. The TV names it, and the host changes it before the first round.
  await tv.setViewportSize({ width: 1920, height: 1080 })
  await tv.getByRole('listitem').filter({ hasText: "Grandma's 70th" }).getByRole('link', { name: 'Play it' }).click()
  await expect(tv.getByRole('radio', { name: /Grandma's 70th/ })).toBeChecked()
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  await expect(tv.getByText("🎴 Grandma's 70th")).toBeVisible()
  const phones = [await joinAs(browser, code, 'Ada'), await joinAs(browser, code, 'Ben'), await joinAs(browser, code, 'Cleo')]
  await tv.getByLabel('🎴 Cards').selectOption({ label: written.title })
  await expect(tv.getByText(`🎴 ${written.title}`)).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/99-decks-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Doodle Relay' }).click()
  for (const p of phones) expect(written.doodleRelay).toContain((await p.getByTestId('phrase').textContent())!.replace(/[“”]/g, ''))

  // The next evening, with the games' own cards: those are remembered, and can be dealt afresh.
  await tv.goto('/host/new?game=parlor')
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const next = tv.url().split('/').pop()!
  for (const name of ['Dev', 'Eve', 'Fay']) await joinAs(browser, next, name)
  await tv.getByRole('button', { name: 'Start Doodle Relay' }).click()
  await expect(tv.getByTestId('passing')).toBeVisible()
  await tv.goto('/parlor/decks')
  await expect(tv.getByTestId('cards-seen')).toContainText('Your parties have had 3 of')
  await tv.getByRole('button', { name: /Deal them all again/ }).click()
  await expect(tv.getByTestId('cards-seen')).toContainText("haven't had any")
  await tv.getByRole('button', { name: "Delete Grandma's 70th" }).click()
  await expect(tv.getByRole('list', { name: 'Your decks' })).not.toContainText("Grandma's 70th")
})
