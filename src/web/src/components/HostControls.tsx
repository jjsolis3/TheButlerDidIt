import { useState } from 'react'
import type { StageView } from '../lib/types'

/** Calls a hub method (see lib/hub.ts). */
export type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/**
 * The host's controls, shared by the bar along the bottom of the TV and the remote on the
 * host's phone, so both always offer the same buttons and send the same commands.
 *
 * `call` runs one host command at a time: `busy` greys the buttons out meanwhile, so a
 * double tap on a slow connection doesn't advance the game twice.
 */
export function useHostCall(code: string, invoke: Invoke) {
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const call = async (method: string, ...args: unknown[]) => {
    setBusy(true)
    setError(null)
    try {
      await invoke(method, code, ...args)
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setBusy(false)
    }
  }
  return { call, busy, error }
}

export interface NextAction {
  label: string
  method: string
  args?: unknown[]
  disabled?: boolean
  /** When it can't be undone and looks early: what to ask before doing it. */
  confirm?: string
}

/** How many accusations are read out: the steps of the reveal before the suspects, the killer, the explanation and "how close were we?". */
const accusationSteps = (stage: StageView) => stage.players.filter((p) => p.hasAccused).length

/** The one big "what's next" button for this moment of the evening (see NextButton). */
export function nextAction(stage: StageView): NextAction | null {
  // From the moment this screen shows: if the TV and the remote are pressed together, the second does nothing.
  const advance = (label: string, confirm?: string): NextAction => ({ label, method: 'AdvanceFrom', args: [stage.moment], confirm })
  switch (stage.phase) {
    case 'lobby':
      if (stage.tailoring) return { label: '✨ Tailoring the mystery…', method: 'StartGame', disabled: true }
      return {
        label: stage.players.length < stage.scenario.minPlayers ? `Need ${stage.scenario.minPlayers} guests to start` : 'Begin the evening',
        method: 'StartGame',
        disabled: stage.players.length < stage.scenario.minPlayers,
      }
    case 'castReveal':
      return advance('Play the prologue')
    case 'prologue':
      return advance('Begin Act One')
    case 'act':
      if (stage.actStep === 'cinematic') return advance('Start mingling')
      return advance(stage.actNumber < stage.actCount ? `End Act ${stage.actNumber}` : 'Time for accusations')
    case 'accusation': {
      const missing = (stage.accusation?.total ?? 0) - (stage.accusation?.submitted ?? 0)
      return advance('Reveal the truth', missing > 0 ? `${missing === 1 ? '1 guest is' : `${missing} guests are`} still deciding. Reveal anyway?` : undefined)
    }
    case 'reveal': {
      const r = stage.reveal!
      if (r.stage === 'accusation') return advance(r.step + 1 < accusationSteps(stage) ? 'Next accusation' : 'Cross off the innocent')
      if (r.stage === 'suspects') return advance('Unmask the killer')
      // A mystery can be written without goals, and then the awards come straight after. The server knows; the button says what's true for both.
      return advance(r.stage === 'howClose' ? 'Settle the scores' : 'Continue')
    }
    case 'goals': {
      const g = stage.goals!
      const waiting = g.voters - g.voted
      return advance(
        g.step + 1 < g.stepCount ? 'Next guest' : 'On to the awards',
        waiting > 0 ? `${waiting === 1 ? '1 guest is' : `${waiting} guests are`} still voting. Go on anyway?` : undefined,
      )
    }
    case 'awards':
      return advance('Close voting & announce')
    default:
      return null
  }
}

/**
 * "Next speaker": everyone at the party takes a turn in cast order, including characters the
 * narrator plays; after the last one, the spotlight goes off. (For a random, fair order, use Spin.)
 */
export function nextSpeaker(stage: StageView): string | null {
  const order = stage.cast.map((c) => c.characterId)
  if (!stage.spotlight) return order[0] ?? null
  const i = order.indexOf(stage.spotlight.characterId)
  return i >= 0 && i + 1 < order.length ? order[i + 1] : null
}

/** When the spotlight is useful: introductions, and mingling. */
export function spotlightTime(stage: StageView): boolean {
  return (stage.phase === 'act' && stage.actStep === 'mingle') || stage.phase === 'castReveal'
}
