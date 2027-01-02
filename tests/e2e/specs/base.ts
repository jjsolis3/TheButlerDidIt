import { test as plain } from '@playwright/test'

// Everything a spec needs from Playwright, with its own `test` in place of Playwright's: import from here.
export * from '@playwright/test'

/**
 * A test opens a window for the TV and one for each guest, and Playwright only closes the ones it opened itself. The rest
 * would play on until the whole run is over, and take more memory with every test. So they're closed after each one.
 */
export const test = plain.extend<{ tidy: void }>({
  tidy: [
    async ({ browser }, use) => {
      await use()
      await Promise.all(browser.contexts().map((c) => c.close()))
    },
    { auto: true },
  ],
})
