import { useState } from 'react'
import { Button, ErrorText, inputClass } from '../components/ui'
import type { BlendCardView, BlendView, ParlorStageView } from '../lib/types'
import { WordBoard } from './BlendPages'
import { clueText } from './blendText'
import { savedDraft, saveDraft } from './drafts'
import { ParlorClock } from './ParlorClock'
import { PickOne } from './PickOne'
import { SecretCard } from './SecretCard'
import { useSend } from './useSend'
import { useHandInOnTime, useStepSeconds } from './useStepSeconds'

type Invoke = <T = void>(method: string, ...args: unknown[]) => Promise<T>

/**
 * A player's phone in Blend In (#158). People sit side by side, so everything that gives a role away is on the card, which
 * is face down until it's tapped. The rest of the screen is the same for the impostor as for everyone else.
 */
export function BlendPhone({ code, stage, blend, card, me, invoke }: { code: string; stage: ParlorStageView; blend: BlendView; card: BlendCardView; me: string; invoke: Invoke }) {
  const seconds = useStepSeconds(stage)
  const timeUp = seconds === 0
  const speaker = blend.seats.find((s) => s.seatId === blend.speaker)
  return (
    <section className="space-y-5" data-testid="blend-phone">
      <header className="flex items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold tracking-widest text-accent uppercase">{blend.topic}</p>
          <h1 className="font-display text-3xl leading-tight">
            {blend.stage === 'clues' ? (card.canClue ? 'Your turn!' : `${speaker?.name}'s turn`) : blend.stage === 'voting' ? 'Who’s bluffing?' : `${blend.result?.impostorName} was caught!`}
          </h1>
        </div>
        <ParlorClock seconds={seconds} />
      </header>

      <RoleCard card={card} />

      {/* Keyed on the turn: a clue half typed never ends up in someone's next one. */}
      {card.canClue && <GiveClue key={card.turn} draftKey={`blend:${code}:${card.round}:${card.turn}`} card={card} timeUp={timeUp} invoke={invoke} />}
      {card.canVote && (
        <PickOne
          label="Who do you think is bluffing?"
          note="Your vote is secret until everyone's in, and it's final."
          options={blend.seats.filter((s) => s.seatId !== me).map((s) => ({ id: s.seatId, title: s.name, detail: blend.clues.filter((c) => c.seatId === s.seatId).map(clueText).join(', ') }))}
          confirm={(name) => `Vote for ${name}`}
          timeUp={timeUp}
          send={(id) => invoke('BlendVote', card.round, id)}
        />
      )}
      {card.canGuess && (
        <PickOne
          label="Which one is the secret word?"
          note="You have one try. Get it right and you still win."
          options={blend.words.map((w) => ({ id: w, title: w }))}
          columns
          confirm={(word) => `It's “${word}”`}
          timeUp={timeUp}
          send={(word) => invoke('BlendGuess', card.round, word)}
        />
      )}
      {blend.stage === 'voting' && card.vote && <Voted blend={blend} vote={card.vote} />}
      {blend.stage === 'guessing' && !card.canGuess && <p className="text-muted">They have one try at the secret word. Don't give it away!</p>}

      {!card.canGuess && (
        <div className="space-y-3">
          <WordBoard words={blend.words} />
          {blend.stage === 'clues' && blend.clues.length > 0 && (
            <ul className="space-y-1 text-sm" aria-label="Clues so far">
              {blend.clues.map((c) => (
                <li key={c.turn}>
                  <span className="text-muted">{c.name}:</span> {clueText(c)}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </section>
  )
}

/** Both sides of the secret look alike: same size, same colors, a few words in the middle. */
function RoleCard({ card }: { card: BlendCardView }) {
  return card.impostor ? (
    <SecretCard above="You don’t know the word" title="You’re the impostor" below={['Blend in, and listen']} />
  ) : (
    <SecretCard above="The secret word is" title={card.word ?? ''} below={['One of you hasn’t a clue']} />
  )
}

function GiveClue({ draftKey, card, timeUp, invoke }: { draftKey: string; card: BlendCardView; timeUp: boolean; invoke: Invoke }) {
  const [text, setText] = useState(() => savedDraft(draftKey, ''))
  const send = () => invoke('BlendClue', card.round, card.turn, text)
  const { busy, error, run } = useSend(send)
  useHandInOnTime(timeUp, send)
  return (
    <form
      className="space-y-3"
      onSubmit={(e) => {
        e.preventDefault()
        if (text.trim()) void run()
      }}
    >
      <input
        value={text}
        onChange={(e) => {
          setText(e.target.value)
          saveDraft(draftKey, e.target.value)
        }}
        maxLength={24}
        placeholder="One word"
        aria-label="Your clue"
        autoComplete="off"
        className={`${inputClass} text-lg`}
      />
      <p className="text-xs text-muted">Say it out loud too. It can't be a word from the board.</p>
      <ErrorText>{error}</ErrorText>
      <Button type="submit" className="w-full text-base" disabled={!text.trim() || busy || timeUp}>
        {busy || timeUp ? 'Sending it…' : "That's my clue"}
      </Button>
    </form>
  )
}

function Voted({ blend, vote }: { blend: BlendView; vote: string }) {
  const left = blend.seats.filter((s) => !s.done).map((s) => s.name)
  return (
    <div className="rounded-xl border border-line bg-surface p-5 text-center" data-testid="voted">
      <p>You voted for {blend.seats.find((s) => s.seatId === vote)?.name}.</p>
      <p className="mt-1 text-sm text-muted">{left.length > 0 ? `Waiting for ${left.join(', ')}.` : 'Everyone’s in!'}</p>
    </div>
  )
}
