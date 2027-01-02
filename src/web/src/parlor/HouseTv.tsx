import type { ReactNode } from 'react'
import { Button } from '../components/ui'
import type { HouseView, ParlorStageView } from '../lib/types'
import { Points, WhoIsWhere } from './HousePages'
import { aPart, howItGoes, listOf, PARTS, STEPS, talkAbout, whoWins } from './houseText'
import { ParlorClock } from './ParlorClock'
import type { Act } from './RemovePlayer'
import { useStepSeconds } from './useStepSeconds'

/**
 * Nobody Leaves This House on the TV (#178): how it goes (#187), then the night, the morning's news and the vote.
 * Everything on it is something the whole room may know. At night that's how many have tapped a name, and never who.
 */
export function HouseTv({ stage, house, act }: { stage: ParlorStageView; house: HouseView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const briefing = house.stage === 'briefing'
  const night = house.stage === 'night'
  const voted = house.seats.filter((s) => s.voted).length
  const last = house.night >= house.nights
  const control = {
    briefing: 'Start the first night',
    night: 'Wake everybody up',
    day: 'Count the votes',
    verdict: 'Go on',
    scores: '',
  }[house.stage]
  const goesOn = briefing || house.stage === 'verdict'
  return (
    <section data-testid="house-tv" data-stage={house.stage}>
      <div className="mb-4 flex min-h-20 items-start justify-between gap-6">
        <div>
          <p className="text-lg text-muted">
            {house.house} · {briefing ? 'Before the first night' : `${night ? 'Night' : 'Day'} ${house.night} of ${house.nights}`}
            {last && !night && !briefing && ', and the storm is nearly over'}
          </p>
          {!briefing && <Steps now={house.stage} />}
        </div>
        <ParlorClock seconds={seconds} large />
      </div>

      {briefing && <Briefing house={house} />}

      {night && (
        <>
          <h1 className="font-display text-5xl xl:text-7xl">🕯️ Lights out</h1>
          <WhatNow>
            <li>Look at your card: it says what your tap does tonight.</li>
            <li>Pick a name on your phone. Everybody upstairs does, whoever they are, so nobody's tapping gives them away.</li>
          </WhatNow>
          {house.night === 1 && <p className="mt-4 text-2xl text-muted">Tonight only the silver goes. Nobody is locked up yet.</p>}
          <p className="mt-6 text-2xl text-muted" role="status">
            {house.tapped} of {house.upstairs} have tapped.
          </p>
        </>
      )}

      {house.stage === 'day' && house.news && (
        <>
          <h1 className="font-display max-w-6xl text-4xl leading-tight text-balance xl:text-6xl">{house.news.line}</h1>
          <div className="mt-6 max-w-5xl space-y-2 text-2xl">
            {house.news.taken && house.news.part && (
              <p>
                {PARTS[house.news.part].icon} {house.news.taken} was {aPart(house.news.part, house.culprits)}.
              </p>
            )}
            <p className="text-muted">Missing: {listOf(house.loot)}.</p>
            {house.news.suspects.length > 0 && (
              <p>
                In the dark, the guests suspected {listOf(house.news.suspects)} most.
              </p>
            )}
          </div>
          <WhatNow>
            <li>
              Talk it over, out loud: who did it? <span className="text-muted">{talkAbout(house.night)}</span>
            </li>
            <li>
              Vote on your phone. Most votes goes to the cellar. With a tie, nobody does.{' '}
              <span className="text-muted" role="status">
                {voted} of {house.upstairs} have voted.
              </span>
            </li>
          </WhatNow>
        </>
      )}

      {house.stage === 'verdict' && (
        <div role="status">
          <h1 className="font-display fade-in max-w-6xl text-5xl leading-tight text-balance xl:text-7xl">{house.sent ? `${house.sent.name} goes to the cellar` : 'Nobody goes to the cellar'}</h1>
          <p className="mt-5 text-3xl">
            {house.sent ? (
              <>
                {PARTS[house.sent.part].icon} They were {aPart(house.sent.part, house.culprits)}{house.sent.part === 'culprit' ? '!' : '.'}
              </>
            ) : (
              <span className="text-muted">You couldn't agree, and somebody is very happy about that.</span>
            )}
          </p>
        </div>
      )}

      <div className={briefing ? 'mt-6' : 'mt-10'}>
        <WhoIsWhere house={house} act={act} />
      </div>
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
      {act && (
        <Button
          className="mt-8 px-6 py-3 text-lg"
          variant={house.stage === 'verdict' ? 'primary' : 'ghost'}
          disabled={!goesOn && seconds === 0}
          // The same number the server has: before the first night there's been none.
          onClick={() => (goesOn ? act('ParlorHostNext', stage.round, briefing ? 0 : house.night) : act('ParlorCallTime'))}
        >
          {control}
        </Button>
      )}
    </section>
  )
}

/** Where in the night and the day they are, and what comes next. */
function Steps({ now }: { now: HouseView['stage'] }) {
  return (
    <ol className="mt-2 flex flex-wrap gap-2 text-base" aria-label="What comes when">
      {STEPS.map((s) => (
        <li key={s.stage} aria-current={s.stage === now ? 'step' : undefined} className={`rounded-full border px-4 py-1 ${s.stage === now ? 'border-accent bg-accent/15 text-ink' : 'border-line text-muted'}`}>
          {s.title}
        </li>
      ))}
    </ol>
  )
}

function WhatNow({ children }: { children: ReactNode }) {
  return (
    <div className="mt-6 max-w-5xl rounded-2xl border border-accent/50 bg-accent/5 px-6 py-4 text-2xl" data-testid="what-now">
      <h2 className="text-sm font-semibold tracking-widest text-accent uppercase">What to do now</h2>
      <ol className="mt-2 list-decimal space-y-2 pl-7">{children}</ol>
    </div>
  )
}

/** Before the first night: why they're all here, how it goes, who wins, and who's in the house. */
function Briefing({ house }: { house: HouseView }) {
  const one = house.culprits === 1
  const parts = [
    { ...PARTS.culprit, title: one ? 'One culprit' : 'Two culprits', text: one ? 'steals the silver and locks people up' : 'steal the silver and lock people up' },
    { ...PARTS.inspector, title: 'The inspector', text: 'finds out about one of you every night' },
    { ...PARTS.housekeeper, title: 'The housekeeper', text: 'keeps one of you safe every night' },
    { ...PARTS.guest, title: 'Everyone else', text: 'is a guest with a suspicion' },
  ]
  const ready = house.seats.filter((s) => s.ready).length
  return (
    <>
      <h1 className="font-display text-5xl xl:text-6xl">🕯️ Nobody leaves tonight</h1>
      <p className="mt-3 max-w-6xl text-xl text-muted">{house.why}</p>
      <div className="mt-6 grid gap-x-12 gap-y-6 text-xl lg:grid-cols-[3fr_2fr]">
        <div>
          <h2 className="mb-3 text-sm font-semibold tracking-widest text-accent uppercase">How it goes</h2>
          <Points items={howItGoes(house.nights)} />
          <h2 className="mt-6 mb-3 text-sm font-semibold tracking-widest text-accent uppercase">Who wins</h2>
          <Points items={whoWins(house.culprits, house.nights)} />
        </div>
        <div>
          <h2 className="mb-3 text-sm font-semibold tracking-widest text-accent uppercase">Who's in the house</h2>
          <Points items={parts} />
          <div className="mt-6 rounded-2xl border border-accent/50 bg-accent/5 px-5 py-4" data-testid="what-now">
            <h2 className="text-sm font-semibold tracking-widest text-accent uppercase">What to do now</h2>
            <p className="mt-2">Look at the card on your phone, and keep it to yourself. Then tap “I'm ready”.</p>
            <p className="mt-2 text-muted" role="status">
              {ready} of {house.seats.length} are ready.
            </p>
          </div>
        </div>
      </div>
    </>
  )
}
