import { expect, test } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening } from './parlor-play'

// A round of Flock Together (#157). Answers are secret until the question closes, the host puts together the ones that
// mean the same, the biggest flock gets its feathers, and the only odd one out is stuck with the Odd Duck.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

test('flock together: answer in secret, sort the flocks, and mind the Odd Duck', async ({ browser }) => {
  test.setTimeout(120_000)
  const tv = await newEvening(browser)
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const phones = []
  for (const name of ['Ada', 'Ben', 'Cleo', 'Dev']) phones.push(await joinAs(browser, code, name))
  const [ada, ben, cleo, dev] = phones
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Flock Together/).first().click()
  await expect(tv.getByText('35 seconds to answer')).toBeVisible() // this game's times, not Doodle Relay's
  await tv.screenshot({ path: `${SHOTS}/99-flock-lobby-tv.png` })
  await tv.getByRole('button', { name: 'Start Flock Together' }).click()

  const answer = async (texts: (string | null)[]) => {
    for (const [i, text] of texts.entries()) {
      if (text === null) continue
      await phones[i].getByLabel('Your answer').fill(text)
      await phones[i].getByRole('button', { name: "That's my answer" }).click()
      await expect(phones[i].getByTestId('flock-outcome')).toContainText(text)
    }
  }
  const flocks = tv.getByTestId('flocks').getByRole('listitem')

  // Question 1. Nobody's answer is on another screen until everyone has answered.
  await expect(tv.getByText('Question 1 of 6')).toBeVisible()
  const question = (await tv.getByTestId('flock-tv').getByRole('heading').textContent())!
  await expect(ada.getByRole('heading', { name: question })).toBeVisible()
  await expect(ada.getByRole('button', { name: "That's my answer" })).toBeDisabled()
  await ada.getByLabel('Your answer').fill('Dogs')
  await ada.reload() // what's typed survives a reload
  await expect(ada.getByLabel('Your answer')).toHaveValue('Dogs')
  await ada.screenshot({ path: `${SHOTS}/99-flock-answer-phone.png`, fullPage: true })
  await answer(['Dogs', 'a dog!', 'Puppy'])
  await expect(tv.getByTestId('flock-tv').locator('[data-done=true]')).toHaveCount(3)
  for (const screen of [tv, ben, dev]) await expect(screen.getByText('Dogs')).toHaveCount(0)
  await expect(ada.getByTestId('flock-outcome')).toContainText('Waiting for Dev.')
  await tv.screenshot({ path: `${SHOTS}/99-flock-answering-tv.png` })
  await answer([null, null, null, 'Spaghetti'])

  // "Dogs" and "a dog!" are already one flock. The host says a puppy is a dog too.
  await expect(flocks).toHaveCount(3)
  await expect(flocks.first()).toContainText('Ada, Ben')
  await expect(cleo.getByTestId('flock-outcome')).toContainText('Nobody else did… unless')
  await tv.getByRole('button', { name: '“Puppy” is the same as another' }).click()
  await tv.screenshot({ path: `${SHOTS}/99-flock-sorting-tv.png` })
  await tv.getByRole('button', { name: 'The same as “Dogs”' }).click()
  await expect(flocks).toHaveCount(2)
  await expect(flocks.first()).toContainText('Ada, Ben, Cleo')
  // The wrong two? Take them apart, and do it again.
  await tv.getByRole('button', { name: 'Take apart' }).click()
  await expect(flocks).toHaveCount(3)
  await tv.getByRole('button', { name: '“Puppy” is the same as another' }).click()
  await tv.getByRole('button', { name: 'The same as “Dogs”' }).click()
  await tv.getByRole('button', { name: 'Count the flocks' }).click()
  await expect(flocks.first()).toContainText('A feather each!')
  await expect(tv.getByText('Dev gets the Odd Duck!')).toBeVisible()
  await expect(cleo.getByText('A feather for you!')).toBeVisible()
  await expect(dev.getByText('The Odd Duck is yours now!')).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/99-flock-counted-tv.png` })
  await cleo.screenshot({ path: `${SHOTS}/99-flock-feather-phone.png`, fullPage: true })
  await dev.screenshot({ path: `${SHOTS}/99-flock-duck-phone.png`, fullPage: true })

  // Question 2. The host hides a rude answer, and calls time: what's typed is handed in, an empty phone is not.
  await tv.getByRole('button', { name: 'Next question' }).click()
  await expect(tv.getByText('Question 2 of 6')).toBeVisible()
  await expect(tv.locator('[data-done]', { hasText: 'Dev' })).toContainText('🦆')
  await answer(['Something rude', 'Something rude'])
  await cleo.getByLabel('Your answer').fill('Cake')
  await tv.getByRole('button', { name: 'Call time (2 still thinking)' }).click()
  await expect(tv.getByText('No answer from Dev.')).toBeVisible()
  await expect(flocks).toHaveCount(2)
  await expect(flocks.filter({ hasText: 'Cake' })).toContainText('Cleo')
  await flocks.first().getByRole('button', { name: /Hide/ }).click()
  await expect(tv.getByText('Something rude')).toHaveCount(0)
  await expect(flocks.first()).toContainText('Hidden')
  await tv.getByRole('button', { name: 'Count the flocks' }).click()
  await expect(tv.getByText('Cleo gets the Odd Duck!')).toBeVisible()
  await expect(dev.getByText("You didn't answer this one.")).toBeVisible()

  // The rest of the round, then the scores: Ada and Ben most often, Dev after them, and Cleo has the duck.
  for (let q = 3; q <= 6; q++) {
    await tv.getByRole('button', { name: 'Next question' }).click()
    await expect(tv.getByText(`Question ${q} of 6`)).toBeVisible()
    await answer(['Moon', 'moon', 'The Moon', q === 6 ? 'Sun' : 'Moon'].map((t, i) => (q === 6 && i === 2 ? 'Suns' : t)))
    await tv.getByRole('button', { name: 'Count the flocks' }).click()
    await expect(tv.getByText('Cleo still has the Odd Duck.')).toBeVisible()
  }
  await tv.getByRole('button', { name: 'See the scores' }).click()
  const result = tv.getByTestId('flock-result').getByRole('listitem')
  await expect(result).toHaveText([/Ada.*6.*\+3/, /Ben.*6.*\+3/, /Dev.*4.*\+2/, /Cleo.*Odd Duck/])
  await expect(tv.getByTestId('scores')).toContainText('3 points')
  await tv.screenshot({ path: `${SHOTS}/99-flock-scores-tv.png` })
  await ada.screenshot({ path: `${SHOTS}/99-flock-scores-phone.png`, fullPage: true })

  // The evening goes on with the other game.
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Doodle Relay/).first().click()
  await tv.getByRole('button', { name: 'Start Doodle Relay' }).click()
  for (const p of phones) await expect(p.getByTestId('task-draw')).toBeVisible()
})
