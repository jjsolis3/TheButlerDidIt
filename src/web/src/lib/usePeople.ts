import { useEffect, useState } from 'react'
import { api } from './api'
import type { PersonView } from './types'

/** Somebody at the party, with how long their phone has been away by now. */
export type Person = PersonView & { awayFor: number }

/**
 * A phone that's away for less than this is being picked up again, or reloading. Only after it is somebody worth asking
 * the host about: everyone else is waiting for them.
 */
export const AWAY_SECONDS = 12

/**
 * For the host's page: who's at the party, and whose phone is away (#188). Call `refresh` whenever the server says
 * somebody came or went (`onPeople` of useParty), which it also does after every reconnect.
 */
export function usePeople(code: string, isHost: boolean): { people: Person[]; refresh: () => void } {
  const [asked, setAsked] = useState(0)
  const [list, setList] = useState<{ people: PersonView[]; at: number }>({ people: [], at: 0 })
  const [now, setNow] = useState(0)

  useEffect(() => {
    if (!isHost || asked === 0) return
    let cancelled = false
    api.people(code).then(
      (people) => {
        if (cancelled) return
        setList({ people, at: Date.now() })
        setNow(Date.now())
      },
      () => {}, // the next signal, or the next reconnect, asks again
    )
    return () => {
      cancelled = true
    }
  }, [code, isHost, asked])

  // Only while somebody is away does time make a difference.
  const counting = list.people.some((p) => p.awaySeconds !== null)
  useEffect(() => {
    if (!counting) return
    const id = setInterval(() => setNow(Date.now()), 3000)
    return () => clearInterval(id)
  }, [counting])

  const [refresh] = useState(() => () => setAsked((n) => n + 1))
  const since = Math.max(0, now - list.at) / 1000
  return { people: list.people.map((p) => ({ ...p, awayFor: p.awaySeconds === null ? 0 : p.awaySeconds + since })), refresh }
}
