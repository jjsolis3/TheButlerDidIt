import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { gathered } from './parlor-play'

// A round of Best Served Witty (#177): prompts only their writers see, two answers without names, and a laugh per vote.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

const LINES: Record<string, string[]> = {
  Ada: ['A very small trombone', 'Nobody told me it was a wedding'],
  Ben: ['Seventeen geese in a trench coat', 'It was like that when I got here'],
  Cleo: ['Soup', 'My other spaceship is a tractor'],
  Dev: ['The moon, but smaller', 'I panicked and said “you too”'],
}

test('best served witty: two answers, no names, and everyone else decides', async ({ browser }) => {
  test.setTimeout(150_000)
  const { tv, phones } = await gathered(browser, 'Best Served Witty', 'No clock', Object.keys(LINES))
  await tv.getByRole('button', { name: 'Start Best Served Witty' }).click()
  const board = tv.getByTestId('wit-tv')
  await expect(board).toContainText("What's so funny?")

  // Everybody writes their two. A reload in the middle of a word loses nothing.
  const prompts: string[] = []
  const write = async (page: Page, text: string) => {
    await page.getByLabel('Your funny answer').fill(text)
    await page.getByRole('button', { name: /Serve it/ }).click()
  }
  for (const [i, page] of phones.entries()) {
    const [first, second] = Object.values(LINES)[i]
    await expect(page.getByText('Prompt 1 of 2')).toBeVisible()
    prompts.push((await page.getByRole('heading', { level: 1 }).textContent())!)
    await page.getByLabel('Your funny answer').fill(first)
    if (i === 0) {
      await page.screenshot({ path: `${SHOTS}/99-witty-write-phone.png`, fullPage: true })
      await page.reload()
      await expect(page.getByLabel('Your funny answer')).toHaveValue(first)
    }
    await page.getByRole('button', { name: /Serve it/ }).click()
    await expect(page.getByText('Prompt 2 of 2')).toBeVisible()
    await expect(page.getByLabel('Your funny answer')).toHaveValue('')
    if (i < 3) await write(page, second)
    else {
      await tv.screenshot({ path: `${SHOTS}/99-witty-writing-tv.png` })
      for (const prompt of prompts) await expect(tv.getByText(prompt)).toHaveCount(0)
      await page.getByRole('button', { name: 'Nothing comes to mind' }).click()
    }
  }

  // The courses, one by one. Who wrote which isn't on any screen until the votes are in.
  const answers = tv.getByTestId('wit-answers')
  let laughs = 0
  let uncontested = 0
  let hidden = false
  for (let course = 1; course <= 4; course++) {
    await expect(board).toContainText(`Course ${course} of 4`)
    if ((await board.getAttribute('data-stage')) === 'counted') {
      // The one Dev had nothing for.
      uncontested++
      await expect(board).toContainText('every laugh goes to the only answer')
      await expect(answers).toContainText('…nothing came to mind')
      await expect(answers).toContainText('Dev')
      laughs += 2
    } else {
      await expect(answers.getByRole('listitem')).toHaveCount(2)
      await expect(answers).not.toContainText(/Ada|Ben|Cleo|Dev/)
      await expect(board).toContainText('0 of 2 votes are in')
      const writers = []
      const voters = []
      for (const p of phones) {
        await expect(p.getByTestId('wit-choices').or(p.getByText("That's yours up there."))).toBeVisible()
        ;((await p.getByTestId('wit-choices').count()) ? voters : writers).push(p)
      }
      expect([writers.length, voters.length]).toEqual([2, 2])
      if (!hidden) {
        await tv.screenshot({ path: `${SHOTS}/99-witty-vote-tv.png` })
        await voters[0].screenshot({ path: `${SHOTS}/99-witty-vote-phone.png`, fullPage: true })
        await writers[0].screenshot({ path: `${SHOTS}/99-witty-mine-phone.png`, fullPage: true })
      }
      await voters[0].getByTestId('wit-choices').getByRole('button').first().click()
      await expect(board).toContainText('1 of 2 votes are in')
      await expect(voters[0].getByText('You voted for')).toBeVisible()
      if (!hidden) {
        // Not fit for the big screen: gone from every one of them, and back.
        const text = (await answers.getByRole('listitem').nth(1).locator('p').textContent())!
        await answers.getByRole('button', { name: '🙈 Hide' }).nth(1).click()
        for (const p of [tv, ...phones]) await expect(p.getByText(text, { exact: true })).toHaveCount(0)
        await answers.getByRole('button', { name: 'Show' }).click()
        await expect(answers).toContainText(text)
        hidden = true
      }
      await voters[1].getByTestId('wit-choices').getByRole('button').first().click()
      await expect(answers.getByLabel('2 laughs')).toHaveCount(1)
      await expect(answers).toContainText(/Ada|Ben|Cleo|Dev/)
      await tv.screenshot({ path: `${SHOTS}/99-witty-counted-tv.png` })
      await writers[0].screenshot({ path: `${SHOTS}/99-witty-counted-phone.png`, fullPage: true })
      laughs += 2
    }
    // Without a clock, anyone can go on.
    await phones[course % 4].getByRole('button', { name: course < 4 ? 'Next course' : 'See the scores' }).click()
  }
  expect(uncontested).toBe(1)
  const result = tv.getByTestId('wit-result')
  await expect(result).toContainText(/gets the most laughs!|A draw!/)
  const counts = await result.getByLabel(/laugh/).allInnerTexts()
  expect(counts.reduce((sum, t) => sum + Number(t.replace(/\D/g, '')), 0)).toBe(laughs)
  await tv.screenshot({ path: `${SHOTS}/99-witty-scores-tv.png` })

  // The best ones wait for the host to put them on the recap: this is a Family party.
  await tv.getByRole('button', { name: 'End the evening' }).click()
  await expect(tv.getByText('The drawings and answers below are off until you switch them on.')).toBeVisible()
  await expect(tv.getByRole('heading', { name: 'On the page: 0 of 3' })).toBeVisible()
  await expect(tv.getByRole('list', { name: 'Drawings and answers' })).toContainText('2 laughs')
  await tv.screenshot({ path: `${SHOTS}/99-witty-recap-tv.png` })
})
