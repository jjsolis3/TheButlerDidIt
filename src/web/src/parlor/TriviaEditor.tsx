import { useState } from 'react'
import { Lines, Text } from '../components/EditorFields'
import { Button } from '../components/ui'
import type { TriviaCard } from '../lib/types'

/** The wrong answers a question needs (TriviaCard.WrongAnswers). */
const WRONG = 3

/** A host's own questions for Ring for Service (#176), each folded up to one line until it's opened. */
export function TriviaEditor({ cards, onChange }: { cards: TriviaCard[]; onChange: (cards: TriviaCard[]) => void }) {
  return (
    <div className="space-y-3" data-testid="trivia">
      <p className="text-sm text-muted">A question with one right answer, and {WRONG} wrong ones that somebody might believe. Did the AI write these? Read them through first: it can get facts wrong.</p>
      {cards.map((c, i) => (
        // Questions have no id of their own and never change places, so their position is their key.
        <Question key={i} number={i + 1} card={c} onChange={(part) => onChange(cards.map((x, j) => (j === i ? { ...x, ...part } : x)))} onRemove={() => onChange(cards.filter((_, j) => j !== i))} />
      ))}
      <Button variant="ghost" onClick={() => onChange([...cards, { question: '', answer: '', wrong: [], note: '' }])}>
        + Add a question
      </Button>
    </div>
  )
}

function Question({ number, card, onChange, onRemove }: { number: number; card: TriviaCard; onChange: (part: Partial<TriviaCard>) => void; onRemove: () => void }) {
  const [open, setOpen] = useState(card.question === '') // a new one is open to be written
  const wrong = card.wrong.filter((w) => w.trim() !== '').length
  return (
    <details className="rounded-lg border border-line p-3" open={open} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary className="cursor-pointer">
        {card.question || `Question ${number}`} {card.answer && <span className="text-muted">({card.answer})</span>}
      </summary>
      <div className="mt-3 space-y-3">
        <Text label="Question" value={card.question} onChange={(question) => onChange({ question })} />
        <Text label="The right answer" value={card.answer} onChange={(answer) => onChange({ answer })} />
        <Lines label={`Wrong answers: ${wrong} of ${WRONG}`} value={card.wrong} onChange={(next) => onChange({ wrong: next })} />
        <Text label="One more true thing about it (if you like)" value={card.note ?? ''} onChange={(note) => onChange({ note })} />
        <Button variant="quiet" onClick={onRemove}>
          Remove this question
        </Button>
      </div>
    </details>
  )
}
