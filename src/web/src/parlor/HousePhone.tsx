import { useState } from 'react'
import { Button, ErrorText } from '../components/ui'
import type { HousePartView, HouseView, ParlorStageView } from '../lib/types'
import { Points } from './HousePages'
import { aPart, howItGoes, listOf, onTheCard, PARTS, whatToDo, whoWins } from './houseText'
import { ParlorClock } from './ParlorClock'
import { PickOne } from './PickOne'
import { SecretCard } from './SecretCard'
import { useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

const NOBODY = 'nobody'

/**
 * A player's phone in Nobody Leaves This House (#178). People sit side by side, so everything that gives a part away is on
 * the card, which is face down until it's tapped. The rest is the same for the culprit as for everyone else: the same
 * names to tap at night, with the same words around them.
 */
export function HousePhone({ stage, house, part, me, invoke }: { stage: ParlorStageView; house: HouseView; part: HousePartView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const timeUp = seconds === 0
  const [error, setError] = useState<string | null>(null)
  const run = (method: string, ...args: unknown[]) => {
    setError(null)
    invoke(method, part.round, house.night, ...args).catch((e: Error) => setError(e.message))
  }
  const inCellar = house.seats.find((s) => s.seatId === me)?.inCellar ?? false
  const others = house.seats.filter((s) => !s.inCellar && s.seatId !== me)
  const names = others.map((s) => ({ id: s.seatId, title: s.name }))
  const ready = house.seats.find((s) => s.seatId === me)?.ready ?? false
  const notReady = house.seats.filter((s) => !s.ready).length
  const title = {
    briefing: ready ? 'Ready!' : 'Read your card',
    night: inCellar ? 'It’s dark down here' : part.canTap ? 'Tap a name' : 'Good night',
    day: inCellar ? 'Keep knocking!' : part.canVote ? 'Who did it?' : 'You’ve voted',
    verdict: house.sent ? `${house.sent.name} goes to the cellar` : 'Nobody goes to the cellar',
    scores: '',
  }[house.stage]

  return (
    <section className="space-y-5" data-testid="house-phone" data-stage={house.stage}>
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">
            {house.stage === 'briefing' ? 'Before the first night' : `${house.stage === 'night' ? 'Night' : 'Day'} ${house.night} of ${house.nights}`}
          </p>
          <h1 className="font-display text-3xl leading-tight">{title}</h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      <div className="rounded-xl border border-accent/50 bg-accent/5 px-4 py-3" data-testid="what-now">
        <h2 className="text-xs font-semibold tracking-widest text-accent uppercase">What to do now</h2>
        <ol className="mt-1 list-decimal space-y-1 pl-5 text-sm">
          {whatToDo(house, { inCellar, done: house.stage === 'briefing' ? ready : house.stage === 'night' ? !part.canTap : !part.canVote }).map((line) => (
            <li key={line}>{line}</li>
          ))}
        </ol>
      </div>

      <PartCard house={house} part={part} inCellar={inCellar} />

      {house.stage === 'briefing' &&
        (ready ? (
          <p className="text-center text-muted" role="status">
            {notReady > 0 ? `${notReady} still reading…` : 'Here we go…'}
          </p>
        ) : (
          <Button className="w-full py-4 text-lg" disabled={!part.canReady} onClick={() => invoke('HouseReady', part.round).catch((e: Error) => setError(e.message))}>
            I've read my card: I'm ready
          </Button>
        ))}

      {part.canTap && (
        <PickOne label="Who's on your mind tonight?" note="What it does is on your card. It's final, and nobody hears about it." options={names} confirm={(name) => `Tap ${name}`} timeUp={timeUp} send={(id) => invoke('HouseTap', part.round, house.night, id)} />
      )}
      {part.canVote && (
        <PickOne
          label="Who goes to the cellar?"
          note="Talk first: a vote is final. Everyone sees who voted for whom at the end."
          options={[...names, { id: NOBODY, title: 'Nobody, today' }]}
          confirm={(name) => (name === 'Nobody, today' ? 'Vote for nobody' : `Vote for ${name}`)}
          timeUp={timeUp}
          send={(id) => invoke('HouseVote', part.round, house.night, id === NOBODY ? null : id)}
        />
      )}
      {part.canKnock && (
        <div className="space-y-3" role="group" aria-label="Who do you suspect?">
          {others.map((s) => (
            <Button key={s.seatId} className="w-full py-3 text-lg" variant={part.knock === s.seatId ? 'primary' : 'ghost'} aria-pressed={part.knock === s.seatId} onClick={() => run('HouseKnock', s.seatId)}>
              {part.knock === s.seatId && '✊ '}
              {s.name}
            </Button>
          ))}
        </div>
      )}

      {house.stage === 'verdict' && (
        <p className="rounded-xl border border-line bg-surface p-5 text-center text-lg">{house.sent ? `They were ${aPart(house.sent.part, house.culprits)}${house.sent.part === 'culprit' ? '!' : '.'}` : 'You couldn’t agree.'}</p>
      )}
      {part.canGoOn && (
        <Button className="w-full text-base" onClick={() => run('ParlorNext')}>
          Go on
        </Button>
      )}
      <ErrorText>{error}</ErrorText>

      {/* There for whoever needs it, at any time, and the same for everybody. */}
      <details className="rounded-xl border border-line bg-surface px-4 py-3 text-sm" open={house.stage === 'briefing'}>
        <summary className="min-h-8 cursor-pointer content-center font-semibold">❓ How it goes, and who wins</summary>
        <Points className="mt-3" items={[...howItGoes(house.nights), ...whoWins(house.culprits, house.nights)]} />
      </details>
    </section>
  )
}

/** Who they are, what that means right now, and what they've found out. Every part has about as much on it as the next. */
function PartCard({ house, part, inCellar }: { house: HouseView; part: HousePartView; inCellar: boolean }) {
  const nameOf = (seat: string | null) => house.seats.find((s) => s.seatId === seat)?.name
  const lines = [
    ...(inCellar ? ['You’re in the cellar, and everyone knows who you are. You still win with your side.'] : onTheCard(house, part)),
    part.partners.length > 0 && `In it with you: ${listOf(part.partners)}.`,
    ...part.findings.map((f) => `Night ${f.night}: ${f.name} ${f.culprit ? 'did it!' : 'is innocent.'}`),
    part.saved.length > 0 && `Without you, ${listOf(part.saved)} would be in the cellar.`,
    !inCellar && house.stage === 'night' && part.notTonight && `You sat with ${nameOf(part.notTonight)} last night.`,
    part.tapped && `Tonight you tapped ${nameOf(part.tapped)}.`,
  ].filter((line) => typeof line === 'string')
  const { icon, name } = PARTS[part.part]
  return <SecretCard above="You are" title={`${icon} ${part.part === 'guest' ? 'A guest' : part.part === 'culprit' && house.culprits > 1 ? 'A culprit' : `The ${name}`}`} below={lines} tall seconds={house.stage === 'briefing' ? 25 : 12} />
}
