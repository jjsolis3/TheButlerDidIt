import { useEffect, useRef, useState } from 'react'
import { Atmosphere } from '../lib/sound'
import { narrator } from '../lib/speech'
import type { ParlorStageView, PinchView } from '../lib/types'
import { houseAloud } from './houseText'
import { useOpen } from './useOpen'

/**
 * The games' sounds on the TV: Slip-Up's buzzer and gong (#159), Ring for Service's bell, chime and questions read out loud
 * (#176), the answers in Best Served Witty (#177) and A Pinch of Truth (#179), the clues in Somewhere Between (#180), and the news
 * in Nobody Leaves This House (#178), and somebody caught at Cheat (#181). It belongs to the page, not to the round: browsers keep a page silent until someone has clicked it, and the click that starts the round comes
 * before the round does. `quiet` is the butler's mute button: no reading, but the bell stays.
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
  // When everyone answers, the bell says that they can (#186).
  const opensAt = ring?.opensAt ?? null
  const { open } = useOpen(opensAt, stage?.serverNow ?? '')
  useEffect(() => {
    if (opensAt && open) sound.sting('bell')
  }, [sound, opensAt, open])
  useEffect(() => {
    if (wrong > 0) sound.sting('wrong')
  }, [sound, wrong])
  useEffect(() => {
    if (got) sound.sting('unlock')
  }, [sound, got])

  const house = stage?.house ?? null
  const hour = house && `${house.stage}-${house.night}`
  useEffect(() => {
    if (hour?.startsWith('night')) sound.sting('minute')
    else if (hour?.startsWith('day')) sound.sting('bell')
  }, [sound, hour])

  const pinch = stage?.pinch ?? null
  const between = stage?.between ?? null
  const told = pinch?.stage === 'told' || between?.stage === 'shown'
  useEffect(() => {
    if (told) sound.sting('unlock')
  }, [sound, told])

  const caught = stage?.cheat?.claim?.true ?? null
  const isOut = (stage?.eights ?? stage?.cheat)?.wentOut ?? null
  useEffect(() => {
    if (caught !== null) sound.sting(caught ? 'wrong' : 'buzzer') // wrong: whoever doubted it was
  }, [sound, caught])
  useEffect(() => {
    if (isOut) sound.sting('unlock')
  }, [sound, isOut])

  // A question is read as its words go up, and stops in the middle of one when somebody rings. Two funny answers are read
  // in the same voice, one after the other. This is the browser talking: nothing a guest wrote goes anywhere.
  const wit = stage?.wit?.stage === 'voting' ? stage.wit : null
  const question = ring?.askedAt ? ring.question : wit ? spoken(wit.prompt, ...wit.answers.map((a) => a.text)) : house ? houseAloud(house, stage?.aiHost != null) : pinch ? pinchAloud(pinch, stage?.aiHost != null) : between?.stage === 'placing' && between.turn ? spoken(`${between.turn.name} says`, between.turn.clue) : null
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

/** The question with all its answers, and then the true one. The first question is left to the butler's opening words, if there are any. */
function pinchAloud({ stage, number, question, options, note }: PinchView, butler: boolean) {
  if (stage === 'writing') return butler && number === 0 ? null : question
  return stage === 'picking' ? spoken(question, ...options.map((o) => o.text)) : stage === 'told' ? spoken('The truth is', options.find((o) => o.true)?.text ?? null, note) : null
}

/** A prompt and its answers, each as a sentence of its own. A hidden one isn't read. */
const spoken = (...lines: (string | null)[]) => lines.flatMap((t) => (t ? [/[.!?…]$/.test(t) ? t : `${t}.`] : [])).join(' ')
