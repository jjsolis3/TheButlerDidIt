import { expect, test, type Page } from './base'
import { mkdirSync } from 'node:fs'
import { SHOTS } from './escape-play'
import { joinAs, newEvening, startGame } from './parlor-play'

// A round of Blend In (#158). One player doesn't know the secret word. Nothing on the TV, on their own phone, or on
// anybody's phone seen from the side says who, until the vote is in.

mkdirSync(SHOTS, { recursive: true })
test.use({ actionTimeout: 15_000 })

test('blend in: one clue each, a secret vote, and the impostor has one try at the word', async ({ browser }) => {
  test.setTimeout(120_000)
  const tv = await newEvening(browser)
  await tv.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await tv.waitForURL(/\/stage\/[A-Z0-9]{6}$/)
  const code = tv.url().split('/').pop()!
  const phones: Record<string, Page> = {}
  for (const name of ['Ada', 'Ben', 'Cleo']) phones[name] = await joinAs(browser, code, name)
  await tv.getByRole('radiogroup', { name: 'Game' }).getByText(/Blend In/).first().click()
  await expect(tv.getByText('40 seconds a clue, 2 minutes to vote')).toBeVisible()
  await tv.screenshot({ path: `${SHOTS}/99-blend-lobby-tv.png` })
  await startGame(tv, 'Blend In')

  // Face down until it's tapped, and it turns itself over again.
  const words = new Map<string, string>()
  let impostor = ''
  for (const [name, page] of Object.entries(phones)) {
    const card = page.getByTestId('role-card')
    await expect(card).toHaveText(/Tap to see your card/)
    await card.click()
    await expect(card).not.toHaveText(/Tap to see your card/)
    const text = (await card.innerText()).split('\n')
    if (text.includes('You’re the impostor')) {
      impostor = name
      await page.screenshot({ path: `${SHOTS}/99-blend-impostor-phone.png`, fullPage: true })
    } else {
      words.set(name, text.filter(Boolean)[1])
      await page.screenshot({ path: `${SHOTS}/99-blend-card-phone.png`, fullPage: true })
    }
  }
  expect(impostor).not.toBe('')
  const others = Object.keys(phones).filter((n) => n !== impostor)
  const secret = words.get(others[0])!
  expect(words.get(others[1])).toBe(secret)
  for (const page of Object.values(phones)) await expect(page.getByTestId('role-card')).toHaveText(/Tap to see your card/, { timeout: 10_000 })

  // Three players go round twice.
  // Any board can be dealt, and a clue that's on it is refused: these are on none of them.
  const clues = ['curvy', 'summery', 'bulky', 'loud', 'sticky', 'ancient']
  for (const [i, clue] of clues.entries()) {
    await expect(tv.getByTestId('blend-tv')).toContainText(`· ${6 - i} clue`) // the TV has caught up with the last one
    const speaker = (await tv.getByTestId('blend-tv').getByRole('heading').innerText()).split(',')[0]
    const page = phones[speaker]
    await expect(page.getByRole('heading', { name: 'Your turn!' })).toBeVisible()
    // With the cards face down, the two who wait have the very same screen, whoever they are.
    const waiting = Object.keys(phones).filter((n) => n !== speaker)
    for (const n of waiting) await expect(phones[n].getByRole('heading', { name: `${speaker}'s turn` })).toBeVisible()
    const [a, b] = await Promise.all(waiting.map((n) => phones[n].getByTestId('blend-phone').evaluate((e) => e.innerHTML.replace(/>\d:\d\d</, '><'))))
    expect(a).toBe(b)
    if (i === 0) {
      const onBoard = await tv.getByRole('list', { name: 'The words on the board' }).getByRole('listitem').allInnerTexts()
      for (const [wrong, problem] of [['two words', 'Just one word!'], [onBoard.find((w) => !w.includes(' '))!, 'on the board']]) {
        await page.getByLabel('Your clue').fill(wrong)
        await page.getByRole('button', { name: "That's my clue" }).click()
        await expect(page.getByText(problem)).toBeVisible()
      }
      await page.screenshot({ path: `${SHOTS}/99-blend-clue-phone.png`, fullPage: true })
    }
    await page.getByLabel('Your clue').fill(clue)
    await page.getByRole('button', { name: "That's my clue" }).click()
    if (i === 3) {
      await expect(tv.getByText('loud', { exact: true })).toBeVisible() // "Cloud" may be on the board
      await tv.screenshot({ path: `${SHOTS}/99-blend-clues-tv.png` })
    }
  }

  // The vote. Nobody sees anyone else's until they're all in.
  await expect(tv.getByRole('heading', { name: 'Who’s bluffing?' })).toBeVisible()
  await phones[others[0]].screenshot({ path: `${SHOTS}/99-blend-vote-phone.png`, fullPage: true })
  const vote = async (from: string, to: string) => {
    await phones[from].getByRole('radiogroup').getByText(to, { exact: true }).click()
    await phones[from].getByRole('button', { name: `Vote for ${to}` }).click()
    await expect(phones[from].getByText(`You voted for ${to}.`).or(phones[from].getByText(/was caught!/))).toBeVisible()
  }
  await vote(others[0], impostor)
  await expect(tv.locator('[data-done=true]')).toHaveCount(1)
  await vote(impostor, others[0])
  await expect(tv.getByText(/votes? *$/)).toHaveCount(0)
  await tv.screenshot({ path: `${SHOTS}/99-blend-voting-tv.png` })
  await vote(others[1], impostor)

  // Caught, with one try at the word. It isn't on their screen or the TV as the secret, and nobody else can answer.
  await expect(tv.getByRole('heading', { name: `${impostor} is the impostor!` })).toBeVisible()
  await expect(tv.getByTestId('blend-votes')).toContainText(`${impostor}: 2 votes`)
  await tv.screenshot({ path: `${SHOTS}/99-blend-guessing-tv.png` })
  await expect(phones[others[0]].getByText('They have one try')).toBeVisible()
  await expect(phones[others[0]].getByRole('radiogroup')).toHaveCount(0)
  await phones[impostor].getByRole('radiogroup').getByText(secret, { exact: true }).click()
  await phones[impostor].screenshot({ path: `${SHOTS}/99-blend-guess-phone.png`, fullPage: true })
  await phones[impostor].getByRole('button', { name: `It's “${secret}”` }).click()

  await expect(tv.getByTestId('blend-result')).toContainText(`${impostor} was the impostor. Caught, but they knew the word!`)
  await expect(tv.getByTestId('blend-result')).toContainText(`The word was ${secret}`)
  await expect(tv.getByTestId('scores').getByRole('listitem').first()).toContainText(impostor)
  await tv.screenshot({ path: `${SHOTS}/99-blend-scores-tv.png` })
  await phones[impostor].screenshot({ path: `${SHOTS}/99-blend-scores-phone.png`, fullPage: true })

  // Another round: new cards, face down, and the host can skip someone's turn.
  await tv.getByRole('button', { name: 'Play another round' }).click()
  for (const page of Object.values(phones)) await expect(page.getByTestId('role-card')).toHaveText(/Tap to see your card/)
  await tv.getByRole('button', { name: /^Skip .*'s turn$/ }).click()
  await expect(tv.getByText('ran out of time')).toBeVisible({ timeout: 15_000 })
})
