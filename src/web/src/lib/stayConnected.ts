import { HubConnectionState, type HubConnection } from '@microsoft/signalr'

/** How long the server gets to answer when we ask whether the line still works. */
const PATIENCE = 4000

interface Options {
  /** Asks for everything again, after every connection: the server doesn't remember the last one. */
  subscribe: () => Promise<void>
  onStatus: (status: 'connected' | 'reconnecting') => void
  /** The server said no, and trying again won't change that. */
  onRefused: (reason: unknown | 'signedOut') => void
}

/**
 * Keeps a connection up for as long as the page is open (#188).
 *
 * SignalR can reconnect by itself, but it knows nothing about people picking up their phones. A phone that was asleep comes
 * back with a line that looks fine and is dead, or in the middle of a long wait before the next try. Both are noticed
 * here the moment the page is looked at again, or the network is back.
 */
export function stayConnected(conn: HubConnection, { subscribe, onStatus, onRefused }: Options): { stop: () => void } {
  let over = false
  let tries = 0
  let startedAt = 0
  let next: ReturnType<typeof setTimeout> | undefined

  const stop = () => {
    over = true
    clearTimeout(next)
    document.removeEventListener('visibilitychange', onVisible)
    window.removeEventListener('pageshow', hurry)
    window.removeEventListener('online', hurry)
    void conn.stop()
  }

  const refuse = (reason: unknown) => {
    onRefused(reason)
    stop()
  }

  // Half a second, one, two, four, and then every eight: a party's Wi-Fi is usually back in a moment.
  const wait = () => Math.min(8000, 500 * 2 ** tries++)

  /** If the server says no, that's the end of it. */
  const ask = async (): Promise<void> => {
    try {
      await subscribe()
      tries = 0
      if (!over) onStatus('connected')
    } catch (err) {
      // If the line went down in the middle of it, that isn't the server's answer: onclose has started again.
      if (over || conn.state !== HubConnectionState.Connected) return
      if (String(err).includes('HubException')) return refuse(err)
      // Something went wrong over there. That can pass, so hang up in a while, which tries again.
      next = setTimeout(() => void conn.stop(), wait())
    }
  }

  const connect = async () => {
    clearTimeout(next)
    if (over || conn.state !== HubConnectionState.Disconnected) return
    startedAt = Date.now()
    try {
      await conn.start()
    } catch (err) {
      if (over) return
      if (String(err).includes('401')) return refuse('signedOut')
      onStatus('reconnecting')
      next = setTimeout(() => void connect(), wait())
      return
    }
    if (!over) await ask()
  }

  /** Somebody is looking at the page, or the network is back: find out now whether the line works. */
  function hurry() {
    if (over) return
    tries = 0
    if (conn.state === HubConnectionState.Connected) {
      const late = setTimeout(() => void conn.stop(), PATIENCE)
      void ask().finally(() => clearTimeout(late))
    } else if (conn.state === HubConnectionState.Disconnected) void connect()
    // A try from before the phone went to sleep may be waiting for an answer that will never come.
    else if (Date.now() - startedAt > PATIENCE) void conn.stop()
  }
  function onVisible() {
    if (document.visibilityState === 'visible') hurry()
  }

  conn.onclose(() => {
    if (over) return
    onStatus('reconnecting')
    void connect()
  })
  document.addEventListener('visibilitychange', onVisible)
  window.addEventListener('pageshow', hurry)
  window.addEventListener('online', hurry)
  void connect()
  return { stop }
}
