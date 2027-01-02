import { useState, type FormEvent } from 'react'
import { api } from '../lib/api'
import { seats } from '../lib/seats'
import { Button, ErrorText, Field, inputClass } from './ui'

/**
 * Puts somebody at the table from the host's own screen: the host, or a guest without a phone, who shares this device.
 * On the page rather than in the browser's own pop-up, which can't say what the name is for, and which some TV browsers
 * don't show at all. A party often has several guests without a phone, so that form stays open for the next one.
 */
export function AddSeat({ code, sharing, onAdded, onClose }: { code: string; sharing: boolean; onAdded?: () => void; onClose: () => void }) {
  const [name, setName] = useState('')
  const [busy, setBusy] = useState(false)
  const [added, setAdded] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const add = async (e: FormEvent) => {
    e.preventDefault()
    const who = name.trim()
    if (!who || busy) return
    setBusy(true)
    setError(null)
    try {
      const { seatId, token } = await api.addSeat(code, who, sharing)
      if (sharing) seats.addLocal(code, { seatId, token, name: who })
      else seats.setMine(code, { seatId, token, name: who })
      setName('')
      setAdded(who)
      onAdded?.()
      if (!sharing) onClose()
    } catch (err) {
      setAdded(null)
      setError((err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <form onSubmit={add} className="fade-in w-full space-y-3 rounded-xl border border-accent/50 bg-surface p-4" data-testid="add-seat">
      <Field
        label={sharing ? "Guest's name" : 'Your name'}
        hint={sharing ? 'They play on this device. You hand it to them when they have something to read, and nobody else looks.' : 'Everybody sees it. Your own secrets open on a page of their own, so keep them off the TV.'}
      >
        {/* They've just pressed the button that opens it, so this is where they want to type. */}
        <input autoFocus className={inputClass} value={name} onChange={(e) => setName(e.target.value)} maxLength={40} required autoComplete="off" />
      </Field>
      <ErrorText>{error}</ErrorText>
      <div className="flex flex-wrap items-center gap-3">
        <Button type="submit" disabled={!name.trim() || busy}>
          {sharing ? 'Add guest' : 'Join the party'}
        </Button>
        <Button variant="quiet" type="button" onClick={onClose}>
          {added ? 'Done' : 'Cancel'}
        </Button>
        <p role="status" className="text-sm text-muted">
          {added && `✓ ${added} is in. Anybody else?`}
        </p>
      </div>
    </form>
  )
}
