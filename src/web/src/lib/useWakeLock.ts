import { useEffect } from 'react'

/**
 * Keeps the screen from going to sleep while `on`. A phone that locks itself drops its connection, and the round then
 * waits for somebody who's sitting right there (#188). The browser lets go of the lock whenever the page is hidden, so
 * it's asked for again when the page comes back. Browsers without it just sleep as they always do.
 */
export function useWakeLock(on: boolean) {
  useEffect(() => {
    if (!on || !('wakeLock' in navigator)) return
    let lock: WakeLockSentinel | undefined
    let over = false
    const request = () =>
      navigator.wakeLock.request('screen').then(
        (l) => (over ? void l.release() : (lock = l)),
        () => {}, // the battery is low, or the page is hidden
      )
    void request()
    const onVisible = () => document.visibilityState === 'visible' && void request()
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      over = true
      document.removeEventListener('visibilitychange', onVisible)
      void lock?.release()
    }
  }, [on])
}
