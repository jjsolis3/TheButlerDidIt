import { expect, test } from '@playwright/test'
import { mkdirSync, readFileSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { gathered } from './parlor-play'

// A round of A Pinch of Truth (#179): everyone makes something up, and nothing says which one is true until it's told.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

type Card = { question: string; answer: string; note: string }
const deck = JSON.parse(readFileSync(new URL('../../../content/parlor/a-pinch-of-truth.json', import.meta.url), 'utf8')) as { family: Card[] }
const NAMES = ['Ada', 'Ben', 'Cleo', 'Dev']
const FIBS = ['A borrowed tuba', 'Nine angry geese', 'The mayor’s left shoe', 'A very long noodle']

test('a pinch of truth: made-up answers, a true one, and who fell for what', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones } = await gathered(browser, 'A Pinch of Truth', 'No clock', NAMES)
  await tv.getByRole('button', { name: 'Start A Pinch of Truth' }).click()
  const board = tv.getByTestId('pinch-tv')
  const options = tv.getByTestId('pinch-options')
  const card = async () => {
    const question = await board.getByRole('heading', { level: 1 }).textContent()
    return deck.family.find((c) => c.question === question)!
  }

  for (let q = 1; q <= 5; q++) {
    await expect(board).toContainText(`Question ${q} of 5`)
    await expect(board).toHaveAttribute('data-stage', 'writing')
    const { answer, note } = await card()
    for (const p of [tv, ...phones]) await expect(p.getByText(answer, { exact: true })).toHaveCount(0)

    for (const [i, page] of phones.entries()) {
      const field = page.getByLabel('Your made-up answer')
      await expect(field).toHaveValue('') // nothing left from the question before
      if (q === 1 && i === 0) {
        // Whoever knows it has to come up with something else. A reload in the middle of it loses nothing.
        await field.fill(answer.toLowerCase())
        await page.getByRole('button', { name: 'Add it to the others' }).click()
        await expect(page.getByText("That's too close to the truth!")).toBeVisible()
        await field.fill(FIBS[0])
        await page.screenshot({ path: `${SHOTS}/99-pinch-write-phone.png`, fullPage: true })
        await page.reload()
        await expect(page.getByLabel('Your made-up answer')).toHaveValue(FIBS[0])
        await tv.screenshot({ path: `${SHOTS}/99-pinch-writing-tv.png` })
      }
      // From the second question on, two of them have no ideas, and the house helps out.
      if (q > 1 && i > 1) await page.getByRole('button', { name: 'Nothing comes to mind' }).click()
      else {
        await page.getByLabel('Your made-up answer').fill(`${FIBS[i].toLowerCase()}.`)
        await page.getByRole('button', { name: 'Add it to the others' }).click()
      }
    }

    // All dressed the same, and nobody's name by any of them.
    await expect(board).toHaveAttribute('data-stage', 'picking')
    await expect(options.getByRole('listitem')).toHaveCount(q === 1 ? 5 : 4)
    await expect(options).toContainText(answer)
    await expect(options).toContainText(FIBS[0])
    await expect(options).not.toContainText(/Ada|Ben|Cleo|Dev|truth|house/)
    await expect(options.locator('[data-true]')).toHaveCount(0)
    if (q === 1) await tv.screenshot({ path: `${SHOTS}/99-pinch-pick-tv.png` })

    // Ada always knows. Everybody else falls for Ada's, and Ben's own isn't on Ben's phone.
    for (const [i, page] of phones.entries()) {
      const choices = page.getByRole('radiogroup', { name: 'Which one is true?' })
      await expect(choices).toBeVisible()
      if (i === 1) {
        await expect(choices.getByText(FIBS[1], { exact: true })).toHaveCount(0)
        if (q === 1) {
          // Not fit for the big screen: gone from every one of them, and back.
          await options.getByRole('listitem').filter({ hasText: FIBS[2] }).getByRole('button', { name: '🙈 Hide' }).click()
          for (const p of [tv, page, phones[3]]) await expect(p.getByText(FIBS[2], { exact: true })).toHaveCount(0)
          await options.getByRole('button', { name: 'Show' }).click()
          await expect(choices.getByText(FIBS[2], { exact: true })).toBeVisible()
        }
      }
      await choices.getByText(i === 0 ? answer : FIBS[0], { exact: true }).click()
      if (q === 1 && i === 1) await page.screenshot({ path: `${SHOTS}/99-pinch-pick-phone.png`, fullPage: true })
      await page.getByRole('button', { name: 'I believe this one' }).click()
      if (i < 3) await expect(page.getByText('You believe', { exact: true })).toBeVisible()
    }

    await expect(board).toHaveAttribute('data-stage', 'told')
    await expect(options.locator('[data-true=true]')).toContainText(answer)
    await expect(options.locator('[data-true=true]')).toContainText('The truth! Ada knew better.')
    await expect(options.getByRole('listitem').filter({ hasText: FIBS[0] })).toContainText('Made up by Ada. Fooled Ben, Cleo and Dev.')
    await expect(board).toContainText(note)
    await expect(phones[0].getByText('You found the truth!')).toBeVisible()
    await expect(phones[0].getByText('Ben, Cleo and Dev fell for yours!')).toBeVisible()
    await expect(phones[1].getByText('Ada made that up.')).toBeVisible()
    await expect(phones[1].getByText('Nobody fell for yours.')).toBeVisible()
    if (q === 2) await expect(options).toContainText('Made up by the house.')
    if (q === 1) {
      await tv.waitForTimeout(800) // the truth fades in
      await tv.screenshot({ path: `${SHOTS}/99-pinch-told-tv.png` })
      await phones[0].screenshot({ path: `${SHOTS}/99-pinch-told-phone.png`, fullPage: true })
      await phones[1].screenshot({ path: `${SHOTS}/99-pinch-fooled-phone.png`, fullPage: true })
    }
    // Without a clock, anyone can go on.
    await phones[q % 4].getByRole('button', { name: q < 5 ? 'Next question' : 'See the scores' }).click()
  }

  const result = tv.getByTestId('pinch-result')
  await expect(result).toContainText('Ada gets the most salt!')
  await expect(result.getByLabel('25 pinches of salt')).toBeVisible() // five times two for the truth, and three for the fooled
  await tv.screenshot({ path: `${SHOTS}/99-pinch-scores-tv.png` })

  // The best fibs wait for the host to put them on the recap.
  await tv.getByRole('button', { name: 'End the evening' }).click()
  await expect(tv.getByRole('list', { name: 'Drawings and answers' })).toContainText('Fooled 3 of you')
})
