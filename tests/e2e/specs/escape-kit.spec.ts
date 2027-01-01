import { expect, test, type Browser } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS, startClock } from './escape-play'

// The printable escape kit (#153), on the Pirate Ship: off unless the host ticks it, and never offered for a video call.
// With it, the cards say which envelope to open and nothing more; the host can put the handouts on the screens at any
// time, and then the cook's riddle is on its card, on the TV and the phones.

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

test('escape kit: the host opts in, prints the envelopes, and can put the handouts back on the screens', async ({ browser }) => {
  test.setTimeout(120_000)
  const tv = await (await browser.newContext({ viewport: { width: 1920, height: 1080 } })).newPage()
  tv.on('dialog', (d) => d.accept())
  await tv.goto('/login')
  await tv.getByRole('button', { name: 'Create an account' }).click()
  await tv.getByLabel('Your name').fill('Captain')
  await tv.getByLabel('Email').fill(`kit-${Date.now()}@example.com`)
  await tv.getByLabel('Password').fill('password123')
  await tv.getByRole('button', { name: 'Create account' }).click()
  await tv.waitForURL('**/host/new')
  await tv.getByRole('tab', { name: /Escape room/ }).click()
  await tv.getByRole('tab', { name: /Family/ }).click()
  await tv.getByRole('button', { name: /The Pirate Ship/ }).click()
  await tv.getByText('⏱️ 30 minutes').click()
  await tv.getByText('👐 Anyone, any time').click()

  // The kit is the host's choice, off to start with, and a video call never gets it.
  const kit = tv.getByRole('checkbox', { name: /Print the escape kit/ })
  await expect(kit).not.toBeChecked()
  await tv.getByText('💻 On a video call').click()
  await expect(kit).toHaveCount(0)
  await tv.getByText('📺 Together').click()
  await kit.check()
  await tv.getByRole('button', { name: 'Create the escape room and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!

  // The lobby: the kit to download, and the choice can still change before the clock starts.
  const panel = tv.getByTestId('kit-panel')
  await expect(panel).toContainText('3 handouts to print')
  const [download] = await Promise.all([tv.waitForEvent('download'), panel.getByTestId('kit-download').click()])
  expect(download.suggestedFilename()).toBe('the-pirate-ship-escape-kit.pdf')
  await panel.getByRole('button', { name: 'Show them on the screens instead' }).click()
  await expect(panel.getByTestId('kit-download')).toHaveCount(0)
  await panel.getByRole('button', { name: 'Play with the printed kit' }).click()
  await expect(panel.getByTestId('kit-download')).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/97-kit-lobby-tv.png` })

  const ada = await joinAs(browser, code, 'Ada')
  await startClock(tv)
  await ada.getByTestId('stage-card').getByRole('button', { name: 'Got it' }).click()

  // In the galley, the riddle barrel says which envelope to open: the riddle itself is only on paper.
  const barrel = tv.getByTestId('puzzle-apple-barrel')
  await expect(barrel.getByTestId('handout-envelope')).toContainText("Open envelope 1: The cook's riddle")
  await expect(ada.getByTestId('phone-puzzle-apple-barrel').getByTestId('handout-envelope')).toContainText('Open envelope 1')
  await expect(tv.getByText('Carved into the lid of the barrel')).toHaveCount(0)
  await expect(ada.getByText('Carved into the lid of the barrel')).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/97-kit-envelope-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/97-kit-envelope-phone.png`, fullPage: true })

  // An envelope went missing: the host puts the handouts on the screens, and the riddle appears everywhere.
  await tv.getByTestId('handouts-to-screens').click()
  await expect(barrel.getByTestId('handout')).toContainText('Carved into the lid of the barrel')
  await expect(ada.getByTestId('phone-puzzle-apple-barrel').getByTestId('handout')).toContainText("The cook's riddle")
  await expect(tv.getByTestId('handouts-to-screens')).toHaveCount(0)
  await expect(tv.getByText('📄 The handouts are on the screens now: no more envelopes to open.')).toBeVisible()
  await ada.getByTestId('phone-puzzle-apple-barrel').scrollIntoViewIfNeeded()
  await ada.screenshot({ path: `${SHOTS}/97-kit-on-screen-phone.png` })
  await tv.screenshot({ path: `${SHOTS}/97-kit-on-screen-tv.png` })
})
