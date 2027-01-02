import { expect, test, type Browser, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'

/**
 * A murder mystery as parties really go: somebody is late, somebody has to leave early, the TV and the remote are
 * pressed at the same moment, the TV's clock is wrong, and it's reloaded half-way. None of it may spoil the evening.
 */
const SHOTS = 'screenshots'
mkdirSync(SHOTS, { recursive: true })
const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true }

async function join(browser: Browser, code: string, name: string) {
  const page = await (await browser.newContext(phone)).newPage()
  await page.goto(`/join/${code}`)
  await page.getByLabel('Your name').fill(name)
  await page.getByRole('button', { name: 'Take my seat' }).click()
  await page.waitForURL(`**/play/${code}`)
  return page
}

async function joinAs(browser: Browser, code: string, name: string, character: RegExp) {
  const page = await join(browser, code, name)
  await page.getByRole('button', { name: character }).click()
  await expect(page.getByText('You will play')).toBeVisible()
  return page
}

/** Everything the TV says out loud, in place of a real voice (a test browser has none). */
const spoken = (tv: Page) => tv.evaluate(() => (window as unknown as { spoken: string[] }).spoken)

test('late guests, early leavers, two hosts at once and a TV with the wrong time', async ({ browser }) => {
  const ctx = await browser.newContext({ viewport: { width: 1920, height: 1080 } })
  const tv = await ctx.newPage()
  await tv.addInitScript(() => {
    // Seven minutes fast, as TVs and laptops sometimes are.
    const now = Date.now.bind(Date)
    Date.now = () => now() + 7 * 60_000
    const said: string[] = []
    Object.assign(window, { spoken: said })
    // On the prototype: what's put on the browser's own object can be lost when it tidies up its memory.
    SpeechSynthesis.prototype.speak = (u) => {
      if (u.text.trim()) said.push(u.text)
      setTimeout(() => u.onend?.(new Event('end') as SpeechSynthesisEvent), 20)
    }
  })
  // And the recordings of the scenes can't be fetched: the browser's own voice reads them instead.
  await tv.route('**/media/**', (r) => r.abort())
  await tv.goto('/login')
  await tv.getByRole('button', { name: 'Create an account' }).click()
  await tv.getByLabel('Your name').fill('Hostess Hilda')
  await tv.getByLabel('Email').fill(`guests-${Date.now()}@example.com`)
  await tv.getByLabel('Password').fill('password123')
  await tv.getByRole('button', { name: 'Create account' }).click()
  await tv.waitForURL('**/host/new')
  await tv.getByLabel('Version', { exact: true }).selectOption('death-at-blackwood-manor')
  await tv.getByRole('button', { name: 'Create party and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!

  const ada = await joinAs(browser, code, 'Ada', /Dr\. Cornelius Finch/)
  const ben = await joinAs(browser, code, 'Ben', /Hargrove/)
  const cy = await joinAs(browser, code, 'Cy', /Lady Evelyn/)
  const remote = await ctx.newPage()
  await remote.setViewportSize({ width: 390, height: 844 })
  await remote.goto(`/remote/${code}`)

  // ---- One press begins the evening, and the two screens pressed together move it on one step, not two.
  await tv.getByRole('button', { name: 'Begin the evening' }).click()
  await expect(tv.getByRole('heading', { name: 'The suspects', exact: true })).toBeVisible()
  const play = (p: Page) => p.getByRole('button', { name: 'Play the prologue' })
  // Pressed as two people would, whatever the button says by then: Playwright's own click waits for it to be ready.
  await expect(play(remote)).toBeEnabled()
  const buttons = await Promise.all([tv, remote].map((p) => play(p).elementHandle()))
  await Promise.all(buttons.map((b) => b!.evaluate((button: HTMLElement) => button.click())))
  await expect(remote.getByRole('button', { name: 'Begin Act One' })).toBeVisible()
  await expect(tv.getByRole('button', { name: 'Begin Act One' })).toBeVisible()
  // The narrator reads in breaths short enough for every browser (some stop after fifteen seconds), and leaves nothing out.
  const scene =
    'Blackwood Manor. A storm rolls across the moors, and the bridge to the village is already under water. ' +
    'Tonight Lord Reginald Blackwood has gathered his household for dinner, a séance, and an announcement: a new will.'
  await expect.poll(async () => (await spoken(tv)).join(' ')).toContain(scene)
  for (const part of await spoken(tv)) expect(part.length).toBeLessThanOrEqual(160)

  await remote.getByRole('button', { name: 'Begin Act One' }).click()
  await remote.getByRole('button', { name: 'Start mingling' }).click()

  // ---- A turn in the spotlight counts down from 90 seconds whatever the TV's own clock says.
  await remote.getByRole('button', { name: /^Ben/ }).click()
  await expect(tv.getByRole('status').filter({ hasText: 'In the spotlight' })).toContainText(/1:[12]\d/)

  // ---- Late Lou joins with the code as usual, and takes over a character nobody plays.
  await expect(tv.getByRole('button', { name: '👥 Guests' })).toBeVisible()
  const lou = await join(browser, code, 'Late Lou')
  await expect(lou.getByRole('heading', { name: 'Fashionably late! Who will you be?' })).toBeVisible()
  await expect(lou.getByRole('button', { name: /Dr\. Cornelius Finch/ })).toHaveCount(0) // Ada's
  await lou.getByRole('button', { name: /Miss Violet Blackwood/ }).click()
  await lou.screenshot({ path: `${SHOTS}/90-late-guest.png` })
  await lou.getByRole('button', { name: "I'll be Miss Violet Blackwood" }).click()
  await expect(lou.getByRole('heading', { name: 'Your alibi' })).toBeVisible()
  await expect(remote.getByTestId('guests-panel')).toContainText('Late Lou as Miss Violet Blackwood')

  // ---- Cy has to go home: the narrator takes over, and Cy's phone is signed out.
  await tv.getByRole('button', { name: '👥 Guests' }).click()
  const panel = tv.getByTestId('guests-panel')
  await panel.getByRole('listitem').filter({ hasText: 'Cy' }).getByRole('button', { name: 'Had to leave' }).click()
  await expect(panel).toContainText('The narrator takes over Lady Evelyn Blackwood?')
  await tv.screenshot({ path: `${SHOTS}/91-guests-panel.png` })
  await panel.getByRole('button', { name: 'Yes, Cy has gone' }).click()
  await expect(panel).not.toContainText('Cy')
  await expect(cy.getByText('The host removed your seat.')).toBeVisible()
  await tv.getByRole('button', { name: '👥 Guests' }).click()

  // ---- The TV is reloaded in the middle of it all: one tap, and it's back where it was.
  await tv.reload()
  await tv.getByRole('button', { name: 'Tap to continue the evening' }).click()
  await expect(tv.getByRole('button', { name: 'End Act 1' })).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/92-mingle.png` })

  // ---- Nobody is left behind at the reveal: it asks first when somebody is still deciding.
  for (const label of ['End Act 1', 'Start mingling', 'End Act 2', 'Start mingling', 'Time for accusations']) await tv.getByRole('button', { name: label }).click()
  for (const [p, suspect] of [[ada, /Hargrove/], [ben, /Finch/]] as const) {
    await expect(p.getByRole('heading', { name: /Who killed/ })).toBeVisible()
    await p.getByRole('button', { name: suspect }).click()
    await p.getByRole('radio').first().check()
    await p.getByRole('radio').last().check()
    await p.getByRole('button', { name: 'Lock in my accusation' }).click()
    await expect(p.getByText('Locked in.')).toBeVisible()
  }
  await expect(ada.getByRole('button', { name: 'Dr. Cornelius Finch (you)' })).toBeVisible()
  await expect(ada.getByRole('button', { name: 'Accuse', exact: true })).toBeInViewport({ ratio: 0.95 })
  await remote.getByRole('button', { name: 'Reveal the truth' }).click()
  await expect(remote.getByRole('button', { name: '1 guest is still deciding. Reveal anyway?' })).toBeVisible()
  await expect(tv.getByRole('heading', { name: /Who killed/ })).toBeVisible()
  await remote.getByRole('button', { name: 'Reveal anyway?' }).click()
  await expect(tv.getByRole('heading', { name: 'The accusations' })).toBeVisible()
  await expect(tv.getByRole('button', { name: '👥 Guests' })).toHaveCount(0) // everyone's part is over
})
