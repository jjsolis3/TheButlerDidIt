import { useEffect, useState } from 'react'
import { Atmosphere } from '../lib/sound'
import type { SlipView } from '../lib/types'

/**
 * Slip-Up's sounds on the TV (#159): the buzzer when somebody buzzes, and a gong when a turn is over. It belongs to the
 * page, not to the round: browsers keep a page silent until someone has clicked it, and the click that starts the round
 * comes before the round does.
 */
export function useBuzzerSound(slip: SlipView | null) {
  const [sound] = useState(() => new Atmosphere())
  useEffect(() => {
    const enable = () => sound.enable()
    window.addEventListener('pointerdown', enable)
    return () => {
      window.removeEventListener('pointerdown', enable)
      sound.disable()
    }
  }, [sound])

  const buzzed = slip?.stage === 'buzzed'
  const turnsDone = slip?.turn ?? 0
  useEffect(() => {
    if (buzzed) sound.sting('buzzer')
  }, [sound, buzzed])
  useEffect(() => {
    if (turnsDone > 0) sound.sting('minute')
  }, [sound, turnsDone])
}
