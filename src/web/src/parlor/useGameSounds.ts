import { useEffect, useRef, useState } from 'react'
import { Atmosphere } from '../lib/sound'
import { narrator } from '../lib/speech'
import type { ParlorStageView } from '../lib/types'

/**
 * The games' sounds on the TV: Slip-Up's buzzer and gong (#159), and Ring for Service's bell, chime and questions read out
 * loud (#176). It belongs to the page, not to the round: browsers keep a page silent until someone has clicked it, and the
 * click that starts the round comes before the round does. `quiet` is the butler's mute button: no reading, but the bell stays.
 */
export function useGameSounds(stage: ParlorStageView | null, quiet: boolean) {
  const [sound] = useState(() => new Atmosphere())
  useEffect(() => {
    const enable = () => sound.enable()
    window.addEventListener('pointerdown', enable)
    return () => {
      window.removeEventListener('pointerdown', enable)
      sound.disable()
    }
  }, [sound])

  const buzzed = stage?.slip?.stage === 'buzzed'
  const turnsDone = stage?.slip?.turn ?? 0
  useEffect(() => {
    if (buzzed) sound.sting('buzzer')
  }, [sound, buzzed])
  useEffect(() => {
    if (turnsDone > 0) sound.sting('minute')
  }, [sound, turnsDone])

  const ring = stage?.ring ?? null
  const rang = ring?.rangBy ?? null
  const wrong = ring?.tries.length ?? 0
  const got = ring?.gotBy ?? null
  useEffect(() => {
    if (rang) sound.sting('bell')
  }, [sound, rang])
  useEffect(() => {
    if (wrong > 0) sound.sting('wrong')
  }, [sound, wrong])
  useEffect(() => {
    if (got) sound.sting('unlock')
  }, [sound, got])

  // The question is read as its words go up, and stops in the middle of one when somebody rings.
  const question = ring?.askedAt ? ring.question : null
  // A ref, because the voice comes as a new object with every update, and only a new question is a reason to speak.
  const voice = useRef(stage?.aiHost?.voice)
  useEffect(() => {
    voice.current = stage?.aiHost?.voice
  })
  useEffect(() => {
    if (!question || quiet) return
    void narrator.speak(question, voice.current)
    return () => narrator.stop()
  }, [question, quiet])
}
