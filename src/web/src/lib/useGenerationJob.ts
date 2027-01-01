import { useEffect, useRef, useState } from 'react'
import { api } from './api'
import { useJobUpdates } from './hub'
import type { GenerationJob } from './types'

/**
 * Something the AI is writing in the background (a mystery, an escape room, a deck): starts it and follows it until it's
 * finished, then calls `onReady`. The work happens on the server, so leaving the page doesn't stop it.
 */
export function useGenerationJob(onReady: (job: GenerationJob) => void | Promise<void>) {
  const [job, setJob] = useState<GenerationJob | null>(null)
  const [error, setError] = useState<string | null>(null)
  // Kept in a ref so a new onReady from the parent doesn't restart the polling below.
  const onReadyRef = useRef(onReady)
  useEffect(() => {
    onReadyRef.current = onReady
  }, [onReady])

  // Re-fetch whenever the server signals a change, and every 15 seconds in case a signal is lost.
  const jobId = job && (job.status === 'queued' || job.status === 'running') ? job.id : null
  const updates = useJobUpdates(jobId !== null)
  useEffect(() => {
    if (!jobId) return
    let active = true
    const refresh = async () => {
      try {
        const next = await api.generationJob(jobId)
        if (!active) return
        setJob(next)
        if (next.status === 'succeeded') await onReadyRef.current(next)
      } catch (e) {
        if (active) setError((e as Error).message)
      }
    }
    if (updates > 0) void refresh()
    const fallback = setInterval(refresh, 15_000)
    return () => {
      active = false
      clearInterval(fallback)
    }
  }, [jobId, updates])

  /** Starts a job with the given request, e.g. `start(() => api.writeParlorDeck(about, rating))`. */
  const start = async (request: () => Promise<GenerationJob>) => {
    setError(null)
    try {
      setJob(await request())
    } catch (e) {
      setError((e as Error).message)
    }
  }

  return { job, running: jobId !== null, error, start }
}
