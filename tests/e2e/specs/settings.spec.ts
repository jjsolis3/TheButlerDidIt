import { expect, test } from './base'
import { mkdirSync } from 'node:fs'

const SHOTS = 'screenshots'
mkdirSync(SHOTS, { recursive: true })

// Party settings (#102): a host sets how their parties usually start, once, and the host page starts from them.
test('a host saves their usual party settings and the host page starts from them', async ({ page }) => {
  await page.goto('/login')
  await page.getByRole('button', { name: 'Create an account' }).click()
  await page.getByLabel('Your name').fill('Settled Sam')
  await page.getByLabel('Email').fill(`settings-${Date.now()}@example.com`)
  await page.getByLabel('Password').fill('password123')
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByText('Death at Blackwood Manor')).toBeVisible()

  await page.getByRole('button', { name: /account menu/ }).click()
  await page.getByRole('link', { name: 'Party settings' }).click()
  await expect(page.getByRole('heading', { name: 'Party settings' })).toBeVisible()
  // Exact names: "Puzzles" would also match "Who answers the puzzles".
  const pick = (group: string, option: string, nth = 0) =>
    page.getByRole('radiogroup', { name: group, exact: true }).nth(nth).getByRole('radio', { name: option }).click()
  await pick('The host page opens on', '🔐 Escape rooms')
  // Murder mysteries: pass & play on the Family shelf, the funny tone.
  await pick('How you play', 'Pass & play', 0)
  await pick('Shelf', '🧸 Family', 0)
  await pick('Tone', '😂 Funny')
  // Escape rooms: a video call, Family, 30 minutes, Hard, today's challenge.
  await pick('How you play', '💻 On a video call', 1)
  await pick('Shelf', '🧸 Family', 1)
  await pick('Length', '⏱️ 30 min')
  await pick('Difficulty', '😈 Hard')
  await pick('Puzzles', "📅 Today's challenge")
  await pick('Who answers the puzzles', '🃏 Dealt at random') // #132
  await page.screenshot({ path: `${SHOTS}/80-party-settings.png`, fullPage: true })
  await page.getByRole('button', { name: 'Save my settings' }).click()
  await expect(page.getByText('Saved. New parties start like this.')).toBeVisible()

  // The host page opens on escape rooms, set up as saved.
  await page.goto('/host/new')
  await expect(page.getByRole('tab', { name: '🔐 Escape room' })).toHaveAttribute('aria-selected', 'true')
  await expect(page.getByRole('tab', { name: /Family/ })).toHaveAttribute('aria-selected', 'true')
  await expect(page.getByRole('radio', { name: /On a video call/ })).toBeChecked()
  await expect(page.getByRole('radio', { name: /Hard/ })).toBeChecked()
  await expect(page.getByRole('radio', { name: /Today's challenge/ })).toBeChecked()
  await expect(page.getByRole('radio', { name: /Dealt at random/ })).toBeChecked()
  // …and the mysteries too.
  await page.getByRole('tab', { name: '🔎 Murder mystery' }).click()
  await expect(page.getByRole('tab', { name: /Family/ })).toHaveAttribute('aria-selected', 'true')
  await expect(page.getByRole('button', { name: /Pass & play/ })).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByRole('radio', { name: /Funny/ })).toHaveAttribute('aria-checked', 'true')

  // A link that names a difficulty ("Play this room again") still wins over the saved one.
  await page.goto('/host/new?game=escape&difficulty=easy')
  await expect(page.getByRole('radio', { name: /Easy/ })).toBeChecked()

  // "Save these as my usual settings" from the host page: the mysteries now start as a video call.
  await page.goto('/host/new?game=mystery')
  await expect(page.getByRole('button', { name: /Pass & play/ })).toHaveAttribute('aria-pressed', 'true')
  await page.getByRole('button', { name: /Video call/ }).click()
  await page.getByRole('button', { name: 'Save these as my usual settings' }).click()
  await expect(page.getByText('Saved. New parties start like this.')).toBeVisible()
  await page.goto('/settings')
  await expect(page.getByRole('radiogroup', { name: 'How you play' }).first().getByRole('radio', { name: 'Video call' })).toHaveAttribute('aria-checked', 'true')
  // Saving from the mystery tab kept the escape rooms' settings, and now opens on mysteries.
  await expect(page.getByRole('radiogroup', { name: 'Difficulty' }).getByRole('radio', { name: '😈 Hard' })).toHaveAttribute('aria-checked', 'true')
  await expect(page.getByRole('radiogroup', { name: 'The host page opens on' }).getByRole('radio', { name: '🔎 Murder mysteries' })).toHaveAttribute('aria-checked', 'true')
})

// #194: mysteries and escape rooms had settings, and parlor games had none.
test('the usual way to play parlor games: on the host page, and on the TV for every game', async ({ page }) => {
  await page.goto('/login?next=/settings')
  await page.getByRole('button', { name: 'Create an account' }).click()
  await page.getByLabel('Your name').fill('Dealer Dee')
  await page.getByLabel('Email').fill(`parlor-settings-${Date.now()}@example.com`)
  await page.getByLabel('Password').fill('password123')
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByRole('heading', { name: '✏️ Parlor games' })).toBeVisible()

  const pick = (group: string, option: string) => page.getByRole('radiogroup', { name: group, exact: true }).last().getByRole('radio', { name: option, exact: true }).click()
  await pick('How you play', '💻 On a video call')
  await pick("Who's playing", '🍷 Adults')
  await expect(page.getByText("Blackjack and Poker are only there when it's Adults.")).toBeVisible()
  await pick('How long everyone gets', '🛋️ Relaxed')
  await pick('Who gets to answer in Ring for Service', '🔔 First to ring')
  await pick('Hands of Blackjack', '15')
  await pick('Decks in Blackjack', '8 decks')
  await pick('Hands of Poker', 'Until one of you has it all')
  await page.getByLabel('Hints in the card games').uncheck()
  await page.getByLabel('Let the butler host').uncheck()
  await page.screenshot({ path: `${SHOTS}/81-party-settings-parlor.png`, fullPage: true })
  await page.getByRole('button', { name: 'Save my settings' }).click()
  await expect(page.getByText('Saved. New parties start like this.')).toBeVisible()

  // ---- The host page starts from them.
  await page.goto('/host/new?game=parlor')
  await expect(page.getByRole('radio', { name: /Adults/ })).toBeChecked()
  await expect(page.getByRole('radio', { name: /On a video call/ })).toBeChecked()
  await expect(page.getByLabel('Let the butler host')).not.toBeChecked()

  // ---- And so does the TV, game by game.
  await page.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await page.waitForURL('**/stage/*')
  await expect(page.getByRole('radio', { name: /Relaxed/ })).toBeChecked()
  const game = (name: string) => page.getByRole('radiogroup', { name: 'Game' }).getByText(name).click()
  await game('Ring for Service')
  await expect(page.getByRole('radio', { name: /First to ring/ })).toBeChecked()
  await game('Blackjack')
  await expect(page.getByLabel('🃏 Hands')).toHaveValue('15')
  await expect(page.getByRole('combobox', { name: 'Decks' })).toHaveValue('8')
  await expect(page.getByLabel(/Hints/)).not.toBeChecked()
  await game('Poker')
  await expect(page.getByLabel('🃏 Hands')).toHaveValue('keep-playing')
  // Changing it here is for tonight only, and stays when looking at another game.
  await page.getByLabel('🃏 Hands').selectOption('3')
  await game('Blackjack')
  await game('Poker')
  await expect(page.getByLabel('🃏 Hands')).toHaveValue('3')

  // ---- "Save these as my usual settings" on the host page keeps what it doesn't show.
  await page.goto('/host/new?game=parlor')
  await expect(page.getByRole('radio', { name: /Adults/ })).toBeChecked()
  await page.getByText('🧸 Family').click()
  await page.getByRole('button', { name: 'Save these as my usual settings' }).click()
  await expect(page.getByText('Saved. New parties start like this.')).toBeVisible()
  await page.goto('/settings')
  await expect(page.getByRole('radiogroup', { name: "Who's playing" }).getByRole('radio', { name: '🧸 Family' })).toHaveAttribute('aria-checked', 'true')
  await expect(page.getByRole('radiogroup', { name: 'Decks in Blackjack' }).getByRole('radio', { name: '8 decks' })).toHaveAttribute('aria-checked', 'true')
  await expect(page.getByRole('radiogroup', { name: 'The host page opens on' }).getByRole('radio', { name: '✏️ Parlor games' })).toHaveAttribute('aria-checked', 'true')

  // ---- The room votes, and poker is for the whole night (#196).
  await pick("Who picks what's next", '❤️ Everybody votes')
  await expect(page.getByText('After every round each phone gives up to three hearts')).toBeVisible()
  await pick('Hands of Poker', '🏆 A poker night: a tournament')
  await pick('How long a Poker night takes, about', 'Two hours')
  await page.getByLabel('A second chance at a poker night').uncheck()
  await pick("Who's playing", '🍷 Adults')
  await page.screenshot({ path: `${SHOTS}/81-party-settings-nights.png`, fullPage: true })
  await page.getByRole('button', { name: 'Save my settings' }).click()
  await expect(page.getByText('Saved. New parties start like this.')).toBeVisible()
  await page.goto('/host/new?game=parlor')
  await expect(page.getByRole('radio', { name: /Adults/ })).toBeChecked()
  await page.getByRole('button', { name: 'Start the evening and get the invite code' }).click()
  await page.waitForURL('**/stage/*')
  await expect(page.getByTestId('vote')).toContainText('What shall we play first?')
  await page.getByRole('radiogroup', { name: "Who picks what's next" }).getByText('The host picks').click()
  await game('Poker')
  await expect(page.getByRole('radio', { name: /Poker night/ })).toBeChecked()
  await expect(page.getByLabel(/About/)).toHaveValue('120')
  await expect(page.getByLabel(/A second chance/)).not.toBeChecked()
  await game('Blackjack')
  await expect(page.getByRole('radio', { name: /A short game/ })).toBeChecked()
})
