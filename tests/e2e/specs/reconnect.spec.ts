import { expect, test, type Browser, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { gathered, phone } from './parlor-play'

// Losing your phone doesn't lose your seat (#188): in a parlor game, an escape room and a mystery. And the host sees who's
// there, and goes on without somebody who isn't.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

/** A phone that knows nothing: a new one, or one that forgot everything. */
async function atTheDoor(browser: Browser, code: string) {
  const page = await (await browser.newContext(phone)).newPage()
  await page.goto(`/join/${code}`)
  return page
}

const people = (tv: Page) => tv.getByTestId('people')

test('a parlor game: the round goes on without a phone that is away, and its player comes back to the same seat', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones, code } = await gathered(browser, 'Ring for Service', 'No clock', ['Ada', 'Ben', 'Cleo'])
  await tv.getByRole('button', { name: 'Start Ring for Service' }).click()
  await expect(people(tv)).toContainText('👥 3')
  await expect(people(tv)).not.toContainText('away')

  // Ben's phone dies in the middle of a round. Everyone would be waiting for him.
  await phones[1].context().close()
  await expect(people(tv)).toContainText('1 away')
  await expect(tv.getByTestId('people-asking')).toContainText('Ben’s phone is away', { timeout: 30_000 })
  await tv.screenshot({ path: `${SHOTS}/99-away-tv.png` })
  await tv.getByRole('button', { name: 'Go on without Ben' }).click()
  await expect(tv.getByTestId('people-asking')).toHaveCount(0)
  await expect(tv.getByTestId('ring-tv').getByRole('list', { name: 'Tips so far' }).getByRole('listitem')).toHaveCount(2)
  await expect(tv.getByTestId('ring-tv')).toContainText('In from the next round: Ben')

  // On another phone, with the same name, he isn't somebody new.
  const ben = await atTheDoor(browser, code)
  await expect(ben.getByRole('group', { name: 'Were you already playing?' }).getByRole('button')).toHaveText(['📵 Ben'])
  await ben.screenshot({ path: `${SHOTS}/99-door-away-phone.png`, fullPage: true })
  await ben.getByLabel('Your name').fill('ben')
  await ben.getByRole('button', { name: 'Take my seat' }).click()
  await expect(ben.getByTestId('is-that-you')).toContainText('is already at this party. Is that you?')
  await ben.screenshot({ path: `${SHOTS}/99-door-is-that-you-phone.png`, fullPage: true })
  await ben.getByRole('button', { name: /Yes, that's me/ }).click()
  await ben.waitForURL(`**/play/${code}`)
  await expect(ben.getByText("You're in, Ben.")).toBeVisible()
  await expect(people(tv)).toContainText('👥 3')
  await expect(people(tv)).not.toContainText('away')

  // Somebody came in late, and has to go again. That doesn't have to wait for the next round.
  const dev = await atTheDoor(browser, code)
  await dev.getByLabel('Your name').fill('Dev')
  await dev.getByRole('button', { name: 'Take my seat' }).click()
  await expect(people(tv)).toContainText('👥 4')
  await people(tv).getByText('👥 4').click()
  await tv.getByRole('button', { name: 'Take Dev out' }).click()
  await tv.screenshot({ path: `${SHOTS}/99-people-tv.png` })
  await tv.getByRole('button', { name: 'Yes, remove Dev' }).click()
  await expect(dev.getByTestId('lost-seat')).toContainText('The host removed your seat.')
  await expect(people(tv)).toContainText('👥 3')

  // A phone that was only asleep, or out of reach, comes back by itself.
  await phones[2].context().setOffline(true)
  await phones[2].evaluate(() => window.dispatchEvent(new Event('online'))) // looked at again: it finds out that the line is dead
  await expect(phones[2].getByText('Reconnecting…')).toBeVisible({ timeout: 20_000 })
  await expect(people(tv)).toContainText('1 away', { timeout: 40_000 })
  await phones[2].context().setOffline(false)
  await expect(phones[2].getByText('Reconnecting…')).toHaveCount(0)
  await expect(people(tv)).not.toContainText('away')
})

test('an escape room: the host lets somebody back in, and the first phone is told', async ({ browser }) => {
  const host = await (await browser.newContext({ viewport: { width: 1920, height: 1080 } })).newPage()
  await host.goto('/login')
  await host.getByRole('button', { name: 'Create an account' }).click()
  await host.getByLabel('Your name').fill('Hostess')
  await host.getByLabel('Email').fill(`back-${Date.now()}@example.com`)
  await host.getByLabel('Password').fill('password123')
  await host.getByRole('button', { name: 'Create account' }).click()
  await host.waitForURL('**/host/new')
  const code = await host.evaluate(async () => {
    const res = await fetch('/api/parties/escape', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ roomId: 'the-workshop', mode: 'sharedScreen', useAi: false }) })
    return (await res.json()).code as string
  })
  const ada = await atTheDoor(browser, code)
  await ada.getByLabel('Your name').fill('Ada')
  await ada.getByRole('button', { name: 'Take my seat' }).click()
  await ada.waitForURL(`**/play/${code}`)
  await host.goto(`/stage/${code}`)
  await host.getByRole('button', { name: '⏱️ Start the clock' }).click()
  await host.getByRole('button', { name: /Skip/ }).click()
  await expect(ada.getByRole('heading', { name: 'In front of you' })).toBeVisible()

  // Nobody new can come in now. Ada's battery is nearly empty, so she takes another phone.
  const other = await atTheDoor(browser, code)
  await expect(other.getByText('This party has started')).toBeVisible()
  await other.getByLabel('Your name').fill('Ada')
  await other.getByRole('button', { name: 'I was playing: my seat back, please' }).click()
  await expect(other.getByTestId('asking-the-host')).toBeVisible()
  await other.screenshot({ path: `${SHOTS}/99-door-waiting-phone.png`, fullPage: true })
  await expect(host.getByTestId('people-asking')).toContainText('Ada wants their seat back')
  await host.screenshot({ path: `${SHOTS}/99-back-escape-tv.png` })
  await host.getByRole('button', { name: 'No', exact: true }).click()
  await expect(other.getByText("The host didn't let you back in as Ada.")).toBeVisible()

  await other.getByRole('button', { name: 'I was playing: my seat back, please' }).click()
  await host.getByRole('button', { name: 'Let Ada back in' }).click()
  await other.waitForURL(`**/play/${code}`)
  await expect(ada.getByTestId('lost-seat')).toContainText('You’re playing on another phone now.')
  await ada.screenshot({ path: `${SHOTS}/99-moved-phone.png`, fullPage: true })
  await expect(people(host)).toContainText('👥 1')
})

test('a mystery: a guest picks their character up again on another phone, and the host says yes on the remote', async ({ browser }) => {
  test.setTimeout(90_000)
  const ctx = await browser.newContext({ viewport: { width: 1920, height: 1080 } })
  const tv = await ctx.newPage()
  await tv.goto('/login')
  await tv.getByRole('button', { name: 'Create an account' }).click()
  await tv.getByLabel('Your name').fill('Hostess')
  await tv.getByLabel('Email').fill(`back-${Date.now()}@example.com`)
  await tv.getByLabel('Password').fill('password123')
  await tv.getByRole('button', { name: 'Create account' }).click()
  await tv.waitForURL('**/host/new')
  await tv.getByLabel('Version', { exact: true }).selectOption('death-at-blackwood-manor')
  await tv.getByRole('button', { name: 'Create party and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const phones: Page[] = []
  for (const [name, character] of [['Ada', /Dr\. Cornelius Finch/], ['Ben', /Hargrove/], ['Cy', /Lady Evelyn/]] as const) {
    const page = await atTheDoor(browser, code)
    await page.getByLabel('Your name').fill(name)
    await page.getByRole('button', { name: 'Take my seat' }).click()
    await page.getByRole('button', { name: character }).click()
    await expect(page.getByText('You will play')).toBeVisible()
    phones.push(page)
  }
  await tv.getByRole('button', { name: 'Begin the evening' }).click()
  await expect(phones[1].getByText('Mr. Alistair Hargrove').first()).toBeVisible()

  // Ben's phone is gone for good. What's on it is secret, so after the start it's always the host who says yes.
  await phones[1].context().close()
  await expect(people(tv)).toContainText('1 away')
  const ben = await atTheDoor(browser, code)
  await ben.getByLabel('Your name').fill('Ben')
  // There are characters to spare, so somebody new could come in: that's why it asks.
  await ben.getByRole('button', { name: 'Take my seat' }).click()
  await ben.getByRole('button', { name: /Yes, that's me/ }).click()
  await expect(ben.getByTestId('asking-the-host')).toBeVisible()
  await expect(tv.getByTestId('people-asking')).toContainText('Ben wants their seat back')
  await tv.screenshot({ path: `${SHOTS}/99-back-mystery-tv.png` })
  const remote = await ctx.newPage()
  await remote.setViewportSize({ width: 390, height: 844 })
  await remote.goto(`/remote/${code}`)
  await expect(remote.getByTestId('people-asking')).toBeVisible()
  await remote.screenshot({ path: `${SHOTS}/99-back-remote.png`, fullPage: true })
  await remote.getByRole('button', { name: 'Let Ben back in' }).click()
  await ben.waitForURL(`**/play/${code}`)
  await expect(ben.getByText('Mr. Alistair Hargrove').first()).toBeVisible()
  await expect(tv.getByTestId('people-asking')).toHaveCount(0)
  await expect(people(tv)).not.toContainText('away')

  // And somebody who won't come back: the narrator takes over, from the TV as well.
  await people(tv).getByText('👥 3').click()
  await tv.getByRole('button', { name: 'Take Cy out' }).click()
  await expect(people(tv)).toContainText('The narrator takes over Lady Evelyn')
  await tv.screenshot({ path: `${SHOTS}/99-people-mystery-tv.png` })
  await tv.getByRole('button', { name: 'Yes, remove Cy' }).click()
  await expect(phones[2].getByTestId('lost-seat')).toContainText('The host removed your seat.')
  await expect(people(tv)).toContainText('👥 2')
})
