import { expect, type Browser } from '@playwright/test'

// What every evening of parlor games starts with: a host at the TV, and guests joining on their phones.

export const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true }

/** A new host at a TV-sized screen, on the page where a party is made, with Parlor games picked. */
export async function newEvening(browser: Browser) {
  const tv = await (await browser.newContext({ viewport: { width: 1920, height: 1080 } })).newPage()
  tv.on('dialog', (d) => d.accept())
  await tv.goto('/login')
  await tv.getByRole('button', { name: 'Create an account' }).click()
  await tv.getByLabel('Your name').fill('Hostess')
  await tv.getByLabel('Email').fill(`parlor-${Date.now()}@example.com`)
  await tv.getByLabel('Password').fill('password123')
  await tv.getByRole('button', { name: 'Create account' }).click()
  await tv.waitForURL('**/host/new')
  await tv.getByRole('tab', { name: /Parlor games/ }).click()
  await expect(tv.getByText('Doodle Relay')).toBeVisible()
  await expect(tv.getByText('Flock Together')).toBeVisible()
  return tv
}

export async function joinAs(browser: Browser, code: string, name: string) {
  const page = await (await browser.newContext(phone)).newPage()
  page.on('dialog', (d) => d.accept())
  await page.goto(`/join/${code}`)
  await page.getByLabel('Your name').fill(name)
  await page.getByRole('button', { name: 'Take my seat' }).click()
  await page.waitForURL(`**/play/${code}`)
  await expect(page.getByText(`You're in, ${name}.`)).toBeVisible()
  return page
}
