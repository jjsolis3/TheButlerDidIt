import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening } from './parlor-play'

// A round of Slip-Up (#159): one describes, their team guesses, and the others' first buzz stops the clock until it's settled.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

test('slip-up: describe against the clock, and the buzzer stops it', async ({ browser }) => {
  test.setTimeout(120_000)
  const tv = await newEvening(browser)
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const phones: Page[] = []
  for (const name of ['Ada', 'Ben', 'Cleo', 'Dev']) phones.push(await joinAs(browser, code, name))
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Slip-Up/).first().click()
  await expect(tv.getByText('A minute a turn', { exact: true })).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/99-slip-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Slip-Up' }).click()

  const board = tv.getByTestId('slip-tv')
  /** Who does what this turn, from their own phones. */
  const parts = async () => {
    const found: Record<string, Page[]> = { describer: [], guesser: [], buzzer: [] }
    for (const p of phones) found[(await p.getByTestId('slip-phone').getAttribute('data-role'))!].push(p)
    return found
  }
  await expect(board).toContainText('Turn 1 of 4')
  await Promise.all(phones.map((p) => expect(p.getByTestId('slip-phone')).toBeVisible()))
  const { describer, guesser, buzzer } = await parts()
  expect([describer.length, guesser.length, buzzer.length]).toEqual([1, 1, 2])
  const rule = (await tv.getByTestId('slip-rule').innerText()).trim()
  for (const p of phones) await expect(p.getByText(rule)).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/99-slip-ready-tv.png` })
  await describer[0].screenshot({ path: `${SHOTS}/99-slip-ready-phone.png`, fullPage: true })

  // The phrase is on the describer's phone, and on the buzzers' so they know which words are out. The guesser's and the TV have none.
  await describer[0].getByRole('button', { name: 'Start my turn' }).click()
  const phrase = describer[0].getByTestId('slip-phrase')
  const first = (await phrase.innerText()).trim()
  for (const p of buzzer) await expect(p.getByTestId('slip-phrase')).toHaveText(first)
  await expect(guesser[0].getByRole('heading', { name: 'Guess out loud!' })).toBeVisible()
  for (const p of [guesser[0], tv]) await expect(p.getByText(first, { exact: true })).toHaveCount(0)
  await describer[0].screenshot({ path: `${SHOTS}/99-slip-describe-phone.png`, fullPage: true })
  await buzzer[0].screenshot({ path: `${SHOTS}/99-slip-buzzer-phone.png`, fullPage: true })
  await guesser[0].screenshot({ path: `${SHOTS}/99-slip-guess-phone.png`, fullPage: true })

  await describer[0].getByRole('button', { name: 'They got it!' }).click()
  await expect(phrase).not.toHaveText(first)
  await expect(board.getByRole('list', { name: 'Phrases so far' })).toContainText(first) // said aloud by now
  const second = (await phrase.innerText()).trim()

  // The first buzz stops the clock, on every screen, for as long as they argue.
  await buzzer[0].getByRole('button', { name: 'BUZZ' }).click()
  await expect(board).toHaveAttribute('data-stage', 'buzzed')
  await expect(board.getByRole('heading')).toContainText('buzzed!')
  const clock = tv.getByLabel('Time left')
  const stopped = await clock.innerText()
  await tv.screenshot({ path: `${SHOTS}/99-slip-buzzed-tv.png` })
  await describer[0].screenshot({ path: `${SHOTS}/99-slip-buzzed-phone.png`, fullPage: true })
  await tv.waitForTimeout(2500)
  await expect(clock).toHaveText(stopped)
  await expect(buzzer[1].getByRole('button', { name: 'BUZZ' })).toHaveCount(0)
  // The host waves it off: same phrase, a few seconds more.
  await tv.getByRole('button', { name: 'No, carry on' }).click()
  await expect(board).toHaveAttribute('data-stage', 'talking')
  await expect(phrase).toHaveText(second)
  // The next one is fair, and the describer says so.
  await buzzer[1].getByRole('button', { name: 'BUZZ' }).click()
  await describer[0].getByRole('button', { name: 'Fair enough, I slipped' }).click()
  await expect(phrase).not.toHaveText(second)
  await expect(board.getByLabel('1 point')).toHaveCount(2)
  await describer[0].getByRole('button', { name: 'Skip it (3 left)' }).click()
  await expect(describer[0].getByRole('button', { name: 'Skip it (2 left)' })).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/99-slip-talking-tv.png` })

  // Time. The other team is up, by the same rule, and everybody's part has changed.
  await tv.getByRole('button', { name: 'End this turn' }).click()
  await expect(board).toContainText('Turn 2 of 4', { timeout: 10_000 })
  await expect(tv.getByTestId('slip-rule')).toHaveText(rule)
  await tv.screenshot({ path: `${SHOTS}/99-slip-between-tv.png` })
  await expect(describer[0].getByRole('heading', { name: 'You have the buzzer' })).toBeVisible()
  const next = await parts()
  expect(buzzer).toContain(next.describer[0])
  await tv.getByRole('button', { name: /^Start .*'s turn$/ }).click() // the host can start it for them
  await next.describer[0].getByRole('button', { name: 'They got it!' }).click()
  await expect(board.getByLabel('2 points')).toHaveCount(1)
  for (let turn = 2; turn <= 4; turn++) {
    if (turn > 2) await tv.getByRole('button', { name: /^Start .*'s turn$/ }).click()
    await tv.getByRole('button', { name: 'End this turn' }).click()
    await expect(turn < 4 ? board.getByText(`Turn ${turn + 1} of 4`) : tv.getByTestId('slip-result')).toBeVisible({ timeout: 10_000 })
  }
  await expect(tv.getByTestId('slip-result').getByRole('heading')).toHaveText(/The (Foxes|Owls) win!/)
  await expect(next.describer[0].getByTestId('slip-result')).toContainText('(you)')
  await tv.screenshot({ path: `${SHOTS}/99-slip-scores-tv.png` })
  await next.describer[0].screenshot({ path: `${SHOTS}/99-slip-scores-phone.png`, fullPage: true })

  // Down to three, it's everyone for themselves.
  await tv.getByRole('button', { name: 'Play another round' }).click()
  await expect(board).toContainText('Turn 1 of 4')
  await tv.getByRole('button', { name: 'Remove Dev' }).click()
  await expect(tv.getByTestId('slip-result')).toContainText('Too few people were left')
  await tv.getByRole('button', { name: 'Play another round' }).click()
  await expect(board).toContainText('Turn 1 of 6')
  await expect(board.getByRole('list', { name: 'The score' })).toContainText('on the buzzer')
  await tv.screenshot({ path: `${SHOTS}/99-slip-three-tv.png` })
})
