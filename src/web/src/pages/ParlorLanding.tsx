import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { buttonClass } from '../components/buttonClass'
import { ErrorText, Eyebrow, inputClass, Shell } from '../components/ui'
import { api } from '../lib/api'
import { PARLOR_PALETTE, usePalette } from '../lib/theme'
import type { ParlorGameSummary } from '../lib/types'
import { useMe } from '../lib/useMe'

const STEPS = [
  {
    icon: '📺',
    title: 'Everyone joins once',
    body: 'Put one screen where everybody can see it. They join on their own phone with the party code: no app to install, no account needed. Latecomers are welcome.',
  },
  {
    icon: '🎲',
    title: 'Pick a game',
    body: "Or let everybody vote, or have a programme made for the time you have. The TV says how a game goes the first time, and waits until everyone has read it.",
  },
  {
    icon: '🏆',
    title: 'Play on',
    body: 'The scores add up all evening, and everybody goes home with a title of their own. If the same people come back, so do their points and their records.',
  },
]

/** How many people a game can begin with: where the app plays for empty chairs, one will do. */
const fewest = (g: ParlorGameSummary) => (g.hasBots ? 1 : g.minPlayers)

/**
 * The parlor games' front door (/parlor, #194): what an evening is like, and every game with its rules, for anyone to read
 * before signing in. It's also their how-to-play sheet: there are too many of them for one page of text that fits all.
 */
export default function ParlorLanding() {
  usePalette(PARLOR_PALETTE)
  const { me } = useMe()
  const signedOut = me === null
  const [games, setGames] = useState<ParlorGameSummary[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [players, setPlayers] = useState<number | null>(null)

  useEffect(() => {
    api.parlorGames().then(setGames, (e: Error) => setError(e.message))
  }, [])

  const mostPlayers = Math.max(0, ...(games ?? []).map((g) => g.maxPlayers))
  const fits = (games ?? []).filter((g) => players === null || (fewest(g) <= players && players <= g.maxPlayers))
  const host = '/host/new?game=parlor'

  return (
    <Shell wide>
      <section className="py-10 text-center sm:py-16">
        <Eyebrow>One more round?</Eyebrow>
        <h1 className="font-display mt-4 text-5xl leading-none text-ink sm:text-7xl">
          Parlor <span className="text-accent italic">Games</span>
        </h1>
        <p className="mx-auto mt-5 max-w-xl text-lg text-muted">
          Quick games for the whole room: draw, bluff, guess, and make each other laugh. Everyone plays on their own phone, around one TV or over a
          video call.
        </p>
        <div className="mt-8 flex flex-col items-center justify-center gap-3 sm:flex-row">
          <Link to="/join" className={buttonClass('primary', 'w-full px-8 text-base sm:w-auto')}>
            I have a party code
          </Link>
          <Link to={signedOut ? `/login?next=${encodeURIComponent(host)}` : host} className={buttonClass('ghost', 'w-full px-8 text-base sm:w-auto')}>
            {signedOut ? 'Sign in to host' : 'Host an evening'}
          </Link>
        </div>
      </section>

      <section aria-labelledby="how-it-works" className="mb-12">
        <h2 id="how-it-works" className="font-display mb-4 text-2xl">
          How it works
        </h2>
        <ol className="grid gap-3 sm:grid-cols-3">
          {STEPS.map((step, i) => (
            <li key={step.title} className="rounded-xl border border-line bg-surface p-5">
              <p className="text-3xl" aria-hidden="true">
                {step.icon}
              </p>
              <h3 className="font-display mt-2 text-xl">
                <span className="text-accent">{i + 1}.</span> {step.title}
              </h3>
              <p className="mt-2 text-sm text-muted">{step.body}</p>
            </li>
          ))}
        </ol>
      </section>

      <section aria-labelledby="games" className="space-y-3">
        <h2 id="games" className="font-display text-2xl">
          {games ? `All ${games.length} games` : 'The games'}
        </h2>
        <p className="max-w-2xl text-sm text-muted">
          They all come with every evening. Prompts are written for 🧸 Family or for 🍷 Adults, whichever you pick when you host, and you can write a deck of
          your own.
        </p>
        <label className="block space-y-1 text-sm sm:max-w-60">
          <span className="block text-muted">How many of you?</span>
          <select className={`${inputClass} py-2`} value={players ?? ''} onChange={(e) => setPlayers(e.target.value ? Number(e.target.value) : null)}>
            <option value="">Any number</option>
            {Array.from({ length: mostPlayers }, (_, i) => i + 1).map((n) => (
              <option key={n} value={n}>
                {n} {n === 1 ? 'player' : 'players'}
              </option>
            ))}
          </select>
        </label>

        <ErrorText>{error}</ErrorText>
        {!games && !error && <p className="text-muted">Loading the games…</p>}
        {/* items-start: opening one card's rules shouldn't stretch its neighbours. */}
        <div className="grid items-start gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {fits.map((g) => (
            <article key={g.id} aria-label={g.title} className="rounded-xl border border-line bg-surface p-5">
              <h3 className="font-display text-2xl">
                <span aria-hidden="true">{g.icon}</span> {g.title}
              </h3>
              <p className="mt-2 text-sm text-ink/90">{g.summary}</p>
              <p className="mt-3 flex flex-wrap gap-1 text-xs text-muted">
                <span className="rounded-full border border-line px-2 py-1">
                  👥 {fewest(g)} to {g.maxPlayers} players
                </span>
                {g.hasBots && <span className="rounded-full border border-line px-2 py-1">🤖 Bots for empty chairs</span>}
                {g.hasNights && <span className="rounded-full border border-line px-2 py-1">🌙 For a whole night, if you like</span>}
                {g.adultsOnly && <span className="rounded-full border border-line px-2 py-1">🍷 Adults only</span>}
              </p>
              <details className="group mt-3">
                <summary className="flex min-h-11 cursor-pointer items-center gap-1 text-sm font-semibold text-accent">
                  How it goes
                  <span aria-hidden="true" className="transition group-open:rotate-180">
                    ▾
                  </span>
                </summary>
                <p className="text-sm">🎯 {g.aim}</p>
                <ol className="mt-2 list-decimal space-y-2 pl-5 text-sm text-muted">
                  {g.steps.map((step) => (
                    <li key={step}>{step}</li>
                  ))}
                </ol>
              </details>
            </article>
          ))}
        </div>
      </section>

      <p className="mt-12 text-center text-sm text-muted">
        In the mood for a whole evening's story? Try a{' '}
        <Link to="/mystery" className="text-accent underline">
          murder mystery
        </Link>{' '}
        or an{' '}
        <Link to="/escape" className="text-accent underline">
          escape room
        </Link>
        .
      </p>
    </Shell>
  )
}
