import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { useNavigate, useParams } from 'react-router'
import { Button, Card, ErrorText, Field, Heading, inputClass, Shell } from '../components/ui'
import { api, ApiError } from '../lib/api'
import { seats, watching } from '../lib/seats'
import type { BackResponse, PartyInfo, SeatResponse } from '../lib/types'

/** How often a phone asks whether the host has answered yet. */
const ASK_AGAIN = 2500

export default function Join() {
  const params = useParams()
  const navigate = useNavigate()
  const [code, setCode] = useState(params.code?.toUpperCase() ?? '')
  const [name, setName] = useState('')
  // The last lookup, remembering which code it was for. A stale or half-typed code
  // simply doesn't match, so nothing old is shown and nothing needs resetting.
  const [lookup, setLookup] = useState<{ code: string; party: PartyInfo | null; away: string[] } | null>(null)
  const [error, setError] = useState<string | null>(null)
  const clean = code.replace(/[^A-Za-z0-9]/g, '')
  const party = lookup?.code === clean ? lookup.party : null
  const notFound = lookup?.code === clean && !lookup.party
  const [busy, setBusy] = useState(false)
  // Somebody with this name is at the party already (#188): is that who's holding this phone?
  const [taken, setTaken] = useState<string | null>(null)
  const [waiting, setWaiting] = useState<BackResponse | null>(null)

  // Already seated at this party on this device? Go straight back in.
  useEffect(() => {
    if (params.code && seats.mine(params.code)) navigate(`/play/${params.code.toUpperCase()}`, { replace: true })
  }, [params.code, navigate])

  useEffect(() => {
    if (clean.length !== 6) return
    // If the code changes before the answer arrives, ignore the old answer.
    let cancelled = false
    api.party(clean).then(
      async (p) => {
        // A phone that lost its seat starts here, so whoever is missing right now is offered by name.
        const away = p.status === 'finished' ? [] : await api.away(clean).catch(() => [])
        if (!cancelled) setLookup({ code: clean, party: p, away: away.map((a) => a.name) })
      },
      () => !cancelled && setLookup({ code: clean, party: null, away: [] }),
    )
    return () => {
      cancelled = true
    }
  }, [clean])

  // Watching instead (#112): no seat, just the TV on this phone. Also the way in once the game has started.
  const started = party !== null && !party.canJoin
  const canWatch = party !== null && party.allowSpectators && party.status !== 'finished'
  const run = async (action: () => Promise<void>) => {
    setBusy(true)
    setError(null)
    try {
      await action()
    } catch (err) {
      if (err instanceof ApiError && err.reason === 'nameTaken') setTaken(name.trim())
      else setError((err as Error).message)
      setBusy(false)
    }
  }
  const watch = () =>
    run(async () => {
      if (!party) return
      const w = await api.watch(party.code, name.trim())
      watching.set(party.code, { watcherId: w.watcherId, token: w.token, name: name.trim() })
      navigate(`/watch/${party.code}`)
    })

  const sitDown = useCallback(
    (seat: SeatResponse, as: string) => {
      seats.setMine(seat.code, { seatId: seat.seatId, token: seat.token, name: as })
      navigate(`/play/${seat.code}`)
    },
    [navigate],
  )
  const join = () =>
    run(async () => {
      if (party) sitDown(await api.join(party.code, name), name)
    })
  /** "That's me." Straight back in, or the host is asked first. */
  const back = (as: string) =>
    run(async () => {
      if (!party) return
      const seat = await api.back(party.code, as)
      if (seat.in) return sitDown(seat, seat.name)
      setWaiting(seat)
      setBusy(false)
    })

  useEffect(() => {
    if (!waiting) return
    const id = setInterval(() => {
      api.backState(waiting).then(
        ({ state }) => {
          if (state === 'in') sitDown(waiting, waiting.name)
          else if (state === 'refused') {
            setWaiting(null)
            setTaken(null)
            setError(`The host didn't let you back in as ${waiting.name}. Ask them, or join with another name.`)
          }
        },
        () => {}, // ask again in a moment
      )
    }, ASK_AGAIN)
    return () => clearInterval(id)
  }, [waiting, sitDown])

  if (waiting)
    return (
      <Shell>
        <Heading className="mt-8 mb-6">Just a moment, {waiting.name}</Heading>
        <Card>
          <div className="space-y-4" role="status" data-testid="asking-the-host">
            <p className="text-lg">We're asking the host to let you back in. It's on their screen now: give them a wave.</p>
            <p className="text-sm text-muted">Keep this page open. You'll have your seat back, with everything you had.</p>
            <Button variant="ghost" onClick={() => setWaiting(null)}>
              Back
            </Button>
          </div>
        </Card>
      </Shell>
    )
  if (taken)
    return (
      <Shell>
        <Heading className="mt-8 mb-6">Welcome back?</Heading>
        <Card>
          <div className="space-y-4" data-testid="is-that-you">
            <p className="text-lg">
              <strong>{taken}</strong> is already at this party. Is that you?
            </p>
            <Button className="w-full text-base" disabled={busy} onClick={() => back(taken)}>
              Yes, that's me: my seat back, please
            </Button>
            <Button
              className="w-full text-base"
              variant="ghost"
              disabled={busy}
              onClick={() => {
                setTaken(null)
                setError(null)
              }}
            >
              No, I'm somebody else
            </Button>
            <p className="text-sm text-muted">Somebody else with the same name? Add an initial, so everyone knows who's who.</p>
            <ErrorText>{error}</ErrorText>
          </div>
        </Card>
      </Shell>
    )

  const away = lookup?.code === clean ? lookup.away : []
  return (
    <Shell>
      <Heading className="mt-8 mb-6">Join the party</Heading>
      <Card>
        <form
          onSubmit={(e: FormEvent) => {
            e.preventDefault()
            if (!party || !name.trim()) return
            if (!started) void join()
            else if (canWatch) void watch() // once it has started, Enter watches
          }}
          className="space-y-4"
        >
          <Field label="Party code" hint="It's on the host's screen.">
            <input
              className={`${inputClass} font-mono text-2xl tracking-[0.4em] uppercase`}
              value={code}
              onChange={(e) => {
                setCode(e.target.value.toUpperCase())
                setError(null)
              }}
              maxLength={8}
              autoCapitalize="characters"
              autoComplete="off"
              inputMode="text"
              required
            />
          </Field>
          {party && (
            <div className="rounded-lg border border-accent/40 bg-accent/5 p-3">
              <p className="font-display text-lg">{party.title}</p>
              <p className="text-sm text-muted">
                {started
                  ? party.status === 'finished'
                    ? 'This party has finished.'
                    : 'This party has started: you can still watch.'
                  : party.status !== 'lobby'
                    ? party.kind === 'mystery'
                      ? "The evening has begun, but there's still a character for you. Come in!"
                      : "It's already going. Come in: you'll play from the next round."
                    : `${party.playerCount} of ${party.maxPlayers} guests have arrived.`}
              </p>
            </div>
          )}
          {away.length > 0 && (
            <div role="group" aria-label="Were you already playing?" className="rounded-lg border border-line p-3">
              <p className="text-sm">
                <strong>Were you already playing?</strong> Tap your name, and you have your seat back.
              </p>
              <div className="mt-2 flex flex-wrap gap-2">
                {away.map((n) => (
                  <button key={n} type="button" className="min-h-11 rounded-full border border-line bg-bg px-4 text-sm hover:border-accent" onClick={() => setTaken(n)}>
                    📵 {n}
                  </button>
                ))}
              </div>
            </div>
          )}
          <Field label="Your name" hint={!party || party.kind === 'mystery' ? "Your real name. You'll get a character next." : 'What everyone calls you.'}>
            <input className={inputClass} value={name} onChange={(e) => setName(e.target.value)} maxLength={30} required autoComplete="given-name" />
          </Field>
          <ErrorText>{error ?? (notFound ? 'No party found with that code.' : null)}</ErrorText>
          {!started && (
            <Button type="submit" disabled={!party || !name.trim() || busy} className="w-full text-base">
              Take my seat
            </Button>
          )}
          {canWatch && (
            <Button type="button" variant={started ? 'primary' : 'ghost'} disabled={!name.trim() || busy} onClick={watch} className="w-full text-base">
              👀 {started ? 'Watch the party' : 'Just watch (no seat)'}
            </Button>
          )}
          {started && party.status !== 'finished' && (
            <Button type="button" variant="ghost" disabled={!name.trim() || busy} onClick={() => back(name)} className="w-full text-base">
              I was playing: my seat back, please
            </Button>
          )}
        </form>
      </Card>
    </Shell>
  )
}
