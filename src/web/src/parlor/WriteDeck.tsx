import { useState } from 'react'
import { Button, Card, ErrorText, Field, inputClass } from '../components/ui'
import { api } from '../lib/api'
import type { ContentRating, GenerationJob } from '../lib/types'
import { useGenerationJob } from '../lib/useGenerationJob'

/** "Write a deck with AI" (#164): the host says what the evening is about, and every game gets cards about it. */
export function WriteDeck({ startWith, onReady, next }: { startWith: ContentRating; onReady: (job: GenerationJob) => Promise<void>; next: string }) {
  const [open, setOpen] = useState(false)
  const [about, setAbout] = useState('')
  // Follows the party's own choice until the host picks another here.
  const [picked, setPicked] = useState<ContentRating | null>(null)
  const rating = picked ?? startWith
  const { job, running, error, start } = useGenerationJob(onReady)

  if (!open) {
    return (
      <button type="button" onClick={() => setOpen(true)} className="w-full rounded-xl border border-dashed border-accent/60 p-4 text-left hover:bg-accent/5">
        <span className="font-display block text-lg text-accent">✨ Write a deck about your group with AI</span>
        <span className="block text-sm text-muted">Your trip, a birthday, the family's running jokes: every game gets cards about it. Takes about a minute.</span>
      </button>
    )
  }

  return (
    <Card className="border-accent/60">
      <p className="font-display mb-4 text-lg text-accent">✨ Write a deck about your group with AI</p>
      <div className="space-y-4">
        <Field
          label="What's the evening about?"
          hint="Names, places and running jokes make it yours. The AI provider reads what you write here, so leave out anything private."
        >
          <textarea
            className={inputClass}
            rows={3}
            value={about}
            onChange={(e) => setAbout(e.target.value)}
            maxLength={400}
            disabled={running}
            placeholder="Our trip to Mexico: Dad lost the car keys twice, Ana ate eleven tacos, and it rained every day"
          />
        </Field>
        <Field label="Who's it for?">
          <select className={inputClass} value={rating} onChange={(e) => setPicked(e.target.value as ContentRating)} disabled={running}>
            <option value="family">Family friendly</option>
            <option value="mature">Adults</option>
          </select>
        </Field>
      </div>
      <div className="mt-4 space-y-2">
        {!running && (
          <Button onClick={() => start(() => api.writeParlorDeck(about, rating))} disabled={about.trim() === ''}>
            {job?.status === 'succeeded' ? 'Write another' : 'Write my deck'}
          </Button>
        )}
        {running && job && (
          <p className="candle text-sm text-accent" role="status">
            {job.progress}
          </p>
        )}
        {job?.status === 'succeeded' && (
          <div className="rounded-lg border border-accent/50 bg-accent/10 p-3 text-sm" role="status">
            <p>
              {job.progress} {next}
            </p>
            {job.warnings.map((w) => (
              <p key={w} className="mt-1 text-muted">
                ⚠ {w}
              </p>
            ))}
          </div>
        )}
        {job?.status === 'failed' && <ErrorText>{job.error}</ErrorText>}
        <ErrorText>{error}</ErrorText>
      </div>
    </Card>
  )
}
