import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { gathered } from './parlor-play'

// Crazy Eights and Cheat, and the bots that can have the empty chairs (#181).

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

/** What's printed on the cards somebody holds. */
const held = (p: Page) => p.getByTestId('hand').locator('[data-card]').evaluateAll((all) => all.map((c) => (c as HTMLElement).dataset.card!))

test('crazy eights: lay, draw, ask for a suit, and a bot plays along', async ({ browser }) => {
  test.setTimeout(240_000)
  const { tv, phones } = await gathered(browser, 'Crazy Eights', 'No clock', ['Ada', 'Ben'])
  await tv.getByLabel('Hands').selectOption('1')
  await expect(tv.getByLabel('Decks')).toHaveCount(0)
  // A full table, for how it fits on the TV.
  await tv.getByLabel('Bots').selectOption('10')
  await tv.screenshot({ path: `${SHOTS}/181-eights-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Crazy Eights' }).click()
  const table = tv.getByTestId('eights-tv')
  await expect(table.getByTestId('card-seat')).toHaveCount(12)
  await expect(table.getByText('One hand')).toBeVisible()
  await expect(table.getByRole('img', { name: 'played by the app' })).toHaveCount(10)
  await tv.screenshot({ path: `${SHOTS}/181-eights-full-tv.png` })

  // Two people and a bot, in an evening of their own.
  const small = await gathered(browser, 'Crazy Eights', 'No clock', ['Ada', 'Ben'])
  await small.tv.getByLabel('Hands').selectOption('1')
  await small.tv.getByLabel('Bots').selectOption('1')
  await small.tv.getByRole('button', { name: 'Start Crazy Eights' }).click()
  const game = small.tv.getByTestId('eights-tv')
  await expect(game.getByTestId('card-seat')).toHaveCount(3)
  await Promise.all(small.phones.map((p) => expect(p.getByTestId('hand')).toHaveAttribute('data-count', /\d/)))

  // Everyone's cards are on their own phone, and on no other screen.
  const [ada, ben] = small.phones
  const [hers, his] = [await held(ada), await held(ben)]
  expect(hers).toHaveLength(5)
  expect(hers.filter((c) => his.includes(c))).toHaveLength(0)
  await expect(small.tv.locator('[data-card]')).toHaveCount(1)
  await ada.getByRole('button', { name: 'Hide my cards' }).click()
  expect(await held(ada)).toHaveLength(0)
  await ada.getByRole('button', { name: 'Show my cards' }).click()

  const over = small.tv.locator('[data-testid=eights-tv][data-stage=handOver]')
  const shot = { turn: false, eight: false, hint: false, asked: false }
  for (let i = 0; i < 400 && !(await over.isVisible()); i++) {
    if (!shot.asked && (await small.tv.getByTestId('asked').isVisible())) {
      shot.asked = true
      await small.tv.screenshot({ path: `${SHOTS}/181-eights-asked-tv.png` })
    }
    const up = (await Promise.all(small.phones.map((p) => p.getByTestId('eights-phone').getAttribute('data-up')))).indexOf('true')
    if (up < 0) {
      await small.tv.waitForTimeout(300)
      continue
    }
    const p = small.phones[up]
    const turn = await p.getByTestId('eights-phone').getAttribute('data-turn')
    if (!shot.hint) {
      shot.hint = true
      await p.getByRole('button', { name: /Hint/ }).click()
      await expect(p.getByTestId('hint')).toContainText(/The .* of|An eight|Draw|Keep/)
      await p.screenshot({ path: `${SHOTS}/181-eights-hint-phone.png`, fullPage: true })
      await p.getByTestId('hint').click()
    }
    // An eight when there is one, to see what it does.
    const fits = p.getByRole('group', { name: 'Your cards' }).locator('button:enabled')
    const eight = fits.filter({ has: p.locator('[data-card^="8"]') })
    if (await eight.count()) {
      await eight.first().click()
      const suits = p.getByRole('group', { name: 'Which suit is next?' })
      await expect(suits.getByRole('button')).toHaveCount(4)
      if (!shot.eight) {
        shot.eight = true
        await p.screenshot({ path: `${SHOTS}/181-eights-suit-phone.png`, fullPage: true })
      }
      await suits.getByRole('button', { name: 'hearts' }).click()
    } else if (await fits.count()) {
      await fits.first().click()
      if (!shot.turn) {
        shot.turn = true
        await p.screenshot({ path: `${SHOTS}/181-eights-turn-phone.png`, fullPage: true })
        await small.tv.screenshot({ path: `${SHOTS}/181-eights-tv.png` })
      }
      await p.getByRole('button', { name: /^Lay the/ }).click()
    } else await p.getByRole('button', { name: /^(Draw a card|Keep it, and pass|Pass)$/ }).click()
    // On to the next turn, or that was their last card, and there is none.
    await expect(p.locator(`[data-testid=eights-phone][data-up=true][data-turn="${turn}"]`)).toHaveCount(0)
  }
  await expect(over).toBeVisible()
  await small.tv.screenshot({ path: `${SHOTS}/181-eights-over-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/181-eights-over-phone.png`, fullPage: true })
  await ben.getByRole('button', { name: 'See the scores' }).click()
  const result = small.tv.getByTestId('cards-result')
  await expect(result).toContainText('A bot takes a place, but no points.')
  await small.tv.screenshot({ path: `${SHOTS}/181-eights-scores-tv.png` })
  // The same table is ready for another round.
  await expect(small.tv.getByLabel('Bots')).toHaveValue('1')
  await expect(small.tv.getByLabel('Hands')).toHaveValue('1')
  await expect(phones[0].getByTestId('hand')).toBeVisible()
})

test('cheat: put something down, say what it is, and get caught', async ({ browser }) => {
  test.setTimeout(180_000)
  const { tv, phones } = await gathered(browser, 'Cheat', 'No clock', ['Ada', 'Ben'])
  await expect(tv.getByText('Cheat needs at least 3 players: 1 more to go. Or let bots have the empty chairs.')).toBeVisible()
  await expect(tv.getByRole('button', { name: 'Start Cheat' })).toBeDisabled()
  await tv.getByLabel('Bots').selectOption('2')
  await tv.getByRole('button', { name: 'Start Cheat' }).click()
  const table = tv.getByTestId('cheat-tv')
  await expect(table.getByTestId('card-seat')).toHaveCount(4)
  await Promise.all(phones.map((p) => expect(p.getByTestId('cheat-phone')).toBeVisible()))
  const stage = () => table.getAttribute('data-stage')
  const upNow = async () => (await Promise.all(phones.map((p) => p.getByTestId('cheat-phone').getAttribute('data-up')))).indexOf('true')

  // Bots take their turns; people let them, until it's one of them.
  const until = async (done: () => Promise<boolean>) => {
    for (let i = 0; i < 200 && !(await done()); i++) {
      const now = await stage()
      if (now === 'doubting') for (const p of phones) await p.getByRole('button', { name: 'Let it go' }).click({ timeout: 300 }).catch(() => {})
      else if (now === 'turned') await tv.getByRole('button', { name: 'Go on' }).click({ timeout: 300 }).catch(() => {})
      else await tv.waitForTimeout(300)
    }
  }
  await until(async () => (await upNow()) >= 0)
  const liar = phones[await upNow()]
  const other = phones.find((p) => p !== liar)!
  await liar.screenshot({ path: `${SHOTS}/181-cheat-turn-phone.png`, fullPage: true })

  // A lie: a card of any other rank than the one it should be.
  const plural = (await liar.getByRole('heading', { level: 1 }).innerText()).replace('Your turn: ', '')
  const rank = { aces: 'A', twos: '2', threes: '3', fours: '4', fives: '5', sixes: '6', sevens: '7', eights: '8', nines: '9', tens: 'T', jacks: 'J', queens: 'Q', kings: 'K' }[plural]!
  const cards = await held(liar)
  const lie = cards.findIndex((c) => c[0] !== rank)
  await liar.getByRole('group', { name: 'Your cards' }).getByRole('button').nth(lie).click()
  await liar.getByRole('button', { name: /^Say “One/ }).click()
  await expect(table).toHaveAttribute('data-stage', 'doubting')
  await expect(table.getByRole('heading', { level: 1 })).toContainText(': “One')
  // Nobody is told what it really was.
  await expect(table.getByTestId('claim').getByRole('img', { name: 'a card, face down' })).toHaveCount(1)
  for (const screen of [tv, other, liar]) await expect(screen.locator(`[data-card="${cards[lie]}"]`)).toHaveCount(0)
  await expect(liar.getByText('Look innocent…')).toBeVisible()
  await other.getByRole('button', { name: /Hint/ }).click()
  await expect(other.getByTestId('hint')).toContainText(/Call it|Let it go/)
  await tv.screenshot({ path: `${SHOTS}/181-cheat-claim-tv.png` })
  await other.screenshot({ path: `${SHOTS}/181-cheat-doubt-phone.png`, fullPage: true })

  await other.getByRole('button', { name: 'Cheat!' }).click()
  await expect(table.getByRole('heading', { name: 'Cheat!' })).toBeVisible()
  await expect(table.getByTestId('claim').locator(`[data-card="${cards[lie]}"]`)).toBeVisible()
  await expect.poll(async () => (await held(liar)).length).toBeGreaterThanOrEqual(cards.length)
  await tv.screenshot({ path: `${SHOTS}/181-cheat-caught-tv.png` })
  await liar.screenshot({ path: `${SHOTS}/181-cheat-caught-phone.png`, fullPage: true })
  await tv.getByRole('button', { name: 'Go on' }).click()
  await expect(table).not.toHaveAttribute('data-stage', 'turned')

  // And round the table once more, so that the bots have had their say.
  await until(async () => (await upNow()) >= 0 && (await liar.getByTestId('cheat-phone').getAttribute('data-up')) !== 'true')
  await expect(table).toHaveAttribute('data-stage', 'playing')
  await expect(other.getByRole('button', { name: 'Tap what you put down' })).toBeDisabled()
})
