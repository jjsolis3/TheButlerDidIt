import { Button } from '../components/ui'
import type { HouseView, ParlorStageView } from '../lib/types'
import { WhoIsWhere } from './HousePages'
import { aPart, listOf, PARTS } from './houseText'
import { ParlorClock } from './ParlorClock'
import type { Act } from './RemovePlayer'
import { useStepSeconds } from './useStepSeconds'

/**
 * Nobody Leaves This House on the TV (#178): the night, the morning's news and the vote. Everything on it is something the
 * whole room may know. At night that's how many have tapped a name, and never who.
 */
export function HouseTv({ stage, house, act }: { stage: ParlorStageView; house: HouseView; act: Act }) {
  const seconds = useStepSeconds(stage)
  const late = stage.players.filter((p) => !p.inRound)
  const night = house.stage === 'night'
  const voted = house.seats.filter((s) => s.voted).length
  const last = house.night >= house.nights
  return (
    <section data-testid="house-tv" data-stage={house.stage}>
      <div className="flex min-h-20 items-start justify-between gap-6">
        <p className="text-lg text-muted">
          {house.house} · {night ? 'Night' : 'Day'} {house.night} of {house.nights}
          {last && !night && ', and the storm is nearly over'}
        </p>
        <ParlorClock seconds={seconds} large />
      </div>

      {night && (
        <>
          <h1 className="font-display text-5xl xl:text-7xl">🕯️ {house.night === 1 ? 'Nobody leaves tonight' : 'Lights out'}</h1>
          {house.night === 1 && <p className="mt-4 max-w-5xl text-2xl text-muted">{house.why}</p>}
          <p className="mt-4 max-w-5xl text-2xl">
            {house.night === 1 ? 'Look at your card, and then tap a name on your phone.' : 'Everyone upstairs: tap a name on your phone.'} All of you do, whoever you are, so nobody's tapping gives them away.
          </p>
          {house.night === 1 && <Parts culprits={house.culprits} />}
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
          <p className="mt-6 text-2xl" role="status">
            Who did it? Talk it over, then vote on your phone. <span className="text-muted">{voted} of {house.upstairs} have voted.</span>
          </p>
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

      <div className="mt-10">
        <WhoIsWhere house={house} act={act} />
      </div>
      {late.length > 0 && <p className="mt-5 text-sm text-muted">In from the next round: {late.map((p) => p.name).join(', ')}</p>}
      {act && (
        <Button
          className="mt-8 px-6 py-3 text-lg"
          variant={house.stage === 'verdict' ? 'primary' : 'ghost'}
          disabled={house.stage !== 'verdict' && seconds === 0}
          onClick={() => (house.stage === 'verdict' ? act('ParlorHostNext', stage.round, house.night) : act('ParlorCallTime'))}
        >
          {house.stage === 'verdict' ? 'Go on' : night ? 'Wake everybody up' : 'Count the votes'}
        </Button>
      )}
    </section>
  )
}

/** Who's in the house. Only on the first night, while everyone reads their own card. */
function Parts({ culprits }: { culprits: number }) {
  const parts = [
    culprits === 1 ? { ...PARTS.culprit, who: 'The culprit', does: 'takes the silver, and locks people in the cellar' } : { ...PARTS.culprit, who: 'Two culprits', does: 'take the silver, and lock people in the cellar' },
    { ...PARTS.inspector, who: 'The inspector', does: 'finds out about one of you every night' },
    { ...PARTS.housekeeper, who: 'The housekeeper', does: 'keeps one of you safe every night' },
    { ...PARTS.guest, who: 'Everyone else', does: 'is a guest with a suspicion' },
  ]
  return (
    <ul className="mt-6 grid max-w-6xl gap-3 text-xl sm:grid-cols-2 xl:grid-cols-4">
      {parts.map((p) => (
        <li key={p.who} className="rounded-2xl border border-line bg-surface p-4">
          <span className="block text-3xl" aria-hidden>
            {p.icon}
          </span>
          <span className="font-semibold">{p.who}</span> <span className="text-muted">{p.does}</span>
        </li>
      ))}
    </ul>
  )
}
