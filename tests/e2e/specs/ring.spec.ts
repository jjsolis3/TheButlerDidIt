import { expect, test, type Page } from '@playwright/test'
import { mkdirSync, readFileSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { gathered } from './parlor-play'

// Ring for Service (#176), in both ways: everybody answers once there's been time to read the question (#186), and the
// first to ring, whose ring stops the question, and who has the answers to themselves.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

type Card = { question: string; answer: string; wrong: string[] }
const deck = JSON.parse(readFileSync('../../content/parlor/ring-for-service.json', 'utf8')) as { family: Card[]; mature: Card[] }

test('ring for service: everybody answers, nobody too early, and the fastest right answer earns most', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones } = await gathered(browser, 'Ring for Service', 'Relaxed', ['Ada', 'Ben', 'Cleo'])
  const [ada, ben, cleo] = phones
  await expect(tv.getByText('20 seconds to answer')).toBeVisible()
  await expect(tv.getByRole('radiogroup', { name: 'Who gets to answer' }).getByRole('radio', { name: /Everybody answers/ })).toBeChecked()
  await tv.screenshot({ path: `${SHOTS}/99-ring-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Ring for Service' }).click()
  const board = tv.getByTestId('ring-tv')
  await expect(board).toContainText('Everybody answers!')
  await expect(ada.getByTestId('ring-phone')).toContainText('The fastest right answer earns 3 tips')
  await tv.screenshot({ path: `${SHOTS}/99-ring-ready-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/99-ring-ready-phone.png`, fullPage: true })

  // The whole question at once, on every screen, and nothing to tap until there's been time to read it.
  const answers = (p: Page) => p.getByTestId('ring-choices').getByRole('button')
  await tv.getByRole('button', { name: 'First question' }).click()
  await expect(ada.getByRole('heading', { name: 'Read the question' })).toBeVisible()
  const question = await tv.getByTestId('ring-question').innerText()
  const card = deck.family.find((c) => c.question === question)!
  expect(card, question).toBeTruthy()
  await expect(ada.getByTestId('ring-question')).toHaveText(question)
  await expect(answers(ada)).toHaveCount(4)
  for (const button of await answers(ada).all()) await expect(button).toBeDisabled()
  await tv.screenshot({ path: `${SHOTS}/99-ring-read-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/99-ring-read-phone.png`, fullPage: true })

  // Then the bell, and the same four answers for everybody.
  const answer = (p: Page, text: string) => p.getByTestId('ring-choices').getByRole('button', { name: new RegExp(`^[A-D] ?${text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}`) })
  await expect(ada.getByRole('heading', { name: 'Tap your answer!' })).toBeVisible({ timeout: 20_000 })
  await ada.screenshot({ path: `${SHOTS}/99-ring-answers-phone.png`, fullPage: true })
  await answer(ada, card.answer).click()
  await expect(ada.getByRole('heading', { name: 'Locked in!' })).toBeVisible()
  await expect(board).toContainText('1 of 3 have answered')
  await expect(board.locator('li[data-right=true]')).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/99-ring-answering-tv.png` })
  await answer(ben, card.wrong[0]).click()
  await answer(cleo, card.answer).click()

  await expect(board).toContainText('The quickest right answer: Ada.')
  const right = board.locator('li[data-right=true]').first()
  await expect(right).toContainText(card.answer)
  await expect(right.getByLabel('3 tips')).toHaveCount(1)
  await expect(right.getByLabel('2 tips')).toHaveCount(1)
  await expect(ada.getByRole('heading', { name: 'Right! +3 tips' })).toBeVisible()
  await expect(ben.getByRole('heading', { name: 'Not this time' })).toBeVisible()
  await expect(cleo.getByRole('heading', { name: 'Right! +2 tips' })).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/99-ring-told-tv.png` })
  await ben.screenshot({ path: `${SHOTS}/99-ring-told-phone.png`, fullPage: true })

  // The next one comes by itself. Two answer, and the host doesn't wait for the third.
  await expect(board).toContainText('Question 2 of 10', { timeout: 20_000 })
  for (const p of [ada, ben]) {
    await expect(p.getByRole('heading', { name: 'Tap your answer!' })).toBeVisible({ timeout: 20_000 })
    await answers(p).first().click()
  }
  await tv.getByRole('button', { name: 'Don’t wait for the others' }).click()
  await expect(cleo.getByRole('heading', { name: 'Too late' })).toBeVisible()
})

test('ring for service, first to ring: one answers, and the others get the rest of the question', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones } = await gathered(browser, 'Ring for Service', 'Relaxed', ['Ada', 'Ben', 'Cleo'])
  const [ada, ben, cleo] = phones
  await tv.getByRole('radiogroup', { name: 'Who gets to answer' }).getByText('First to ring').click()
  await tv.getByRole('button', { name: 'Start Ring for Service' }).click()

  const board = tv.getByTestId('ring-tv')
  const question = tv.getByTestId('ring-question')
  const ring = (p: Page) => p.getByRole('button', { name: /RING/ })
  await expect(board).toContainText('Bells at the ready!')
  await expect(ring(ada)).toBeDisabled()

  // It goes up word by word. Somebody who rings at once has heard only the beginning, and so has everybody else.
  await tv.getByRole('button', { name: 'First question' }).click()
  await ring(ben).click()
  await expect(board).toHaveAttribute('data-stage', 'answering')
  await expect(board.getByText('Ben rang!')).toBeVisible()
  const heard = (await question.innerText()).replace(/…$/, '').trim()
  await expect(cleo.getByTestId('ring-question')).toHaveText(`${heard}…`)
  await expect(ben.getByTestId('ring-choices').getByRole('button')).toHaveCount(4)
  const choices = await ben.getByTestId('ring-choices').getByRole('button').allInnerTexts()
  for (const p of [tv, ada, cleo]) for (const choice of choices) await expect(p.getByText(choice, { exact: true })).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/99-ring-rang-tv.png` })
  await ben.screenshot({ path: `${SHOTS}/99-ring-first-answers-phone.png`, fullPage: true })
  await cleo.screenshot({ path: `${SHOTS}/99-ring-other-phone.png`, fullPage: true })

  // Wrong: the whole question is up, and the others can ring. Cleo doesn't know it, so it's Ada's.
  // Which question it is can't be told from a few words: more than one starts with "How many", and has the same answers.
  const maybe = deck.family.filter((c) => c.question.startsWith(heard) && [c.answer, ...c.wrong].every((a) => choices.includes(a)))
  const wrong = choices.find((c) => maybe.every((m) => m.answer !== c))!
  await ben.getByRole('button', { name: wrong, exact: true }).click()
  await expect(question).not.toHaveText(/…$/)
  const whole = await question.innerText()
  const actual = maybe.find((c) => c.question === whole)!
  expect(actual, whole).toBeTruthy()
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
  await tv.screenshot({ path: `${SHOTS}/99-ring-first-told-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/99-ring-first-told-phone.png`, fullPage: true })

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
