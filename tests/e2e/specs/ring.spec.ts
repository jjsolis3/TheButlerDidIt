import { expect, test, type Page } from '@playwright/test'
import { mkdirSync, readFileSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening } from './parlor-play'

// A round of Ring for Service (#176): the question goes up in step on every screen, the first ring stops it, and only
// whoever rang has the answers.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

type Card = { question: string; answer: string; wrong: string[] }
const deck = JSON.parse(readFileSync('../../content/parlor/ring-for-service.json', 'utf8')) as { family: Card[]; mature: Card[] }

test('ring for service: the first to ring answers, and the others get the rest of the question', async ({ browser }) => {
  test.setTimeout(150_000)
  const tv = await newEvening(browser)
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const phones: Page[] = []
  for (const name of ['Ada', 'Ben', 'Cleo']) phones.push(await joinAs(browser, code, name))
  const [ada, ben, cleo] = phones
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Ring for Service/).first().click()
  await expect(tv.getByText('20 seconds to ring, 18 to answer')).toBeVisible()
  await tv.getByRole('radiogroup', { name: 'How long everyone gets' }).getByText('Relaxed').click()
  await tv.screenshot({ path: `${SHOTS}/99-ring-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Ring for Service' }).click()

  const board = tv.getByTestId('ring-tv')
  const question = tv.getByTestId('ring-question')
  const ring = (p: Page) => p.getByRole('button', { name: /RING/ })
  await expect(board).toContainText('Bells at the ready!')
  await expect(ring(ada)).toBeDisabled()
  await tv.screenshot({ path: `${SHOTS}/99-ring-ready-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/99-ring-ready-phone.png`, fullPage: true })

  // It goes up word by word. Somebody who rings at once has heard only the beginning, and so has everybody else.
  await tv.getByRole('button', { name: 'First question' }).click()
  await ring(ben).click()
  await expect(board).toHaveAttribute('data-stage', 'answering')
  await expect(board.getByText('Ben rang!')).toBeVisible()
  const heard = (await question.innerText()).replace(/…$/, '').trim()
  const card = [...deck.family, ...deck.mature].find((c) => c.question.startsWith(heard))!
  expect(heard.length).toBeLessThan(card.question.length)
  await expect(cleo.getByTestId('ring-question')).toHaveText(`${heard}…`)
  await expect(ben.getByTestId('ring-choices').getByRole('button')).toHaveCount(4)
  for (const p of [tv, ada, cleo]) await expect(p.getByText(card.answer, { exact: true })).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/99-ring-rang-tv.png` })
  await ben.screenshot({ path: `${SHOTS}/99-ring-answers-phone.png`, fullPage: true })
  await cleo.screenshot({ path: `${SHOTS}/99-ring-other-phone.png`, fullPage: true })

  // Wrong: the whole question is up, and the others can ring. Cleo doesn't know it, so it's Ada's.
  const choices = await ben.getByTestId('ring-choices').getByRole('button').allInnerTexts()
  const actual = deck.family.find((c) => c.question.startsWith(heard) && choices.includes(c.answer))!
  const wrong = choices.find((c) => c !== actual.answer)!
  await ben.getByRole('button', { name: wrong, exact: true }).click()
  await expect(question).toHaveText(actual.question)
  await expect(board.getByRole('list', { name: 'Not the answer' })).toContainText(`${wrong} (Ben)`)
  await expect(ring(ben)).toHaveCount(0)
  await cleo.getByRole('button', { name: "I don't know this one" }).click()
  await expect(cleo.getByRole('heading', { name: 'Not this one' })).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/99-ring-open-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/99-ring-bell-phone.png`, fullPage: true })
  await ring(ada).click()
  await expect(ada.getByTestId('ring-choices').getByRole('button')).toHaveCount(3)
  await ada.getByRole('button', { name: actual.answer, exact: true }).click()
  await expect(tv.getByTestId('ring-answer')).toHaveText(actual.answer)
  await expect(board).toContainText('Two tips for Ada')
  await expect(ada.getByRole('heading', { name: 'You got it!' })).toBeVisible()
  await expect(board.getByLabel('2 tips')).toHaveCount(1)
  await tv.screenshot({ path: `${SHOTS}/99-ring-told-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/99-ring-told-phone.png`, fullPage: true })

  // Nobody knows the others. The last one comes by itself, without a tap.
  for (let i = 2; i <= 10; i++) {
    if (i < 10) await tv.getByRole('button', { name: 'Next question' }).click()
    await expect(board).toContainText(`Question ${i} of 10`, { timeout: 20_000 })
    for (const p of phones) await p.getByRole('button', { name: "I don't know this one" }).click()
    await expect(board).toContainText('Nobody got it.')
  }
  await tv.getByRole('button', { name: 'See the scores' }).click()
  await expect(tv.getByTestId('ring-result')).toContainText('Ada gets the most tips!')
  await expect(ada.getByTestId('ring-result')).toContainText('Ada (you)')
  await tv.screenshot({ path: `${SHOTS}/99-ring-scores-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/99-ring-scores-phone.png`, fullPage: true })

  // Down to one, there's nobody to ring against.
  await tv.getByRole('button', { name: 'Play another round' }).click()
  await expect(board).toContainText('Bells at the ready!')
  await tv.getByRole('button', { name: 'Remove Cleo' }).click()
  await tv.getByRole('button', { name: 'Remove Ben' }).click()
  await expect(tv.getByTestId('ring-result')).toContainText('Too few people were left')
})
