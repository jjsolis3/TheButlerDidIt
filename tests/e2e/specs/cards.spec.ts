import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening } from './parlor-play'

// Blackjack and Poker (#165): for Adults parties only, with chips that are nothing but a score.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

test('blackjack and poker: bet, play, and keep your cards to yourself', async ({ browser }) => {
  test.setTimeout(180_000)
  const tv = await newEvening(browser)
  await expect(tv.getByText('🍷 Adults parties only')).toHaveCount(2)
  const shelves = tv.getByRole('radiogroup', { name: "Who's playing?" })

  // A Family party isn't offered them.
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  await expect(tv.getByRole('radiogroup', { name: 'Game' })).toContainText('Slip-Up')
  await expect(tv.getByRole('radiogroup', { name: 'Game' })).not.toContainText('Poker')

  await tv.goto('/host/new')
  await tv.getByRole('tab', { name: /Parlor games/ }).click()
  await shelves.getByText(/Adults/).click()
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const phones: Page[] = []
  for (const name of ['Ada', 'Ben', 'Cleo']) phones.push(await joinAs(browser, code, name))

  // ---- Blackjack
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Blackjack/).first().click()
  await expect(tv.getByText('20 seconds to bet, 45 to play')).toBeVisible()
  await expect(tv.getByLabel('Hands')).toHaveValue('6')
  await tv.getByLabel('Hands').selectOption('3')
  await tv.getByLabel('Decks').selectOption('8')
  await tv.screenshot({ path: `${SHOTS}/100-cards-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Blackjack' }).click()
  const table = tv.getByTestId('blackjack-tv')
  await expect(table).toHaveAttribute('data-stage', 'betting')
  await expect(table).toContainText('Hand 1 of 3 · 8 decks')
  await phones[0].screenshot({ path: `${SHOTS}/100-blackjack-bet-phone.png`, fullPage: true })
  await phones[0].getByRole('radiogroup', { name: 'Your bet' }).getByText('50', { exact: true }).click()
  await phones[0].getByRole('button', { name: 'Bet 50' }).click()
  await expect(phones[0].getByRole('heading', { name: 'Your bet is in' })).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/100-blackjack-bet-tv.png` })
  for (const p of phones.slice(1)) await p.getByRole('button', { name: 'Bet 25' }).click()

  // Everyone stands, one hand after the other. While anybody plays, the house's second card is nobody's business.
  const house = table.getByRole('group', { name: "The house's cards" })
  const settled = tv.locator('[data-testid=blackjack-tv][data-stage=settled]')
  await expect(table).not.toHaveAttribute('data-stage', 'betting')
  if ((await table.getAttribute('data-stage')) === 'playing') {
    await expect(house.getByRole('img')).toHaveCount(2)
    await expect(house.getByRole('img', { name: 'a card, face down' })).toHaveCount(1)
    await tv.screenshot({ path: `${SHOTS}/100-blackjack-play-tv.png` })
    await phones[0].screenshot({ path: `${SHOTS}/100-blackjack-play-phone.png`, fullPage: true })
    let asked = false
    for (const p of phones) {
      await expect(p.getByTestId('blackjack-phone')).not.toHaveAttribute('data-stage', 'betting')
      const stand = p.getByRole('button', { name: 'Stand' })
      if (!(await stand.isVisible())) continue // dealt a blackjack: nothing to decide
      if (!asked) {
        await p.getByRole('button', { name: /Hint/ }).click()
        await expect(p.getByTestId('hint')).toContainText(/Hit|Stand|Double|Split/)
        await p.screenshot({ path: `${SHOTS}/100-blackjack-hint-phone.png`, fullPage: true })
        asked = true
      }
      await stand.click()
    }
  }
  await expect(settled).toBeVisible()
  await expect(house.getByRole('img', { name: 'a card, face down' })).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/100-blackjack-settled-tv.png` })
  await phones[0].screenshot({ path: `${SHOTS}/100-blackjack-settled-phone.png`, fullPage: true })
  await phones[0].getByRole('button', { name: 'Next hand' }).click()
  await expect(table).toContainText('Hand 2 of 3')
  await expect(table).toContainText(/\d{3} cards left in the shoe/)

  // The rest without anyone betting: the host deals, and whoever hasn't bet sits it out.
  await tv.getByRole('button', { name: /^Deal now/ }).click()
  await expect(table).toContainText('The last hand')
  await expect(tv.getByRole('button', { name: 'Make this the last hand' })).toHaveCount(0)
  await tv.getByRole('button', { name: /^Deal now/ }).click()
  await expect(tv.getByTestId('cards-result')).toBeVisible({ timeout: 10_000 })
  await expect(tv.getByTestId('cards-result')).toContainText('the next game starts afresh')
  await expect(phones[0].getByTestId('cards-result')).toContainText('(you)')
  await tv.screenshot({ path: `${SHOTS}/100-blackjack-scores-tv.png` })
  await phones[0].screenshot({ path: `${SHOTS}/100-blackjack-scores-phone.png`, fullPage: true })

  // Again, with the same decks, but now until the host has had enough.
  await expect(tv.getByLabel('Decks')).toHaveValue('8')
  await expect(tv.getByLabel('Hands')).toHaveValue('3')
  await tv.getByLabel('Hands').selectOption('Keep playing until I stop it')
  await expect(tv.getByLabel(/Hints/)).toBeChecked()
  await tv.getByRole('button', { name: 'Play another round' }).click()
  for (let hand = 1; hand <= 4; hand++) {
    await expect(phones[0].getByText(`Hand ${hand}`, { exact: true })).toBeVisible()
    await tv.getByRole('button', { name: /^Deal now/ }).click()
  }
  await expect(phones[0].getByText('Hand 5', { exact: true })).toBeVisible()
  await tv.getByRole('button', { name: 'Make this the last hand' }).click()
  await expect(phones[0].getByText('The last hand')).toBeVisible()
  await tv.getByRole('button', { name: /^Deal now/ }).click()
  await expect(tv.getByTestId('cards-result')).toBeVisible({ timeout: 10_000 })

  // ---- Poker
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Poker/).first().click()
  await expect(tv.getByLabel('Decks')).toHaveCount(0) // always one
  await tv.getByRole('button', { name: 'Start Poker' }).click()
  const poker = tv.getByTestId('poker-tv')
  await expect(poker).toContainText('Blinds 10 and 20')
  await Promise.all(phones.map((p) => expect(p.getByTestId('poker-phone')).toBeVisible()))
  const whoIsUp = async () => {
    const turn = tv.locator('[data-testid=poker-seat][data-up=true]')
    const name = (await turn.locator('span.truncate').innerText()).trim()
    return phones[['Ada', 'Ben', 'Cleo'].indexOf(name)]
  }

  // Cards are face down until their owner looks, and never on anyone else's screen.
  for (const p of phones) await expect(p.getByTestId('own-cards').getByRole('img', { name: 'a card, face down' })).toHaveCount(2)
  const first = await whoIsUp()
  await first.getByTestId('own-cards').click()
  const mine = await first.getByTestId('own-cards').locator('[data-card]').evaluateAll((all) => all.map((c) => (c as HTMLElement).dataset.card!))
  expect(mine).toHaveLength(2)
  for (const screen of [tv, ...phones.filter((p) => p !== first)]) for (const c of mine) await expect(screen.locator(`[data-card="${c}"]`)).toHaveCount(0)
  await expect(first.getByTestId('own-cards')).toContainText('You have')
  await expect(first.getByRole('heading', { name: 'Your turn!' })).toBeVisible()
  await first.screenshot({ path: `${SHOTS}/100-poker-turn-phone.png`, fullPage: true })
  // Help with the move, for the one who asks and nobody else. It says what's in their hand, so a tap puts it away.
  await first.getByRole('button', { name: /Hint/ }).click()
  await expect(first.getByTestId('hint')).toContainText(/You have .* times in 100/)
  await first.screenshot({ path: `${SHOTS}/100-poker-hint-phone.png`, fullPage: true })
  for (const screen of [tv, ...phones.filter((p) => p !== first)]) {
    await expect(screen.getByTestId('hint')).toHaveCount(0)
    await expect(screen.getByRole('button', { name: /Hint/ })).toHaveCount(0)
  }
  await first.getByTestId('hint').click()
  await expect(first.getByTestId('hint')).toHaveCount(0)

  await first.getByRole('button', { name: 'Half the pot' }).click()
  await first.getByRole('slider').press('ArrowRight')
  await first.getByRole('button', { name: /^Raise to/ }).click()
  await expect(poker).toContainText('Raised')
  await tv.screenshot({ path: `${SHOTS}/100-poker-betting-tv.png` })
  const folder = await whoIsUp()
  await folder.getByRole('button', { name: 'Fold' }).click()
  await expect(folder.getByText('You folded this one.')).toBeVisible()
  await folder.screenshot({ path: `${SHOTS}/100-poker-folded-phone.png`, fullPage: true })

  // The others call and check until the cards are on the table.
  for (let i = 0; i < 12 && (await poker.getAttribute('data-stage')) === 'betting'; i++) {
    const p = await whoIsUp()
    // The next turn can be the same player's, when the next card comes.
    const turn = await p.getByTestId('poker-phone').getAttribute('data-turn')
    await p.getByRole('button', { name: /^(Check|Call)/ }).click()
    await expect(p.locator(`[data-testid=poker-phone][data-turn="${turn}"]`)).toHaveCount(0)
    await tv.waitForTimeout(250) // and the TV has heard of it too
    if (i === 2) await tv.screenshot({ path: `${SHOTS}/100-poker-board-tv.png` })
  }
  await expect(poker).toHaveAttribute('data-stage', 'handOver')
  await expect(poker.getByTestId('board').getByRole('img')).toHaveCount(5)
  for (const c of mine) await expect(tv.locator(`[data-card="${c}"]`)).toHaveCount(1) // the showdown
  await tv.screenshot({ path: `${SHOTS}/100-poker-showdown-tv.png` })
  await folder.getByRole('button', { name: 'Show everyone my cards' }).click()
  await expect(poker.getByRole('img', { name: 'a card, face down' })).toHaveCount(0)
  await first.screenshot({ path: `${SHOTS}/100-poker-over-phone.png`, fullPage: true })

  // Two more hands. Each time the old cards make way for the new ones, face down, on every phone.
  for (const hand of [2, 3]) {
    await phones[0].getByRole('button', { name: 'Next hand' }).click()
    await expect(poker).toContainText(`Hand ${hand} of 10`)
    for (const p of phones) {
      await expect(p.getByText(`Hand ${hand} of 10`)).toBeVisible()
      await expect(p.getByTestId('own-cards')).toHaveCount(1)
      await expect(p.getByTestId('own-cards').getByRole('img', { name: 'a card, face down' })).toHaveCount(2)
      await expect(p.getByRole('button', { name: 'Next hand' })).toHaveCount(0)
    }
    for (let i = 0; i < 2; i++) {
      const p = await whoIsUp()
      await expect(p.getByRole('button', { name: 'Fold' })).toHaveCount(1)
      await p.getByRole('button', { name: 'Fold' }).click()
      await expect(p.getByRole('button', { name: 'Fold' })).toHaveCount(0)
      await tv.waitForTimeout(250)
    }
    await expect(poker).toHaveAttribute('data-stage', 'handOver')
    for (const p of phones) await expect(p.getByTestId('own-cards')).toHaveCount(1)
  }
  await phones[0].screenshot({ path: `${SHOTS}/100-poker-third-hand-phone.png`, fullPage: true })

  await tv.getByRole('button', { name: 'Make this the last hand' }).click()
  await tv.getByRole('button', { name: 'See the scores' }).click()
  await expect(tv.getByTestId('cards-result')).toBeVisible()
  await expect(phones[1].getByTestId('cards-result')).toContainText('(you)')
  await tv.screenshot({ path: `${SHOTS}/100-poker-scores-tv.png` })
})
