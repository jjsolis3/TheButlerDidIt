import { expect, type Page } from '@playwright/test'

// What several murder-mystery specs do on the host's screen.

/** Guests without a phone, who share the host's device: a form on the page that stays open for the next one. */
export async function addGuests(host: Page, names: string[]) {
  await host.getByRole('button', { name: 'Add a pass-and-play guest' }).click()
  for (const name of names) {
    await host.getByLabel("Guest's name").fill(name)
    await host.getByRole('button', { name: 'Add guest' }).click()
    await expect(host.getByText(`✓ ${name} is in.`)).toBeVisible()
  }
  await host.getByRole('button', { name: 'Done' }).click()
}

/** From "Reveal the truth" to the killer's name (#184): every accusation by itself, then the suspects crossed off. */
export async function unmask(host: Page, accusations: number, look?: (step: 'accusations' | 'suspects') => Promise<unknown>) {
  for (let i = 1; i <= accusations; i++) {
    await expect(host.getByText(`The accusations · ${i} of ${accusations}`)).toBeVisible()
    if (i === accusations) await look?.('accusations')
    await host.getByRole('button', { name: i < accusations ? 'Next accusation' : 'Cross off the innocent' }).click()
  }
  await expect(host.getByRole('heading', { name: 'It was one of these two' })).toBeVisible({ timeout: 20_000 })
  await look?.('suspects')
  await host.getByRole('button', { name: 'Unmask the killer' }).click()
  await expect(host.getByText('The murderer was')).toBeVisible()
}

/** The explanation, paragraph by paragraph, until "How close were we?" is up. */
export async function explain(host: Page, paragraphs: number, look?: () => Promise<unknown>) {
  for (let i = 1; i <= paragraphs; i++) {
    await host.getByRole('button', { name: 'Continue' }).click()
    await expect(host.locator('p.font-display.text-xl')).toHaveCount(i)
  }
  await look?.()
  await host.getByRole('button', { name: 'Continue' }).click()
  await expect(host.getByRole('heading', { name: 'How close were we?' })).toBeVisible()
}

/** Every guest's goals in turn (#184), until the awards. `look` is called on each, before the host goes on without the last votes. */
export async function settleGoals(host: Page, guests: number, look?: (guest: number) => Promise<unknown>) {
  await host.getByRole('button', { name: 'Settle the scores' }).click()
  for (let i = 1; i <= guests; i++) {
    await expect(host.getByText(`Secret goals · ${i} of ${guests}`)).toBeVisible()
    await look?.(i)
    await host.getByRole('button', { name: i < guests ? 'Next guest' : 'On to the awards' }).click()
    const anyway = host.getByRole('button', { name: /still voting\. Go on anyway\?/ })
    const next = i < guests ? host.getByText(`Secret goals · ${i + 1} of ${guests}`) : host.getByRole('heading', { name: 'Awards' })
    await expect(anyway.or(next).first()).toBeVisible()
    if (await anyway.isVisible()) await anyway.click()
  }
  await expect(host.getByRole('heading', { name: 'Awards' })).toBeVisible()
}
