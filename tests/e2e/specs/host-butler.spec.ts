import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening } from './parlor-play'

// The AI host (#168), with the fake AI and its fake voice: it opens a round, stops the moment somebody has to be heard,
// reads the result, and can be muted or sent away.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

type Spy = { said: string[]; stopped: number }

test('the butler opens each round and reads the result, and never talks over anyone', async ({ browser }) => {
  test.setTimeout(120_000)
  const tv = await newEvening(browser)
  // What the TV plays out loud. A headless browser has no speakers, so this listens in on the players themselves.
  await tv.addInitScript(() => {
    const spy: Spy = { said: [], stopped: 0 }
    Object.assign(window, { spy })
    HTMLMediaElement.prototype.play = function () {
      if (this instanceof HTMLAudioElement) spy.said.push(this.src)
      return Promise.resolve()
    }
    HTMLMediaElement.prototype.pause = function () {
      if (this instanceof HTMLAudioElement) spy.stopped++
    }
  })
  const spy = () => tv.evaluate(() => (window as unknown as { spy: Spy }).spy)

  await expect(tv.getByLabel(/Let the butler host/)).toBeChecked()
  await tv.getByLabel(/Let the butler host/).scrollIntoViewIfNeeded()
  await tv.screenshot({ path: `${SHOTS}/106-butler-create.png` })
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  await tv.reload() // the listener above starts with a page's load
  const code = tv.url().split('/').pop()!
  const names = ['Ada', 'Ben', 'Cleo']
  const phones: Page[] = []
  for (const name of names) phones.push(await joinAs(browser, code, name))

  // The host can send it away from the TV, and call it back.
  const hosts = tv.getByLabel(/The butler hosts/)
  await expect(hosts).toBeChecked()
  await tv.screenshot({ path: `${SHOTS}/106-butler-lobby-tv.png` })
  await hosts.click()
  await expect(hosts).not.toBeChecked()
  await expect(tv.getByRole('button', { name: 'Mute the butler' })).toHaveCount(0)
  await hosts.click()
  await expect(tv.getByRole('button', { name: 'Mute the butler' })).toBeVisible()

  // It opens the round in a caption, out loud, and the game is already on underneath it.
  const line = tv.getByTestId('butler-line')
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Blend In/).first().click()
  await tv.getByRole('button', { name: 'Start Blend In' }).click()
  await expect(line).toContainText("Fake butler line for Opening: how splendid, I'm sure.")
  await expect.poll(async () => (await spy()).said.length).toBe(1)
  expect((await spy()).said[0]).toContain('/media/assets/')
  await tv.waitForTimeout(800) // it fades in
  await tv.screenshot({ path: `${SHOTS}/106-butler-opening-tv.png` })

  // Muted, it still writes down what it has to say about the result.
  await tv.getByRole('button', { name: 'Mute the butler' }).click()
  for (const [i, clue] of ['round', 'summery', 'heavy', 'loud', 'sticky', 'ancient'].entries()) {
    await expect(tv.getByTestId('blend-tv')).toContainText(`· ${6 - i} clue`)
    const speaker = (await tv.getByTestId('blend-tv').getByRole('heading').innerText()).split(',')[0]
    const page = phones[names.indexOf(speaker)]
    await page.getByLabel('Your clue').fill(clue)
    await page.getByRole('button', { name: "That's my clue" }).click()
  }
  // Everyone suspects the next one along, so nobody is caught.
  for (const [i, page] of phones.entries()) {
    const suspect = names[(i + 1) % 3]
    await page.getByRole('radiogroup').getByText(suspect, { exact: true }).click()
    await page.getByRole('button', { name: `Vote for ${suspect}` }).click()
  }
  await expect(tv.getByRole('heading', { name: 'Scores so far' })).toBeVisible()
  await expect(line).toContainText('Fake butler line for Result')
  await tv.waitForTimeout(800)
  await tv.screenshot({ path: `${SHOTS}/106-butler-result-tv.png` })
  expect((await spy()).said).toHaveLength(1)
  await tv.getByRole('button', { name: 'Unmute the butler' }).click()

  // In Slip-Up it stops as soon as somebody starts describing: they need to be heard.
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Slip-Up/).first().click()
  await tv.getByRole('button', { name: 'Start Slip-Up' }).click()
  await expect(line).toContainText('Fake butler line for Opening')
  await expect.poll(async () => (await spy()).said.length).toBe(2) // not the result it was muted for
  const before = (await spy()).stopped
  for (const p of phones) {
    await expect(p.getByTestId('slip-phone')).toBeVisible()
    if ((await p.getByTestId('slip-phone').getAttribute('data-role')) === 'describer') await p.getByRole('button', { name: 'Start my turn' }).click()
  }
  await expect(tv.getByTestId('slip-tv')).toHaveAttribute('data-stage', 'talking')
  await expect(line).toHaveCount(0)
  expect((await spy()).stopped).toBeGreaterThan(before)
})
