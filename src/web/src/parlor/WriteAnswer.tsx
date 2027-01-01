import { useState } from 'react'
import { Button, ErrorText, inputClass } from '../components/ui'
import { savedDraft, saveDraft } from './drafts'
import { useHandInOnTime } from './useStepSeconds'

/**
 * A few words to write and hand in, kept on the phone until they're in. When the time runs out it hands in what's there.
 * Give it a `key` per question, so that the next one starts empty.
 */
export function WriteAnswer({ draft, max, label, placeholder, timeUp, send, button, pass }: { draft: string; max: number; label: string; placeholder: string; timeUp: boolean; send: (text: string) => Promise<unknown>; button: string; pass?: string }) {
  const [text, setText] = useState(() => savedDraft(draft, ''))
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  useHandInOnTime(timeUp, () => send(text))

  const handIn = async (what: string) => {
    setBusy(true)
    setError(null)
    try {
      await send(what)
    } catch (e) {
      setError((e as Error).message)
      setBusy(false)
    }
  }

  return (
    <form
      className="space-y-3"
      onSubmit={(e) => {
        e.preventDefault()
        if (text.trim()) void handIn(text)
      }}
    >
      <textarea
        value={text}
        onChange={(e) => {
          // One line in the end, but it wraps: a phone is narrow, and people should see what they wrote.
          const value = e.target.value.replace(/\n/g, ' ')
          setText(value)
          saveDraft(draft, value)
        }}
        onKeyDown={(e) => {
          if (e.key !== 'Enter') return
          e.preventDefault()
          e.currentTarget.form?.requestSubmit()
        }}
        rows={2}
        maxLength={max}
        placeholder={placeholder}
        aria-label={label}
        autoComplete="off"
        enterKeyHint="send"
        className={`${inputClass} text-lg`}
      />
      <ErrorText>{error}</ErrorText>
      <Button type="submit" className="w-full text-base" disabled={!text.trim() || busy || timeUp}>
        {busy || timeUp ? 'Handing it in…' : button}
      </Button>
      {pass && (
        <Button type="button" variant="quiet" className="w-full" disabled={busy || timeUp} onClick={() => void handIn('')}>
          {pass}
        </Button>
      )}
    </form>
  )
}
