import { expect, type Browser, type Page } from '@playwright/test'

// What every evening of parlor games starts with: a host at the TV, and guests joining on their phones.

export const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true }

/** A new host at a TV-sized screen, on the page where a party is made, with Parlor games picked. */
export async function newEvening(browser: Browser) {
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
  await expect(tv.getByText('Flock Together')).toBeVisible()
  return tv
}

export async function joinAs(browser: Browser, code: string, name: string) {
  const page = await (await browser.newContext(phone)).newPage()
  page.on('dialog', (d) => d.accept())
  await page.goto(`/join/${code}`)
  await page.getByLabel('Your name').fill(name)
  await page.getByRole('button', { name: 'Take my seat' }).click()
  await page.waitForURL(`**/play/${code}`)
  // At a poker or blackjack night (#196) there may be a chair for them right away.
  await expect(page.getByText(`You're in, ${name}.`).or(page.getByTestId('table-seat'))).toBeVisible()
  return page
}

/** An evening under way: the TV in the lobby with this game picked, at this pace, and a phone for everybody. */
export async function gathered(browser: Browser, game: string, pace: string, names: string[], adults = false) {
  const tv = await newEvening(browser)
  if (adults) await tv.getByRole('radiogroup', { name: "Who's playing?" }).getByText(/Adults/).click()
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const phones: Page[] = []
  for (const name of names) phones.push(await joinAs(browser, code, name))
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(game).click()
  await tv.getByRole('radiogroup', { name: 'How long everyone gets' }).getByText(pace).click()
  return { tv, phones, code }
}

/** Starts a game nobody has played tonight. It's explained first (#191), and here everybody has read that already. */
export async function startGame(tv: Page, game: string) {
  await tv.getByRole('button', { name: `Start ${game}` }).click()
  await expect(tv.getByTestId('rules-tv').getByRole('heading', { name: game })).toBeVisible()
  await tv.getByRole('button', { name: 'Start now' }).click()
  await expect(tv.getByTestId('rules-tv')).toHaveCount(0)
}

/** Whoever's pad it is turns the page, once their phone is on this one: a tap from before that is for a page that's been turned already. */
export async function turnPage(owner: Page, from: number) {
  await expect(owner.getByTestId('phone-reveal')).toHaveAttribute('data-page', String(from))
  await owner.getByRole('button', { name: 'Turn the page' }).click()
}

/** Draws with the pointer: each line is a list of points, as fractions of the page. */
export async function draw(page: Page, lines: [number, number][][]) {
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
/** Four lines that look like somebody. */
export const face = [circle(0.5, 0.45, 0.3), [[0.4, 0.38]], [[0.6, 0.38]], [[0.36, 0.55], [0.44, 0.63], [0.56, 0.63], [0.64, 0.55]]] as [number, number][][]
