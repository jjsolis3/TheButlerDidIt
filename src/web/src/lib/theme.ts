import { useEffect, useLayoutEffect, useState } from 'react'
import { api } from './api'
import type { ThemeCard, ThemePalette } from './types'

let themesPromise: Promise<ThemeCard[]> | null = null

/** Themes change rarely, so fetch them once per page load and share the result. */
export function loadThemes(): Promise<ThemeCard[]> {
  themesPromise ??= api.themes().catch((err) => {
    themesPromise = null
    throw err
  })
  return themesPromise
}

export function useThemes() {
  const [themes, setThemes] = useState<ThemeCard[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    loadThemes().then(setThemes, (e: Error) => setError(e.message))
  }, [])
  /** Fetch again, e.g. after a new mystery was generated. */
  const reload = async () => {
    themesPromise = null
    const fresh = await loadThemes()
    setThemes(fresh)
    return fresh
  }
  return { themes, error, reload }
}

/** The site's own colours, and the murder mysteries': candlelight gold on near-black. */
export const DEFAULT_PALETTE: ThemePalette = { background: '#0f0d0b', surface: '#1c1814', accent: '#c8a45a', ink: '#f3ead8' }

/** The escape rooms' colours: cold steel and exit-sign green, so each kind of game feels different. */
export const ESCAPE_PALETTE: ThemePalette = { background: '#0a0f0f', surface: '#131b1b', accent: '#5fd3a8', ink: '#e6f0ec' }

/** The parlor games' colours: a dim purple room and a crayon orange, so the paper people draw on stands out. */
export const PARLOR_PALETTE: ThemePalette = { background: '#120d18', surface: '#1f172a', accent: '#ffa260', ink: '#f6eee8' }

export function applyPalette(p: ThemePalette = DEFAULT_PALETTE) {
  const root = document.documentElement.style
  root.setProperty('--theme-bg', p.background)
  root.setProperty('--theme-surface', p.surface)
  root.setProperty('--theme-accent', p.accent)
  root.setProperty('--theme-ink', p.ink)
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', p.background)
}

/**
 * Who has coloured the page, the latest last. A guest can have the TV open over their own phone screen (#192): when it
 * goes, the colours go back to what's underneath, not to the site's own.
 */
const worn: { palette: ThemePalette }[] = []

/** Colours the page until the returned function is called. */
function wear(palette: ThemePalette): () => void {
  const mine = { palette }
  worn.push(mine)
  applyPalette(palette)
  return () => {
    worn.splice(worn.indexOf(mine), 1)
    applyPalette(worn.at(-1)?.palette)
  }
}

/**
 * Recolours the app with a fixed palette while the component is mounted, e.g. the escape rooms'
 * pages. A layout effect, so the page never flashes in the default colours first.
 */
export function usePalette(palette: ThemePalette) {
  useLayoutEffect(() => wear(palette), [palette])
}

/** Recolours the app for the party's theme while the component is mounted. */
export function useThemePalette(slug: string | undefined) {
  useEffect(() => {
    if (!slug) return
    let active = true
    let takeOff: (() => void) | undefined
    loadThemes()
      .then((themes) => {
        const palette = themes.find((t) => t.theme.slug === slug)?.theme.palette
        if (active && palette) takeOff = wear(palette)
      })
      .catch(() => {})
    return () => {
      active = false
      takeOff?.()
    }
  }, [slug])
}
