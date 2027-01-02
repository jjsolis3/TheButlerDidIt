import { expect, test, type Page } from './base'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { gathered, joinAs, startGame } from './parlor-play'

// A whole night of cards (#196): a poker tournament, and blackjack that keeps going. People come late, step away and come back.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

const night = (tv: Page) => tv.getByRole('radiogroup', { name: 'Short, or the whole night' })

test('a poker night: latecomers, a break, stepping away, and a second chance', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones, code } = await gathered(browser, 'Poker', 'Relaxed', ['Ada', 'Ben'], true)
  await night(tv).getByText('Poker night').click()
  await expect(tv.getByLabel('Hands')).toHaveCount(0)
  await tv.getByLabel(/About/).selectOption('Half an hour')
  await expect(tv.getByLabel(/A second chance/)).toBeChecked()
  await expect(tv.getByRole('button', { name: 'Start Poker night' })).toBeInViewport({ ratio: 1 }) // whatever there is to choose
  await tv.screenshot({ path: `${SHOTS}/111-poker-night-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Poker night' }).click()
  await expect(tv.getByTestId('rules-tv')).toContainText('Be the last one with chips.')
  await tv.getByRole('button', { name: 'Start now' }).click()
  const poker = tv.getByTestId('poker-tv')
  await expect(poker).toContainText(/Hand 1 · Level 1 · Blinds 10 and 20 · 15 and 30 in [23]:\d\d/)
  const who = ['Ada', 'Ben', 'Cleo']
  const whoIsUp = async () => phones[who.indexOf((await tv.locator('[data-testid=poker-seat][data-up=true] span.truncate').innerText()).trim())]
  const seat = (name: string) => poker.getByTestId('poker-seat').filter({ hasText: name })

  // Somebody comes late: there's a chair, with the next hand.
  const cleo = await joinAs(browser, code, 'Cleo')
  phones.push(cleo)
  await expect(poker).toContainText("Cleo: there's a chair for you.")
  const chair = (p: Page) => p.getByTestId('table-seat')
  await expect(chair(cleo)).toContainText("There's a chair for you")
  await cleo.screenshot({ path: `${SHOTS}/111-poker-night-chair-phone.png` })
  await chair(cleo).getByRole('button', { name: 'Sit down' }).click()
  await expect(chair(cleo)).toContainText("You're in!")
  await expect(poker).toContainText('In with the next hand: Cleo')

  // A break, for after this hand. Then only the host goes on.
  await tv.getByRole('button', { name: '☕ Break after this hand' }).click()
  await expect(tv.getByTestId('break')).toHaveText(/A break comes after this hand/)
  await tv.screenshot({ path: `${SHOTS}/111-poker-night-tv.png` })
  await (await whoIsUp()).getByRole('button', { name: 'Fold' }).click()
  await expect(tv.getByTestId('break')).toContainText('Time for a break')
  await expect(phones[0].getByTestId('break')).toContainText('Time for a break')
  await expect(phones[0].getByRole('button', { name: 'Next hand' })).toHaveCount(0)
  await expect(poker).not.toContainText('The next hand in')
  await expect(poker).toContainText('Level 1 · Blinds 10 and 20')
  await expect(poker).not.toContainText('15 and 30 in') // the blinds' clock stands still
  await tv.screenshot({ path: `${SHOTS}/111-poker-night-break-tv.png` })
  await phones[0].screenshot({ path: `${SHOTS}/111-poker-night-break-phone.png` })
  await tv.getByRole('button', { name: 'Everybody back? Next hand' }).click()
  await expect(tv.getByTestId('break')).toHaveCount(0)
  await expect(seat('Cleo')).toContainText(/2,000|1,9[89]0/) // a blind may be in already
  await expect(cleo.getByTestId('own-cards')).toBeVisible()

  // Cleo steps away and comes back. Their turns don't keep anybody waiting.
  await cleo.getByRole('button', { name: /Step away/ }).click()
  await expect(chair(cleo)).toContainText("You've stepped away")
  await expect(seat('Cleo')).toContainText('Stepped away')
  await cleo.screenshot({ path: `${SHOTS}/111-poker-night-away-phone.png` })
  await chair(cleo).getByRole('button', { name: "I'm back" }).click()
  await expect(chair(cleo)).toHaveCount(0)

  // Everything in, hand after hand, until somebody is out.
  const stage = () => poker.getAttribute('data-stage')
  const knockout = poker.getByTestId('knockout')
  const allIn = async () => {
    for (let i = 0; i < 12 && (await stage()) === 'betting'; i++) {
      const p = await whoIsUp()
      const turn = await p.getByTestId('poker-phone').getAttribute('data-turn')
      const everything = p.getByRole('button', { name: 'All in', exact: true })
      if (await everything.isVisible()) await everything.click()
      await p.getByRole('button', { name: /^(All in: |Call |Check)/ }).last().click()
      await expect(p.locator(`[data-testid=poker-phone][data-turn="${turn}"][data-up=true]`)).toHaveCount(0)
      await tv.waitForTimeout(250)
    }
    await expect(poker).toHaveAttribute('data-stage', 'handOver')
  }
  await allIn()
  for (let i = 0; i < 6 && (await knockout.count()) === 0; i++) {
    await tv.getByRole('button', { name: 'Next hand' }).click()
    await expect(poker).toHaveAttribute('data-stage', 'betting')
    await allIn()
  }
  await expect(knockout.first()).toContainText(/knocked out/)
  await tv.screenshot({ path: `${SHOTS}/111-poker-night-knockout-tv.png` })
  const out = phones[who.indexOf((await knockout.first().innerText()).match(/knocked out (\w+)/)![1])]
  await expect(chair(out)).toContainText("You're out of chips!")
  await out.screenshot({ path: `${SHOTS}/111-poker-night-out-phone.png`, fullPage: true })
  await chair(out).getByRole('button', { name: 'Sit down again' }).click()
  await expect(chair(out)).toContainText("You're in!")
  await expect(poker).toContainText('In with the next hand:')

  // The host has had enough: it's the last hand, and whoever is ahead wins the night.
  await tv.getByRole('button', { name: 'Next hand' }).click()
  await expect(poker).toHaveAttribute('data-stage', 'betting')
  await tv.getByRole('button', { name: 'Make this the last hand' }).click()
  await allIn()
  await tv.getByRole('button', { name: 'See the scores' }).click()
  const result = tv.getByTestId('cards-result')
  await expect(result).toContainText(/wins the poker night!|tie for first!/)
  await expect(result).toContainText('10, 6 and 3 points')
  await tv.screenshot({ path: `${SHOTS}/111-poker-night-result-tv.png`, fullPage: true })
  // Another one starts from the same choices.
  await expect(night(tv).getByRole('radio', { name: /Poker night/ })).toBeChecked()
  await expect(tv.getByLabel(/About/)).toHaveValue('30')
})

test('a blackjack night: a score every ten hands, and it waits when everybody is away', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones, code } = await gathered(browser, 'Blackjack', 'Relaxed', ['Ada', 'Ben'], true)
  await night(tv).getByText('Blackjack night').click()
  await expect(tv.getByLabel('Decks')).toHaveValue('6')
  await startGame(tv, 'Blackjack')
  const table = tv.getByTestId('blackjack-tv')
  await expect(table).toContainText('Hand 1 · 6 decks')
  await expect(table).toContainText('The next score in 10 hands')
  const [ada, ben] = phones
  const chair = (p: Page) => p.getByTestId('table-seat')
  const next = tv.getByRole('button', { name: 'Next hand' })

  const play = async (p: Page) => {
    await p.getByRole('button', { name: /^Bet \d/ }).click()
  }
  const stand = async (p: Page) => {
    await expect(p.getByTestId('blackjack-phone')).not.toHaveAttribute('data-stage', 'betting')
    const button = p.getByRole('button', { name: 'Stand' })
    if (await button.isVisible()) await button.click()
    await expect(tv.locator('[data-testid=blackjack-tv][data-stage=settled]')).toBeVisible()
  }

  // Ben doesn't bet. After two hands of that the table stops waiting for them.
  for (let hand = 1; hand <= 2; hand++) {
    await play(ada)
    await tv.getByRole('button', { name: /^Deal now/ }).click()
    await stand(ada)
    await next.click()
  }
  await expect(chair(ben)).toContainText("You've stepped away")
  await expect(table.getByTestId('blackjack-seat').filter({ hasText: 'Ben' })).toContainText('Stepped away')
  await ben.screenshot({ path: `${SHOTS}/111-blackjack-night-away-phone.png` })

  // Cleo comes in the middle of it, and plays along at once.
  const cleo = await joinAs(browser, code, 'Cleo')
  await chair(cleo).getByRole('button', { name: 'Sit down' }).click()
  await expect(chair(cleo)).toHaveCount(0)
  for (let hand = 3; hand <= 10; hand++) {
    await expect(ada.getByText(`Hand ${hand}`, { exact: true })).toBeVisible()
    await play(ada)
    await play(cleo)
    for (const p of [ada, cleo]) {
      await expect(p.getByTestId('blackjack-phone')).not.toHaveAttribute('data-stage', 'betting')
      const button = p.getByRole('button', { name: 'Stand' })
      if (await button.isVisible()) await button.click()
    }
    await expect(tv.locator('[data-testid=blackjack-tv][data-stage=settled]')).toBeVisible()
    if (hand === 4) {
      await tv.screenshot({ path: `${SHOTS}/111-blackjack-night-tv.png` })
      await ada.screenshot({ path: `${SHOTS}/111-blackjack-night-phone.png`, fullPage: true })
    }
    if (hand < 10) await next.click()
  }
  await expect(tv.getByTestId('ten-hands')).toContainText("That's the score!")
  await expect(ada.getByTestId('my-ten-hands')).toBeVisible()
  await tv.waitForTimeout(700)
  await tv.screenshot({ path: `${SHOTS}/111-blackjack-night-score-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/111-blackjack-night-score-phone.png`, fullPage: true })

  // Everybody goes to get something to eat. The table waits until the first one is back.
  await next.click()
  await expect(table).toContainText('The next score in 10 hands')
  await cleo.getByRole('button', { name: /Step away/ }).click()
  await ada.getByRole('button', { name: /Step away/ }).click()
  await expect(tv.getByTestId('break')).toContainText('Everybody has stepped away')
  await expect(table).toContainText('Nobody is playing')
  await expect(next).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/111-blackjack-night-nobody-tv.png` })
  await chair(ada).getByRole('button', { name: "I'm back" }).click()
  await expect(tv.getByTestId('break')).toHaveCount(0)
  await expect(ada.getByText(/^Hand 1\d$/)).toBeVisible()

  await tv.getByRole('button', { name: 'Make this the last hand' }).click()
  const deal = tv.getByRole('button', { name: /^Deal now/ })
  if (await deal.isVisible()) await deal.click()
  const see = tv.getByRole('button', { name: 'See the scores' })
  await see.or(tv.getByTestId('cards-result')).first().waitFor()
  if (await see.isVisible()) await see.click()
  await expect(tv.getByTestId('cards-result')).toContainText(/wins the night!|tie for first!/)
  await expect(ada.getByTestId('cards-result')).toContainText('(you)')
  await tv.screenshot({ path: `${SHOTS}/111-blackjack-night-result-tv.png`, fullPage: true })
})
