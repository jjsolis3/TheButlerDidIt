import { expect, test, type Browser, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'

// An evening of parlor games (#156), with Doodle Relay: everyone joins once, draws for real on their phone, and passes it
// on. The TV shows who's done and nothing more until the reveal. Time running out hands in a drawing as it is, a
// latecomer plays from the next round, and a drawing survives a reload.

mkdirSync(SHOTS, { recursive: true })
const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true }
test.use({ actionTimeout: 15_000 })

async function joinAs(browser: Browser, code: string, name: string) {
  const page = await (await browser.newContext(phone)).newPage()
  page.on('dialog', (d) => d.accept())
  await page.goto(`/join/${code}`)
  await page.getByLabel('Your name').fill(name)
  await page.getByRole('button', { name: 'Take my seat' }).click()
  await page.waitForURL(`**/play/${code}`)
  await expect(page.getByText(`You're in, ${name}.`)).toBeVisible()
  return page
}

/** Draws with the pointer: each line is a list of points, as fractions of the page. */
async function draw(page: Page, lines: [number, number][][]) {
  const box = (await page.getByTestId('paper').boundingBox())!
  for (const line of lines) {
    const at = line.map(([x, y]) => [box.x + x * box.width, box.y + y * box.height] as const)
    await page.mouse.move(...at[0])
    await page.mouse.down()
    for (const p of at.slice(1)) await page.mouse.move(...p, { steps: 4 })
    await page.mouse.up()
  }
}

const circle = (cx: number, cy: number, r: number): [number, number][] =>
  Array.from({ length: 25 }, (_, i) => [cx + r * Math.cos((i * Math.PI) / 12), cy + r * Math.sin((i * Math.PI) / 12)])
const face = [circle(0.5, 0.45, 0.3), [[0.4, 0.38]], [[0.6, 0.38]], [[0.36, 0.55], [0.44, 0.63], [0.56, 0.63], [0.64, 0.55]]] as [number, number][][]

test('parlor games: draw it, pass it on, guess it, and see what became of it', async ({ browser }) => {
  test.setTimeout(150_000)
  const tv = await (await browser.newContext({ viewport: { width: 1920, height: 1080 } })).newPage()
  tv.on('dialog', (d) => d.accept())
  await tv.goto('/login')
  await tv.getByRole('button', { name: 'Create an account' }).click()
  await tv.getByLabel('Your name').fill('Hostess')
  await tv.getByLabel('Email').fill(`parlor-${Date.now()}@example.com`)
  await tv.getByLabel('Password').fill('password123')
  await tv.getByRole('button', { name: 'Create account' }).click()
  await tv.waitForURL('**/host/new')
  await tv.getByRole('tab', { name: /Parlor games/ }).click()
  await expect(tv.getByText('Doodle Relay')).toBeVisible()
  await tv.setViewportSize(phone.viewport)
  await tv.screenshot({ path: `${SHOTS}/98-parlor-new-phone.png`, fullPage: true })
  await tv.setViewportSize({ width: 1920, height: 1080 })
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!

  // Three players make a game.
  const [ada, ben] = [await joinAs(browser, code, 'Ada'), await joinAs(browser, code, 'Ben')]
  await expect(tv.getByText('1 more to go')).toBeVisible()
  await expect(tv.getByRole('button', { name: 'Start Doodle Relay' })).toBeDisabled()
  const cleo = await joinAs(browser, code, 'Cleo')
  const phones = [ada, ben, cleo]
  // The host can take someone out, and their phone says so.
  const rudy = await joinAs(browser, code, 'Rudy')
  await tv.getByRole('button', { name: 'Remove Rudy' }).click()
  await expect(rudy.getByText('The host removed your seat.')).toBeVisible()
  await expect(tv.getByTestId('parlor-players')).not.toContainText('Rudy')
  await expect(tv.getByTestId('parlor-players')).toContainText('Cleo')
  await tv.screenshot({ path: `${SHOTS}/98-parlor-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Doodle Relay' }).click()

  // Pass 1: everyone draws their own secret phrase, which the TV never shows.
  const phrases = []
  for (const p of phones) phrases.push((await p.getByTestId('phrase').textContent())!)
  expect(new Set(phrases).size).toBe(3)
  await expect(ada.getByRole('button', { name: /I'm done/ })).toBeDisabled() // nothing drawn yet
  await draw(ada, face)
  await ada.getByRole('radio', { name: 'red' }).click()
  await ada.getByRole('radio', { name: 'thick pen' }).click()
  await draw(ada, [[[0.3, 0.2], [0.7, 0.2]]])
  await ada.getByRole('button', { name: /Undo/ }).click()
  await expect(ada.getByTestId('paper').locator('path')).toHaveCount(4)
  await draw(ada, [[[0.35, 0.12], [0.65, 0.12]]])
  await ada.screenshot({ path: `${SHOTS}/98-parlor-draw-phone.png`, fullPage: true })
  await ada.getByRole('button', { name: /I'm done/ }).click()
  await expect(ada.getByTestId('waiting')).toContainText('Ben, Cleo')
  await expect(tv.getByTestId('passing').locator('[data-done=true]')).toHaveText(/Ada/)
  for (const phrase of phrases) await expect(tv.getByText(phrase)).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/98-parlor-passing-tv.png` })

  // Someone turns up late: they can come in, and wait for the next round.
  const dev = await joinAs(browser, code, 'Dev')
  await expect(dev.getByText("You'll play from the next one")).toBeVisible()
  await expect(tv.getByText('In from the next round: Dev')).toBeVisible()
  for (const p of [ben, cleo]) {
    await draw(p, face)
    await p.getByRole('button', { name: /I'm done/ }).click()
  }

  // Pass 2: each has somebody else's drawing, and not the words behind it.
  for (const [i, p] of phones.entries()) {
    await expect(p.getByTestId('task-guess').getByTestId('sketch')).toBeVisible()
    for (const phrase of phrases) await expect(p.getByText(phrase)).toHaveCount(0)
    await p.getByLabel('Your guess').fill(`A happy potato, says number ${i + 1}`)
  }
  await ada.screenshot({ path: `${SHOTS}/98-parlor-guess-phone.png`, fullPage: true })
  for (const p of phones) await p.getByRole('button', { name: 'Pass it on' }).click()

  // Pass 3: draw what the last player wrote. Nobody hands it in: the host calls time, and the phones send what's there.
  for (const p of phones) {
    await expect(p.getByTestId('phrase')).toContainText('A happy potato')
    await draw(p, face)
  }
  await tv.getByRole('button', { name: /Call time/ }).click()

  // The reveal, page by page, from the TV and from the phone of whoever's pad it is.
  const reveal = tv.getByTestId('reveal')
  await expect(reveal).toContainText('1 of 3')
  for (let pad = 0; pad < 3; pad++) {
    await expect(reveal).toContainText(`${pad + 1} of 3`)
    const name = (await reveal.textContent())!.match(/(Ada|Ben|Cleo)'s pad/)![1]
    const owner = phones[['Ada', 'Ben', 'Cleo'].indexOf(name)]
    await expect(reveal.getByRole('heading')).toContainText(phrases[phones.indexOf(owner)])
    await reveal.getByRole('button', { name: 'Turn the page' }).click()
    await expect(tv.getByTestId('page-on-tv')).toContainText(`${name} drew`)
    if (pad === 0) await tv.waitForTimeout(2800) // the drawing finishes drawing itself
    if (pad === 0) await tv.screenshot({ path: `${SHOTS}/98-parlor-reveal-drawing-tv.png` })
    await owner.getByRole('button', { name: 'Turn the page' }).click()
    await expect(tv.getByTestId('page-on-tv')).toContainText('A happy potato')
    if (pad === 0) {
      // The host can take a page off every screen, and bring it back.
      await reveal.getByRole('button', { name: /Hide this page/ }).click()
      for (const screen of [tv, ben]) await expect(screen.getByText('A happy potato')).toHaveCount(0)
      await reveal.getByRole('button', { name: 'Show this page' }).click()
      await expect(tv.getByTestId('page-on-tv')).toContainText('A happy potato')
      await tv.screenshot({ path: `${SHOTS}/98-parlor-reveal-guess-tv.png` })
    }
    await owner.getByRole('button', { name: 'Turn the page' }).click()
    await expect(tv.getByTestId('page-on-tv').getByTestId('sketch')).toBeVisible() // handed in by the clock, not by a tap
    if (pad === 0) await owner.screenshot({ path: `${SHOTS}/98-parlor-pick-phone.png`, fullPage: true })
    await owner.getByRole('button', { name: /^Pick .* guess$/ }).click()
    await expect(reveal.getByRole('status')).toContainText(`${name}'s favorite`)
    await owner.getByRole('button', { name: pad < 2 ? 'Next pad' : 'See the scores' }).click()
  }
  await expect(tv.getByTestId('scores').getByText('1 point')).toHaveCount(3)
  await tv.screenshot({ path: `${SHOTS}/98-parlor-scores-tv.png` })

  // Another round, with Dev in it. A reload in the middle of drawing keeps the drawing.
  await tv.getByRole('button', { name: 'Play another round' }).click()
  await expect(dev.getByTestId('task-draw')).toBeVisible()
  await draw(dev, face)
  await dev.reload()
  await expect(dev.getByTestId('paper').locator('path')).toHaveCount(4)
  await expect(tv.getByText('Pass 1 of 4')).toBeVisible()
})
