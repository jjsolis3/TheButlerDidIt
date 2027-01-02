import { useEffect, useMemo, useState } from 'react'
import type { Atmosphere } from '../lib/sound'
import { narrator } from '../lib/speech'
import type { CastMember, StageView } from '../lib/types'
import { useMediaQuery } from '../lib/useMediaQuery'
import { CloseTable } from './CloseTable'
import { CuePlayer } from './CuePlayer'
import { GoalCard } from './Goal'
import { Portrait } from './Portrait'

/** How long the drums roll before the name: matches .reveal-after-drums in index.css and the sound in lib/sound.ts. */
const DRUMS = 1400
/** Between one suspect crossed off and the next. */
const STRIKE = 1500

interface RevealProps {
  stage: StageView
  muted: boolean
  begun: boolean
  tv: boolean
  sounds: Atmosphere
}

/**
 * The reveal on the big screen (#184), built for suspense: one accusation at a time, then the innocent crossed off until
 * two suspects are left, then the killer, how it was done, and how close everybody was. The server says which stage it's
 * at and never sends what's still to come; the host steps through it.
 */
export function RevealView({ stage, muted, begun, tv, sounds }: RevealProps) {
  const r = stage.reveal!
  const murderer = stage.cast.find((c) => c.characterId === r.murdererId)
  const latest = r.guesses[r.guesses.length - 1]

  // What the narrator says at this step, and how long after it appears: never over the drums.
  const line = useMemo((): { text: string; after: number } | null => {
    if (r.stage === 'accusation' && latest?.suspectName) return { text: `${latest.playerName} accuses ${latest.suspectName}.`, after: DRUMS }
    if (r.stage === 'suspects') {
      const left = stage.cast.filter((c) => !r.crossedOff.includes(c.characterId)).map((c) => c.name)
      return { text: `${left.join(', or ')}?`, after: (r.crossedOff.length + 0.5) * STRIKE }
    }
    if (r.stage === 'killer' && r.murdererName) return { text: `The murderer was ${r.murdererName}.`, after: 900 }
    if (r.stage === 'explanation') return { text: r.explanation[r.explanation.length - 1], after: 0 }
    return null
  }, [r, latest, stage.cast])
  // Depends on the words, not on the view: a verdict arriving from the Inspector sends a new view, and mustn't start the line again.
  const text = line?.text
  const after = line?.after ?? 0
  useEffect(() => {
    if (!text || !begun || muted) return
    const id = setTimeout(() => void narrator.speak(text), after)
    return () => {
      clearTimeout(id)
      narrator.stop()
    }
  }, [text, after, begun, muted])

  useEffect(() => {
    if (r.stage === 'accusation') sounds.sting('drumroll')
    if (r.stage === 'killer') sounds.sting('unmasked')
  }, [r.stage, r.step, sounds])

  switch (r.stage) {
    case 'accusation':
      return <Accusation key={r.step} stage={stage} />
    case 'suspects':
      return <Suspects stage={stage} sounds={sounds} />
    case 'killer':
    case 'explanation':
      return <Unmasked stage={stage} murderer={murderer} tv={tv} />
    case 'howClose':
      return <HowClose stage={stage} muted={muted} begun={begun} tv={tv} />
  }
}

/** One guest's accusation. The name lands after the drums; the ones before it stay in a row underneath. */
function Accusation({ stage }: { stage: StageView }) {
  const r = stage.reveal!
  const g = r.guesses[r.guesses.length - 1]
  const suspect = stage.cast.find((c) => c.characterId === g.suspectId)
  const accuser = stage.cast.find((c) => c.name === g.characterName)
  return (
    <section className="space-y-8 py-4 text-center">
      <p className="text-xs tracking-[0.3em] text-accent uppercase">
        The accusations · {r.step + 1} of {stage.players.filter((p) => p.hasAccused).length}
      </p>
      <h1 className="font-display text-4xl">
        {g.playerName}
        {accuser && <span className="text-muted"> as {accuser.name}</span>} accuses…
      </h1>
      <div className="reveal-pop reveal-after-drums flex flex-col items-center gap-4">
        {suspect && <Portrait id={suspect.characterId} name={suspect.name} src={suspect.portrait} size={150} />}
        <p className="font-display text-5xl text-accent">{g.suspectName}</p>
        <p className="text-lg text-muted">
          {g.motive}. {g.method}.
        </p>
      </div>
      {r.guesses.length > 1 && (
        <ul className="flex flex-wrap justify-center gap-2 text-sm text-muted">
          {r.guesses.slice(0, -1).map((x) => (
            <li key={x.playerName} className="rounded-full border border-line px-3 py-1">
              {x.playerName} → <span className="text-ink">{x.suspectName}</span>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

/** Everybody at the party, and a pen that crosses off the innocent one by one until two are left. */
function Suspects({ stage, sounds }: { stage: StageView; sounds: Atmosphere }) {
  const r = stage.reveal!
  // Somebody who asked their device for less motion gets the result straight away.
  const still = useMediaQuery('(prefers-reduced-motion: reduce)')
  const total = r.crossedOff.length
  const [struck, setStruck] = useState(0)
  const crossed = still ? total : struck
  useEffect(() => {
    if (still || struck >= total) return
    const id = setTimeout(() => {
      setStruck((n) => n + 1)
      sounds.sting('strike')
    }, STRIKE)
    return () => clearTimeout(id)
  }, [still, struck, total, sounds])

  const out = r.crossedOff.slice(0, crossed)
  const left = stage.cast.length - crossed
  // Two even rows when there are too many for one, rather than one suspect alone on the second.
  const perRow = stage.cast.length > 6 ? Math.ceil(stage.cast.length / 2) : stage.cast.length
  return (
    <section className="space-y-6 py-4 text-center">
      <h1 className="font-display text-4xl sm:text-5xl">{crossed < total ? 'It wasn’t…' : left === 2 ? 'It was one of these two' : 'It was one of these'}</h1>
      <ul className="mx-auto flex flex-wrap justify-center gap-5" style={{ maxWidth: `${perRow * 10.25}rem` }}>
        {stage.cast.map((c) => {
          const innocent = out.includes(c.characterId)
          const finalist = crossed === total && !innocent
          return (
            <li
              key={c.characterId}
              data-crossed={innocent}
              className={`w-36 rounded-xl border p-3 transition ${finalist ? 'candle border-accent bg-accent/10' : 'border-line bg-surface'} ${innocent ? 'opacity-50' : ''}`}
            >
              <div className="relative mx-auto w-fit">
                <Portrait id={c.characterId} name={c.name} src={c.portrait} size={92} dim={innocent} />
                {innocent && (
                  <svg viewBox="0 0 80 100" className="absolute inset-0 h-full w-full text-red-400" aria-hidden>
                    <path d="M8 10 L72 90 M72 10 L8 90" pathLength={1} className="draw-line" style={{ animationDuration: '0.4s' }} stroke="currentColor" strokeWidth={6} strokeLinecap="round" fill="none" />
                  </svg>
                )}
              </div>
              <p className={`font-display mt-2 leading-tight ${innocent ? 'line-through' : ''}`}>{c.name}</p>
              {innocent && <p className="text-xs text-muted">innocent</p>}
            </li>
          )
        })}
      </ul>
      {r.verdictsPending && <p className="candle text-center text-muted italic">The Inspector is weighing up your theories…</p>}
    </section>
  )
}

/**
 * The killer unmasked, then the explanation paragraph by paragraph. On the TV (#129) they sit side by side: the killer
 * and who guessed right on the left; the Inspector's verdicts, then the explanation, on the right.
 */
function Unmasked({ stage, murderer, tv }: { stage: StageView; murderer: CastMember | undefined; tv: boolean }) {
  const r = stage.reveal!
  const killer = (
    <div className="flex flex-col items-center gap-4 text-center">
      <p className="text-xs tracking-[0.3em] text-accent uppercase">The murderer was</p>
      <div className={`flex flex-col items-center gap-4 ${r.stage === 'killer' ? 'reveal-pop reveal-killer' : ''}`}>
        {murderer && <Portrait id={murderer.characterId} name={murderer.name} src={murderer.portrait} size={150} />}
        <h1 className="font-display text-5xl text-red-200 sm:text-6xl">{r.murdererName}</h1>
      </div>
      <p className="text-muted">
        {r.motive}. {r.method}.
      </p>
      <div className="flex flex-wrap justify-center gap-2">
        {r.guesses.map((g) => (
          <span key={g.playerName} className={`rounded-full border px-3 py-1 text-sm ${g.correct ? 'border-accent text-accent' : 'border-line text-muted line-through'}`}>
            {g.playerName}
          </span>
        ))}
      </div>
    </div>
  )
  const verdicts = r.stage === 'killer' && r.guesses.some((g) => g.verdict) && (
    <div className={`grid gap-3 text-left sm:grid-cols-2 ${tv ? '' : 'mt-2 max-w-4xl'}`}>
      {r.guesses
        .filter((g) => g.verdict)
        .map((g) => (
          <div key={g.playerName} className="rounded-xl border border-line bg-surface p-3 text-sm">
            <p className="text-xs tracking-widest text-accent uppercase">The Inspector on {g.playerName}</p>
            <p className="font-display mt-1 text-lg italic">{g.verdict}</p>
          </div>
        ))}
    </div>
  )
  const explanation = (
    <div className={`space-y-4 text-left ${tv ? '' : 'mt-4 max-w-3xl'}`}>
      {r.explanation.map((p, i) => (
        <p key={i} className={`font-display text-xl leading-relaxed ${i === r.explanation.length - 1 ? 'text-ink' : 'text-ink/60'}`}>
          {p}
        </p>
      ))}
    </div>
  )
  // With nothing to say beside them yet, the killer has the whole screen.
  if (tv && (verdicts || r.explanation.length > 0))
    return (
      <section className="grid grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)] items-center gap-10">
        {killer}
        <div className="space-y-4">
          {verdicts}
          {explanation}
        </div>
      </section>
    )
  return (
    <section className="flex flex-col items-center gap-4 text-center">
      {killer}
      {verdicts}
      {explanation}
    </section>
  )
}

/** The last step: the mystery's closing scene, whom everybody suspected and when, and what really happened. */
function HowClose({ stage, muted, begun, tv }: { stage: StageView; muted: boolean; begun: boolean; tv: boolean }) {
  const r = stage.reveal!
  const finale = <CuePlayer cues={stage.cues} runKey="finale" muted={muted} enabled={begun} />
  const close = r.close && (
    <section>
      <h2 className="font-display mb-3 text-2xl">How close were we?</h2>
      <CloseTable close={r.close} cast={stage.cast} killerId={r.murdererId} compact={tv} />
    </section>
  )
  const timeline = r.timeline.length > 0 && (
    <section>
      <h2 className="font-display mb-3 text-2xl">What really happened</h2>
      <ol className={`border-l border-accent/50 pl-5 ${tv ? 'space-y-1 text-sm' : 'space-y-2'}`}>
        {r.timeline.map((t) => (
          <li key={t.time + t.event}>
            <span className="font-mono text-accent">{t.time}</span> <span className="text-ink/90">{t.event}</span>
          </li>
        ))}
      </ol>
    </section>
  )
  // On the TV the finale plays beside the rest, rather than above it (#129).
  return tv ? (
    <div className="grid grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)] items-start gap-8">
      <div className="space-y-5">
        {finale}
        {timeline}
      </div>
      {close}
    </div>
  ) : (
    <div className="space-y-8">
      {finale}
      {close}
      {timeline}
    </div>
  )
}

/** The goals round (#184): one guest at a time, what they've been up to all evening, and how the vote is going. */
export function GoalsView({ stage, tv }: { stage: StageView; tv: boolean }) {
  const g = stage.goals!
  const character = stage.cast.find((c) => c.characterId === g.characterId)
  return (
    <section key={g.seatId} className={tv ? 'grid grid-cols-[minmax(0,1fr)_minmax(0,1.9fr)] items-center gap-10 py-2' : 'space-y-6'}>
      <div className="flex flex-col items-center gap-3 text-center">
        <p className="text-xs tracking-[0.3em] text-accent uppercase">
          Secret goals · {g.step + 1} of {g.stepCount}
        </p>
        <Portrait id={g.characterId} name={g.characterName} src={character?.portrait} size={130} />
        <h1 className="font-display text-4xl">{g.playerName}</h1>
        <p className="text-muted">
          {g.characterName}
          {g.isKiller && <span className="text-red-200">, the killer</span>}
        </p>
      </div>
      <div className="space-y-4">
        <ul className="space-y-3">
          {g.goals.map((goal) => (
            <GoalCard key={goal.text} goal={goal} large />
          ))}
        </ul>
        {g.voters > 0 ? (
          <div className="text-center">
            <p className="font-display text-2xl">{g.playerName}, the floor is yours: how did you do it?</p>
            <p className="mt-1 text-muted" role="status">
              Everybody else: vote on your phone. {g.voted} of {g.voters} have voted.
            </p>
          </div>
        ) : (
          <p className="text-center text-muted">Nothing to vote on: the evening has settled all of these.</p>
        )}
      </div>
    </section>
  )
}

/** Everybody's points and where they come from. */
export function Scores({ stage, compact = false }: { stage: StageView; compact?: boolean }) {
  const scores = stage.reveal?.scores ?? []
  return (
    <section>
      <h2 className="font-display mb-3 text-2xl">The detectives' scores</h2>
      <ol className={compact ? 'space-y-1.5' : 'space-y-2'}>
        {scores.map((s, i) => (
          <li key={s.seatId} className={`flex items-center justify-between gap-3 rounded-xl border border-line bg-surface ${compact ? 'px-3 py-2' : 'p-3'}`}>
            <span>
              <span className="font-display mr-3 text-accent">{i + 1}.</span>
              {s.playerName}
              {s.characterName && <span className="text-sm text-muted"> as {s.characterName}</span>}
              <span className="block text-xs text-muted">{s.breakdown.join(' · ')}</span>
            </span>
            <span className="font-display text-2xl">{s.points}</span>
          </li>
        ))}
      </ol>
    </section>
  )
}
