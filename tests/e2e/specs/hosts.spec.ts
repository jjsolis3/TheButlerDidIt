import { expect, test } from './base'

// Runs after ai.spec.ts, whose admin (admin@e2e.test) is the first account in this run's database.
// This server has no email set up, so a forgetful host gets a reset link from the admin, and a new
// host gets an invite link the same way.

test('a host who forgot their password gets back in with a link from the admin', async ({ browser }) => {
  // ---- A host signs up, then forgets their password.
  const host = await (await browser.newContext()).newPage()
  await host.goto('/login')
  await host.getByRole('button', { name: 'Create an account' }).click()
  await host.getByLabel('Your name').fill('Forgetful Fred')
  await host.getByLabel('Email').fill('fred@e2e.test')
  await host.getByLabel('Password').fill('password123')
  await host.getByRole('button', { name: 'Create account' }).click()
  await host.waitForURL('**/host/new')
  await host.context().clearCookies()

  await host.goto('/login')
  await expect(host.getByText('Forgot your password? Ask the admin for a reset link.')).toBeVisible()

  // ---- The admin makes a one-time link on the Hosts page.
  const admin = await (await browser.newContext({ viewport: { width: 1280, height: 900 } })).newPage()
  await admin.goto('/login')
  await admin.getByLabel('Email').fill('admin@e2e.test')
  await admin.getByLabel('Password').fill('password123')
  await admin.getByRole('button', { name: 'Sign in' }).click()
  await admin.waitForURL('**/host/new')
  await admin.goto('/admin/hosts')
  const fred = admin.locator('div.rounded-xl', { hasText: 'fred@e2e.test' })
  await fred.getByRole('button', { name: 'Make a reset link' }).click()
  const link = await admin.getByLabel('Reset link for Forgetful Fred').inputValue()
  await admin.screenshot({ path: 'screenshots/40-admin-hosts.png', fullPage: true })

  // ---- Fred opens it, chooses a new password and is signed straight in.
  await host.goto(link)
  await expect(host.getByRole('heading', { name: 'Choose a new password' })).toBeVisible()
  await host.getByLabel('New password').fill('remembered-now1')
  await host.getByRole('button', { name: 'Save and sign in' }).click()
  await host.waitForURL('**/host/new')
  await expect(host.getByRole('heading', { name: 'Set the scene' })).toBeVisible()

  // The link only works once.
  await host.goto(link)
  await host.getByLabel('New password').fill('another-try1')
  await host.getByRole('button', { name: 'Save and sign in' }).click()
  await expect(host.getByText(/invalid or has expired/)).toBeVisible()
})

test('a new host signs up with a one-time invite link from the admin', async ({ browser }) => {
  // ---- The admin makes an invite that only Ivy's address can use.
  const admin = await (await browser.newContext({ viewport: { width: 1280, height: 900 } })).newPage()
  await admin.goto('/login')
  await admin.getByLabel('Email').fill('admin@e2e.test')
  await admin.getByLabel('Password').fill('password123')
  await admin.getByRole('button', { name: 'Sign in' }).click()
  await admin.waitForURL('**/host/new')
  await admin.goto('/admin/signups')
  await admin.getByLabel("Who's it for?").fill('Ivy, my cousin')
  await admin.getByLabel('Their email (optional)').fill('ivy@e2e.test')
  await admin.getByRole('radio', { name: /Free for good/ }).check() // family: no trial clock
  await admin.getByRole('button', { name: 'Make an invite link' }).click()
  const link = await admin.getByLabel('New invite link').inputValue()
  expect(link).toMatch(/\/login\?invite=[\w-]{43}$/)
  await expect(admin.getByText('Ivy, my cousin · ivy@e2e.test')).toBeVisible()
  await expect(admin.getByText('free for good: All games')).toBeVisible()
  await admin.screenshot({ path: 'screenshots/41-admin-invites.png', fullPage: true })

  // ---- Ivy opens it: the sign-up form, with her address filled in and fixed.
  const ivy = await (await browser.newContext()).newPage()
  await ivy.goto(link)
  await expect(ivy.getByRole('heading', { name: 'Create a host account' })).toBeVisible()
  await expect(ivy.getByText('Admin Agatha invited you to host on The Butler Did It.')).toBeVisible()
  await expect(ivy.getByText('🎁 Free for good: all games.')).toBeVisible()
  await expect(ivy.getByLabel('Email')).toHaveValue('ivy@e2e.test')
  await expect(ivy.getByLabel('Email')).not.toBeEditable()
  await ivy.getByLabel('Your name').fill('Invited Ivy')
  await ivy.getByLabel('Password').fill('password123')
  await ivy.screenshot({ path: 'screenshots/42-invited-sign-up.png', fullPage: true })
  await ivy.getByRole('button', { name: 'Create account' }).click()
  await ivy.waitForURL('**/host/new')
  await expect(ivy.getByText(/Free trial:/)).toHaveCount(0) // the invite gave free access instead
  await ivy.goto('/account')
  await expect(ivy.getByText('Free access', { exact: true })).toBeVisible()

  // ---- The link is used up: anyone opening it again is told so, and sent to sign in.
  const stranger = await (await browser.newContext()).newPage()
  await stranger.goto(link)
  await expect(stranger.getByText('This invite has already been used. If it was you, sign in instead.')).toBeVisible()
  await expect(stranger.getByRole('heading', { name: 'Welcome back, host' })).toBeVisible()

  // ---- The admin sees who used it.
  await admin.reload()
  await expect(admin.getByText(/Used by Invited Ivy/)).toBeVisible()
})

test('a new host starts on a free trial, and the admin can give them free access, to all the games or to some', async ({ browser }) => {
  // ---- A new host: the host page says how long the trial has left.
  const host = await (await browser.newContext()).newPage()
  const email = `trial-${Date.now()}@e2e.test`
  await host.goto('/login')
  await host.getByRole('button', { name: 'Create an account' }).click()
  await host.getByLabel('Your name').fill('Trial Tess')
  await host.getByLabel('Email').fill(email)
  await host.getByLabel('Password').fill('password123')
  await host.getByRole('button', { name: 'Create account' }).click()
  await host.waitForURL('**/host/new')
  await expect(host.getByText('🎟️ Free trial: 14 days left, with every game included.')).toBeVisible()

  // ---- The admin sees the trial on the Hosts page and gives free access.
  const admin = await (await browser.newContext({ viewport: { width: 1280, height: 900 } })).newPage()
  await admin.goto('/login')
  await admin.getByLabel('Email').fill('admin@e2e.test')
  await admin.getByLabel('Password').fill('password123')
  await admin.getByRole('button', { name: 'Sign in' }).click()
  await admin.waitForURL('**/host/new')
  await admin.goto('/admin/hosts')
  const tess = admin.locator('div.rounded-xl', { hasText: email })
  await expect(tess.getByText('Free trial', { exact: true })).toBeVisible()
  await expect(tess.getByText('Can host: All games')).toBeVisible()
  await tess.getByRole('button', { name: 'Give free access' }).click()
  await tess.getByRole('button', { name: 'Save' }).click()
  await expect(tess.getByText('Free access', { exact: true })).toBeVisible()
  await expect(tess.getByRole('button', { name: 'Remove free access' })).toBeVisible()
  await admin.screenshot({ path: 'screenshots/43-admin-free-access.png', fullPage: true })

  // ---- The host's account page shows it.
  await host.goto('/account')
  await expect(host.getByText('Free access', { exact: true })).toBeVisible()
  await host.screenshot({ path: 'screenshots/44-account-free-access.png', fullPage: true })

  // ---- Parlor games only (#189): the others are locked, and a new party starts at what they do have.
  await tess.getByRole('button', { name: 'Change their games' }).click()
  await tess.getByRole('checkbox', { name: /Murder mysteries/ }).uncheck()
  await tess.getByRole('checkbox', { name: /Escape rooms/ }).uncheck()
  await admin.screenshot({ path: 'screenshots/43-admin-some-games.png', fullPage: true })
  await tess.getByRole('button', { name: 'Save' }).click()
  await expect(tess.getByText('Can host: Parlor games')).toBeVisible()
  await host.goto('/host/new')
  await expect(host.getByRole('tab', { name: /Parlor games/ })).toHaveAttribute('aria-selected', 'true')
  await expect(host.getByRole('tab', { name: /Murder mystery 🔒/ })).toBeVisible()
  await host.getByRole('tab', { name: /Escape room/ }).click()
  await expect(host.getByText("🔒 Escape rooms aren't in your plan.")).toBeVisible()
  await host.screenshot({ path: 'screenshots/44-host-some-games.png' })

  // ---- An invite can say so from the start, for a free trial too (#194). On a phone, where the admin often is.
  await admin.setViewportSize({ width: 390, height: 844 })
  await admin.goto('/admin/signups')
  await admin.getByLabel("Who's it for?").fill('Parlor Pat')
  const which = admin.getByRole('group', { name: 'Which games can they host?' })
  for (const game of [/Murder mysteries/, /Escape rooms/, /Parlor games/]) await which.getByRole('checkbox', { name: game }).uncheck()
  await expect(admin.getByRole('button', { name: 'Make an invite link' })).toBeDisabled() // a host of nothing
  await which.getByRole('checkbox', { name: /Murder mysteries/ }).check()
  await which.getByRole('checkbox', { name: /Parlor games/ }).check()
  await expect(admin.getByRole('radio', { name: /A free trial/ })).toBeChecked()
  await admin.screenshot({ path: 'screenshots/41-admin-invite-some-games.png', fullPage: true })
  await admin.getByRole('button', { name: 'Make an invite link' }).click()
  await expect(admin.getByText('free trial: Murder mysteries and Parlor games')).toBeVisible()

  const pat = await (await browser.newContext()).newPage()
  await pat.goto(await admin.getByLabel('New invite link').inputValue())
  await expect(pat.getByText('🎟️ Free to try: murder mysteries and parlor games.')).toBeVisible()
  await pat.getByLabel('Your name').fill('Parlor Pat')
  await pat.getByLabel('Email').fill(`pat-${Date.now()}@e2e.test`)
  await pat.getByLabel('Password').fill('password123')
  await pat.getByRole('button', { name: 'Create account' }).click()
  await pat.waitForURL('**/host/new')
  await expect(pat.getByText('🎟️ Free trial: 14 days left, with murder mysteries and parlor games.')).toBeVisible()
  await pat.getByRole('tab', { name: /Escape room 🔒/ }).click()
  await expect(pat.getByText(/The site's admin gave you a free trial of murder mysteries and parlor games/)).toBeVisible()
  await pat.screenshot({ path: 'screenshots/44-trial-of-some-games.png' })
})
