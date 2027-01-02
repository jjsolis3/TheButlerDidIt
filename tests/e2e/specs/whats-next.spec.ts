import { expect, test, type Page } from './base'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening, startGame } from './parlor-play'

// Who picks what's next (#196): everybody votes, or there's a programme for the evening. And at the end, a title for each.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

/** Three hands of blackjack that nobody bets on: the quickest round there is. */
async function quickRound(tv: Page) {
  for (let hand = 0; hand < 3; hand++) {
    await expect(tv.locator('[data-testid=blackjack-tv][data-stage=betting]')).toContainText(hand < 2 ? `Hand ${hand + 1} of 3` : 'The last hand')
    await tv.getByRole('button', { name: /^Deal now/ }).click()
  }
  await expect(tv.getByTestId('cards-result')).toBeVisible({ timeout: 10_000 })
}

test('everybody votes for the next game, then a programme takes over, and everyone goes home with a title', async ({ browser }) => {
  test.setTimeout(120_000)
  const tv = await newEvening(browser)
  await tv.getByRole('radiogroup', { name: "Who's playing?" }).getByText(/Adults/).click()
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const nextBy = tv.getByRole('radiogroup', { name: "Who picks what's next" })
  const games = tv.getByRole('radiogroup', { name: 'Game' })
  await expect(games).toBeVisible()

  // ---- A vote in the lobby. While it's open there's nothing to start.
  await nextBy.getByText('Everybody votes').click()
  const vote = tv.getByTestId('vote')
  await expect(vote).toContainText('What shall we play first?')
  await expect(games).toHaveCount(0)
  await expect(vote.getByRole('button', { name: /^Count the hearts/ })).toBeDisabled()
  const [ada, ben, cleo] = [await joinAs(browser, code, 'Ada'), await joinAs(browser, code, 'Ben'), await joinAs(browser, code, 'Cleo')]

  const like = async (p: Page, ...liked: (string | RegExp)[]) => {
    const form = p.getByTestId('vote-phone')
    for (const g of liked) await form.getByRole('checkbox', { name: g }).check({ force: true })
    await form.getByRole('button', { name: liked.length === 0 ? "I don't mind" : `Give ${liked.length} ${liked.length === 1 ? 'heart' : 'hearts'}` }).click()
    await expect(form).toHaveCount(0)
  }
  // Three hearts and no more.
  const form = ada.getByTestId('vote-phone')
  for (const g of [/Blackjack/, /Slip-Up/, /Flock Together/]) await form.getByRole('checkbox', { name: g }).check({ force: true })
  await expect(form.getByRole('checkbox', { name: /Blend In/ })).toBeDisabled()
  await ada.screenshot({ path: `${SHOTS}/110-vote-phone.png` })
  await form.getByRole('checkbox', { name: /Flock Together/ }).uncheck({ force: true })
  await form.getByRole('button', { name: 'Give 2 hearts' }).click()
  await expect(ada.getByTestId('voted')).toContainText('Your hearts are in')
  await expect(ada.getByTestId('voted')).toContainText('Waiting for Ben and Cleo.')
  await like(ben, /Blackjack/)

  // The TV says who has voted, and not for what.
  await expect(vote.locator('li[data-done=true]')).toHaveText([/Ada/, /Ben/])
  await expect(vote).not.toContainText('Blackjack')
  await expect(cleo.getByTestId('vote-phone')).not.toContainText(/hearts? in all/)
  await tv.screenshot({ path: `${SHOTS}/110-vote-tv.png` })
  await vote.getByRole('button', { name: 'Count the hearts (1 still to vote)' }).click()
  await expect(vote).toContainText('You want to play')
  await expect(vote.getByLabel('2 hearts')).toBeVisible()
  await expect(cleo.getByTestId('voted')).toContainText('Blackjack')
  await tv.waitForTimeout(700)
  await tv.screenshot({ path: `${SHOTS}/110-vote-counted-tv.png` })

  // What won is ready to start, and the rest is a tap away.
  await expect(games).toHaveCount(0)
  await tv.getByRole('button', { name: 'Play something else first' }).click()
  await expect(games.getByRole('radio', { name: /Blackjack/ })).toBeChecked()
  await tv.getByLabel('Hands').selectOption('3')
  await startGame(tv, 'Blackjack')
  await quickRound(tv)

  // ---- After the round there's another vote. With everybody in, it's counted at once.
  await expect(vote).toContainText('What shall we play next?')
  await ada.screenshot({ path: `${SHOTS}/110-vote-between-phone.png` })
  await like(ada, /Slip-Up/)
  await like(ben)
  await like(cleo, /Slip-Up/, /Cheat/)
  await expect(vote).toHaveAttribute('data-counted', 'true')
  await expect(tv.getByRole('button', { name: 'Start Slip-Up' })).toBeEnabled()
  await expect(ben.getByTestId('voted')).toContainText('Slip-Up')
  await tv.screenshot({ path: `${SHOTS}/110-vote-next-tv.png` })

  // ---- A programme instead: a line-up for an hour and a half, which the host can change.
  await nextBy.getByText('A programme').click()
  const plan = tv.getByTestId('plan')
  await expect(plan).toContainText('How long have you got?')
  await expect(games).toHaveCount(0)
  await plan.getByRole('button', { name: '1½ hours' }).click()
  await expect(plan).toContainText("Tonight's programme")
  const planned = plan.getByTestId('planned')
  const length = await planned.count()
  expect(length).toBeGreaterThanOrEqual(4)
  const title = async (i: number) => (await planned.nth(i).locator('span').first().innerText()).replace(/^\S+\s/, '')
  const first = await title(0)
  await tv.waitForTimeout(700) // it fades in
  await tv.screenshot({ path: `${SHOTS}/110-programme-tv.png` })
  await expect(tv.getByRole('button', { name: new RegExp(`^Start ${first}( night)?$`) })).toBeInViewport({ ratio: 1 })
  await expect(ada.getByTestId('next-planned')).toContainText(first)
  await plan.getByRole('button', { name: `Something else instead of ${first}` }).click()
  await expect(planned.first()).not.toContainText(first)
  await expect(planned).toHaveCount(length)
  const second = await title(1)
  await plan.getByRole('button', { name: `Take ${await title(0)} off the programme` }).click()
  await expect(planned).toHaveCount(length - 1)
  await expect(ada.getByTestId('next-planned')).toContainText(second)
  await ada.screenshot({ path: `${SHOTS}/110-programme-phone.png` })

  // ---- The end: everybody goes home with something, and sees their own first.
  await tv.getByRole('button', { name: 'End the evening' }).click()
  const titles = tv.getByTestId('titles').getByRole('listitem')
  await expect(titles).toHaveCount(3)
  for (const [p, name] of [[ada, 'Ada'], [ben, 'Ben'], [cleo, 'Cleo']] as const) await expect(p.getByTestId('titles').first().getByRole('listitem')).toHaveText(new RegExp(name))
  await tv.waitForTimeout(3_500) // they come up one after another
  await tv.screenshot({ path: `${SHOTS}/110-titles-tv.png`, fullPage: true })
  await ada.screenshot({ path: `${SHOTS}/110-titles-phone.png`, fullPage: true })
})
