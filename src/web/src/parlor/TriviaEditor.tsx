import { useState, type ReactNode } from 'react'
import { Lines, Text } from '../components/EditorFields'
import { Button } from '../components/ui'
import type { TriviaCard } from '../lib/types'
import { TRIVIA_WRONG } from './deckText'

/** A host's own questions for Ring for Service (#176) or A Pinch of Truth (#179), each folded up to one line until it's opened. */
export function TriviaEditor({ game, cards, onChange, children }: { game: string; cards: TriviaCard[]; onChange: (cards: TriviaCard[]) => void; children: ReactNode }) {
  return (
    <div className="space-y-3" role="group" aria-label={game}>
      <p className="text-sm text-muted">{children} Did the AI write these? Read them through first: it can get facts wrong.</p>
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
        <Lines label={`Wrong answers: ${wrong} of ${TRIVIA_WRONG}`} value={card.wrong} onChange={(next) => onChange({ wrong: next })} />
        <Text label="One more true thing about it (if you like)" value={card.note ?? ''} onChange={(note) => onChange({ note })} />
        <Button variant="quiet" onClick={onRemove}>
          Remove this question
        </Button>
      </div>
    </details>
  )
}
