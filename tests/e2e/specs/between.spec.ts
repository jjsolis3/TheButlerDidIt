import { expect, test, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { gathered } from './parlor-play'

// Somewhere Between (#180): a hidden point only its owner sees, a clue for it, and markers nobody else sees until it's shown.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

// Words that are on no line of the Family deck: those would be sent back.
const CLUES = ['A cup of tea', 'Grandma’s attic', 'A penguin on a bus', 'A lonely slice of pizza', 'A hug from a hedgehog', 'Somebody else’s socks', 'A tractor at a wedding', 'The moon at noon']

/** Touches the line this far along, from 0 to 100. */
async function touch(page: Page, at: number) {
  const bar = (await page.getByTestId('line-bar').boundingBox())!
  await page.mouse.click(bar.x + (Math.min(99.9, Math.max(0.1, at)) / 100) * bar.width, bar.y + bar.height / 2)
}

/** Somewhere this far from the point, on whichever side there's room. */
const off = (point: number, by: number) => (point + by <= 100 ? point + by : point - by)

test('somewhere between: a clue each, and everyone looks for the point', async ({ browser }) => {
  test.setTimeout(150_000)
  const names = ['Ada', 'Ben', 'Cleo', 'Dev']
  const { tv, phones } = await gathered(browser, 'Somewhere Between', 'No clock', names)
  await tv.getByRole('button', { name: 'Start Somewhere Between' }).click()
  const board = tv.getByTestId('between-tv')
  await expect(board).toContainText('Where does it belong?')

  let n = 0
  for (const [i, page] of phones.entries())
    for (let line = 1; line <= 2; line++) {
      await expect(page.getByText(`Your point ${line} of 2`)).toBeVisible()
      await expect(page.getByTestId('between-line')).toHaveAttribute('data-point', /^\d+$/)
      const field = page.getByLabel('Your clue')
      await expect(field).toHaveValue('')
      if (i === 0 && line === 1) {
        await field.fill('About 70 percent')
        await page.getByRole('button', { name: /That’s it/ }).click()
        await expect(page.getByText('No numbers! That would be too easy.')).toBeVisible()
        await field.fill(CLUES[n])
        await page.screenshot({ path: `${SHOTS}/99-between-write-phone.png`, fullPage: true })
        await page.reload()
        await expect(field).toHaveValue(CLUES[n])
        await tv.screenshot({ path: `${SHOTS}/99-between-writing-tv.png` })
      }
      await field.fill(CLUES[n++])
      await page.getByRole('button', { name: /That’s it/ }).click()
    }

  for (let turn = 1; turn <= 8; turn++) {
    await expect(board).toContainText(`Clue ${turn} of 8`)
    await expect(board).toHaveAttribute('data-stage', 'placing')
    const says = (await board.getByText(/ says$/).textContent())!.replace(' says', '')
    const giver = phones[names.indexOf(says)]
    const seekers = phones.filter((p) => p !== giver)
    await expect(giver.getByText(/Don’t nod/)).toBeVisible()
    const point = Number(await giver.getByTestId('between-line').getAttribute('data-point'))
    for (const p of [tv, ...seekers]) await expect(p.getByTestId('between-line')).not.toHaveAttribute('data-point')

    // Right on it, near, and as far away as it gets.
    for (const [i, page] of seekers.entries()) {
      await expect(page.getByRole('button', { name: 'Touch the line' })).toBeDisabled()
      const at = [point, off(point, 9), point > 50 ? 0 : 100][i]
      await touch(page, at)
      const slider = page.getByRole('slider', { name: /^Your marker, from/ })
      if (turn === 1 && i === 0) {
        // With a keyboard as well.
        await slider.press('ArrowLeft')
        await expect(slider).toHaveValue(String(at - 1))
        await slider.press('ArrowRight')
        await page.screenshot({ path: `${SHOTS}/99-between-place-phone.png`, fullPage: true })
      }
      await page.getByRole('button', { name: 'Right there!' }).click()
      if (i === 0) {
        await expect(page.getByText('It’s down. The others are still looking.')).toBeVisible()
        await expect(tv.getByRole('list', { name: 'Markers' })).toHaveCount(0)
        if (turn === 1) {
          await tv.screenshot({ path: `${SHOTS}/99-between-place-tv.png` })
          await giver.screenshot({ path: `${SHOTS}/99-between-giver-phone.png`, fullPage: true })
        }
      }
    }

    await expect(board).toHaveAttribute('data-stage', 'shown')
    await expect(tv.getByTestId('between-line')).toHaveAttribute('data-point', String(point))
    await expect(tv.getByRole('list', { name: 'Markers' }).getByRole('listitem')).toHaveCount(3)
    await expect(seekers[0].getByText('Right on it!')).toBeVisible()
    await expect(seekers[1].getByText('So close!')).toBeVisible()
    await expect(board).toContainText(`${says} gets 2 for the clue`) // 4, 3 and 0 (or 1, from the middle)
    if (turn === 1) {
      await tv.waitForTimeout(700) // the point fades in
      await tv.screenshot({ path: `${SHOTS}/99-between-shown-tv.png` })
      await seekers[1].screenshot({ path: `${SHOTS}/99-between-shown-phone.png`, fullPage: true })
    }
    // Without a clock, anyone can go on.
    await seekers[0].getByRole('button', { name: turn < 8 ? 'Next clue' : 'See the scores' }).click()
  }

  const result = tv.getByTestId('between-result')
  await expect(result).toContainText(/gets the most marks!|A draw!/)
  await tv.screenshot({ path: `${SHOTS}/99-between-scores-tv.png` })
  await tv.getByRole('button', { name: 'End the evening' }).click()
  await expect(tv.getByRole('list', { name: 'Drawings and answers' })).toContainText('2 of 4 marks')
})

test('somewhere between: two play it together', async ({ browser }) => {
  const { tv, phones } = await gathered(browser, 'Somewhere Between', 'No clock', ['Ada', 'Ben'])
  await tv.getByRole('button', { name: 'Start Somewhere Between' }).click()
  for (const page of phones)
    for (let line = 1; line <= 3; line++) {
      await expect(page.getByText(`Your point ${line} of 3`)).toBeVisible()
      await page.getByLabel('Your clue').fill(CLUES[line])
      await page.getByRole('button', { name: /That’s it/ }).click()
    }
  for (let turn = 1; turn <= 6; turn++) {
    await expect(tv.getByTestId('between-tv')).toContainText(`Clue ${turn} of 6`)
    const giver = (await tv.getByText('Ada says').count()) ? 0 : 1
    await expect(phones[giver].getByText(/Don’t nod/)).toBeVisible()
    await expect(phones[1 - giver].getByText(`Clue ${turn} of 6`)).toBeVisible()
    await touch(phones[1 - giver], Number(await phones[giver].getByTestId('between-line').getAttribute('data-point')))
    await phones[1 - giver].getByRole('button', { name: 'Right there!' }).click()
    await phones[giver].getByRole('button', { name: turn < 6 ? 'Next clue' : 'See the scores' }).click()
  }
  await expect(tv.getByTestId('between-result')).toContainText('You read each other’s minds!')
  await expect(tv.getByTestId('between-result')).toContainText('24 of 24 together +3 each')
  await tv.screenshot({ path: `${SHOTS}/99-between-two-tv.png` })
})
