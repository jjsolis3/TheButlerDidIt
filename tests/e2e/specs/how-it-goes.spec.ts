import { expect, test } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { gathered } from './parlor-play'

// Before the first round of a game (#191): everybody reads how it goes, on the TV and on their own phone, and no clock runs.

const SHOTS = 'screenshots/how-it-goes'
mkdirSync(SHOTS, { recursive: true })

test('a game is explained first, and starts when everybody has read it', async ({ browser }) => {
  const { tv, phones } = await gathered(browser, 'Flock Together', 'Quick', ['Ada', 'Ben', 'Cy'])
  await tv.getByRole('button', { name: 'Start Flock Together' }).click()

  const rules = tv.getByTestId('rules-tv')
  await expect(rules.getByRole('heading', { name: /Flock Together/ })).toBeVisible()
  await expect(rules).toContainText('0 of 3 have tapped “Got it”')
  await expect(tv.getByTestId('flock-tv')).toHaveCount(0) // not dealt yet, so there's no question to peek at
  for (const p of phones) await expect(p.getByTestId('rules-phone')).toContainText('Odd Duck')
  await phones[0].screenshot({ path: `${SHOTS}/phone.png`, fullPage: true })

  await phones[0].getByRole('button', { name: 'Got it' }).click()
  await expect(phones[0].getByText('Waiting for Ben and Cy.')).toBeVisible()
  await expect(rules).toContainText('1 of 3 have tapped “Got it”')
  await tv.screenshot({ path: `${SHOTS}/tv.png` })

  // The host would rather play something else, and then changes their mind again.
  await tv.getByRole('button', { name: 'Pick another game' }).click()
  await expect(phones[1].getByText("You're in, Ben.")).toBeVisible()
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText('Flock Together').click()
  await tv.getByRole('button', { name: 'Start Flock Together' }).click()

  for (const p of phones) await p.getByRole('button', { name: 'Got it' }).click()
  await expect(rules).toHaveCount(0)
  for (const p of phones) await expect(p.getByRole('textbox')).toBeVisible()
})

test('every explanation fits a small TV, with the start button on it', async ({ browser }) => {
  const { tv } = await gathered(browser, 'Doodle Relay', 'Quick', ['Ada', 'Ben', 'Cy', 'Dee'], true)
  await tv.setViewportSize({ width: 1280, height: 720 })
  const games = await tv.getByRole('radiogroup', { name: 'Game' }).locator('label').allInnerTexts()
  expect(games.length).toBeGreaterThan(12)
  for (const label of games) {
    const name = label.replace(/^\S+\s+/, '').trim()
    if (name === 'Nobody Leaves This House') continue // that one explains itself, with the cards already dealt
    await tv.getByRole('radiogroup', { name: 'Game' }).getByText(name).click()
    await tv.getByRole('button', { name: `Start ${name}` }).click()
    await expect(tv.getByTestId('rules-tv').getByRole('heading', { name })).toBeVisible()
    await tv.screenshot({ path: `${SHOTS}/720p-${name.toLowerCase().replaceAll(' ', '-')}.png` })
    for (const part of [tv.getByRole('button', { name: 'Start now' }), tv.getByRole('list', { name: 'Who has read it' })]) await expect(part, name).toBeInViewport({ ratio: 1 })
    await tv.getByRole('button', { name: 'Pick another game' }).click()
  }
})
