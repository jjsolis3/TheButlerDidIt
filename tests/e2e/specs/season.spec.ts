import { expect, test } from './base'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { draw, face, joinAs, newEvening, phone, startGame, turnPage } from './parlor-play'

// After the evening (#167): a recap the host shares, with the drawings they leave on it, and a season's standings that
// go on at the next evening, where somebody spells their name another way.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

test('an evening ends with a recap to share, and its scores go on at the next one', async ({ browser }) => {
  test.setTimeout(150_000)
  const tv = await newEvening(browser)
  await tv.setViewportSize({ width: 1920, height: 1080 })
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!

  // The group gets its name on the TV, before anyone has played.
  await tv.getByLabel('Season').selectOption('A new group…')
  await tv.getByLabel('What you call this group').fill('Friday crew')
  await tv.getByRole('button', { name: 'Keep score' }).click()
  await expect(tv.getByTestId('season')).toContainText('Friday crew · season 1')
  await expect(tv.getByLabel('Season')).toHaveValue(/[0-9a-f-]{36}/)

  const phones = []
  for (const name of ['Ada', 'Ben', 'Cleo']) phones.push(await joinAs(browser, code, name))
  await startGame(tv, 'Doodle Relay')
  for (const p of phones) {
    await draw(p, face)
    await p.getByRole('button', { name: /I'm done/ }).click()
  }
  for (const p of phones) {
    await p.getByLabel('Your guess').fill('A happy potato')
    await p.getByRole('button', { name: 'Pass it on' }).click()
  }
  for (const p of phones) {
    await expect(p.getByTestId('phrase')).toContainText('A happy potato')
    await draw(p, face)
    await p.getByRole('button', { name: /I'm done/ }).click()
  }
  const reveal = tv.getByTestId('reveal')
  for (let pad = 0; pad < 3; pad++) {
    await expect(reveal).toContainText(`${pad + 1} of 3`)
    const name = (await reveal.textContent())!.match(/(Ada|Ben|Cleo)'s pad/)![1]
    const owner = phones[['Ada', 'Ben', 'Cleo'].indexOf(name)]
    for (let page = 0; page < 3; page++) await turnPage(owner, page)
    await reveal.getByRole('button', { name: 'Count the votes now' }).click()
    // The first pad's favorite is a drawing, the others' are what somebody thought it was.
    await owner.getByRole('button', { name: pad === 0 ? /^Pick .* drawing$/ : /^Pick .* guess$/ }).first().click()
    await owner.getByRole('button', { name: pad < 2 ? 'Next pad' : 'See the scores' }).click()
  }
  await expect(tv.getByRole('heading', { name: 'Scores so far' })).toBeVisible()
  const scores = (await tv.getByTestId('scores').locator('li').allTextContents()).map((t) => t.match(/(Ada|Ben|Cleo)\s*(\d+) points?/)!)
  const points = new Map(scores.map((m) => [m[1], Number(m[2])]))
  expect([...points.values()].sort()).toEqual([0, 2, 3]) // two favorites were one player's, and the third another's

  // The end: the evening's scores beside the season's, on the TV and on a phone.
  await tv.getByRole('button', { name: 'End the evening' }).click()
  await expect(tv.getByTestId('season').locator('li')).toHaveCount(3)
  await expect(tv.getByTestId('butler-line')).toContainText('Fake butler line for Farewell') // the AI host (#168) says good night
  await expect(phones[0].getByTestId('season')).toContainText('Ada (you)')

  // Each phone asks what they thought of what they played (#194): a tap is the whole answer.
  const rate = phones[0].getByTestId('rate-games')
  await expect(rate.getByRole('heading', { name: 'How was it?' })).toBeVisible()
  // Somebody who changes their mind while the first tap is still on its way: the last one is the one that's kept.
  const rating = (r: { postDataJSON: () => { rating: number } }) => r.postDataJSON().rating
  await phones[0].route('**/api/seat/parlor-feedback', async (route) => {
    if (route.request().method() === 'POST' && rating(route.request()) === 2) await new Promise((r) => setTimeout(r, 700))
    await route.continue()
  })
  const rated = phones[0].waitForResponse((r) => r.request().method() === 'POST' && r.url().endsWith('/api/seat/parlor-feedback') && rating(r.request()) === 4)
  const stars = rate.getByRole('radiogroup', { name: 'Stars for Doodle Relay' })
  await stars.getByRole('radio', { name: '2 stars' }).tap()
  await stars.getByRole('radio', { name: '4 stars' }).tap()
  expect((await rated).ok()).toBeTruthy()
  await phones[0].waitForTimeout(800) // time enough for the slow one, had it been overtaken
  await expect(rate.getByRole('heading', { name: 'Thanks for rating!' })).toBeVisible()
  await phones[0].screenshot({ path: `${SHOTS}/105-season-phone.png`, fullPage: true })
  await phones[0].reload()
  await expect(rate.getByRole('radio', { name: '4 stars' })).toBeChecked() // and it was kept

  // At a Family party nothing anyone drew or wrote is on the page until the host puts it there.
  const list = tv.getByRole('list', { name: 'Drawings and answers' })
  await expect(list.getByRole('checkbox')).toHaveCount(3)
  await expect(list.getByRole('checkbox', { checked: true })).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/105-season-end-tv.png`, fullPage: true })
  await tv.getByRole('button', { name: 'Share the recap' }).click()
  const link = await tv.getByLabel('Recap link').inputValue()
  expect(link).toContain('/parlor/recap/')
  const guest = await (await browser.newContext(phone)).newPage()
  await guest.goto(link)
  await expect(guest.getByTestId('recap-scores').locator('li')).toHaveCount(3)
  await expect(guest.getByTestId('recap-season')).toBeVisible()
  await expect(guest.getByTestId('recap-rounds')).toContainText('Doodle Relay')
  await expect(guest.getByTestId('titles').getByRole('listitem')).toHaveCount(3) // what everybody went home with (#196)
  await expect(guest.getByRole('heading', { name: 'Worth keeping' })).toHaveCount(0)

  const saved = tv.waitForResponse((r) => r.url().includes('/keepsakes/') && r.request().method() === 'PUT')
  const drawn = list.getByRole('listitem').filter({ has: tv.getByTestId('sketch') })
  await drawn.getByRole('checkbox').check()
  expect((await saved).ok()).toBeTruthy()
  await expect(tv.getByRole('heading', { name: 'On the page: 1 of 3' })).toBeVisible()
  await guest.reload()
  await expect(guest.getByRole('list', { name: 'Drawings and answers' }).getByTestId('sketch')).toHaveCount(1)
  await expect(guest.getByText('A happy potato').first()).toBeVisible() // what that drawing was taken for
  await guest.screenshot({ path: `${SHOTS}/105-recap-phone.png`, fullPage: true })
  await guest.setViewportSize({ width: 1280, height: 900 })
  await guest.screenshot({ path: `${SHOTS}/105-recap-desktop.png`, fullPage: true })

  // The next evening: the group is on the menu, with its standings, and "Benny" turns up.
  await tv.goto('/host/new?game=parlor')
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL((url) => /\/stage\/[A-Z0-9]{6}$/.test(url.pathname) && !url.pathname.endsWith(code))
  const next = tv.url().split('/').pop()!
  await joinAs(browser, next, 'Benny')
  await joinAs(browser, next, 'ada')
  await tv.getByLabel('Season').selectOption({ label: 'Friday crew (season 1)' })
  await expect(tv.getByTestId('season').locator('li')).toHaveCount(4) // Ada is known by another spelling, Benny isn't
  await tv.screenshot({ path: `${SHOTS}/105-season-lobby-tv.png` })

  // The host's page: what the first evening left, a name put right, and a new season.
  await tv.goto('/')
  await tv.getByRole('button', { name: 'Hostess: account menu' }).click()
  await tv.getByRole('link', { name: 'My seasons' }).click()
  await tv.getByText(/^📜 \d+ record/).click()
  await expect(tv.getByRole('list', { name: 'Friday crew: the records' })).toContainText(/Ada|Ben|Cleo/) // (#196)
  const standings = tv.getByRole('list', { name: 'Friday crew: the standings' })
  await expect(standings.getByRole('listitem')).toHaveCount(3)
  await standings.getByRole('button', { name: 'Rename Cleo' }).click()
  await standings.getByLabel('A new name for Cleo').fill('ben')
  await standings.getByRole('button', { name: 'Save' }).click() // and yes, they're the same person
  await expect(standings.getByRole('listitem')).toHaveCount(2)
  await expect(standings.getByRole('listitem').filter({ hasText: 'Ben' })).toContainText(`${points.get('Ben')! + points.get('Cleo')!} point`)
  await tv.setViewportSize(phone.viewport)
  await tv.screenshot({ path: `${SHOTS}/105-seasons-page-phone.png`, fullPage: true })
  await tv.getByRole('button', { name: 'Start season 2' }).click()
  await expect(tv.getByText('Season 2 · no evenings yet')).toBeVisible()
  await expect(tv.getByRole('list', { name: 'Friday crew: earlier seasons' })).toContainText('Season 1: 👑')
})
