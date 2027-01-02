import { useLayoutEffect, useRef } from 'react'

/**
 * Fits what's inside to the height it has, for the TV layout: nobody scrolls a TV across a room (#129).
 *
 * Content a little taller than the screen is scaled down to fit. Below `min` it would be too small to read from the
 * sofa, so it stops shrinking there and the box scrolls instead, as a last resort. The phases keep their own lists
 * short on the TV (the newest clues, the latest secrets), so that should be rare.
 *
 * Content with room to spare is scaled up to fill the screen, as far as `max` (1, the default, means never): a party
 * reads it from across the room. It's laid out narrower first, so that it's exactly as wide as the screen once scaled,
 * and what's left over goes above and below it.
 *
 * It measures the content's natural height (a CSS transform doesn't change it) whenever either box resizes: a new
 * clue, a longer paragraph, a smaller window. The sizes are set on the elements themselves rather than through React
 * state, so they all change in the frame they were measured in: a width one frame ahead of its scale would show a page
 * that runs off the side. `data-fit` says what it did, for the tests.
 */
export function FitToScreen({ children, min = 0.6, max = 1, className = '' }: { children: React.ReactNode; min?: number; max?: number; className?: string }) {
  const outer = useRef<HTMLDivElement>(null)
  const footprint = useRef<HTMLDivElement>(null)
  const inner = useRef<HTMLDivElement>(null)

  // A layout effect, so the first frame is already the right size rather than flashing the full one.
  useLayoutEffect(() => {
    const box = outer.current
    const space = footprint.current
    const content = inner.current
    if (!box || !space || !content) return
    const heightAt = (scale: number) => {
      content.style.width = scale > 1 ? `${100 / scale}%` : ''
      return content.offsetHeight
    }
    const fit = () => {
      // Both heights are rounded to whole pixels but the layout isn't, so keep a pixel spare: otherwise the scaled
      // content can come out a fraction taller than its box, which clips the bottom of the last card.
      const room = box.clientHeight - 1
      const natural = heightAt(1)
      let scale = natural > room ? Math.max(min, room / natural) : 1
      if (natural < room && max > 1) {
        // Narrower text wraps onto more lines, so the height at a scale can't be worked out, only tried: halve the
        // range a few times until it's close enough.
        let [fits, tooBig] = heightAt(max) * max <= room ? [max, max] : [1, max]
        while (tooBig - fits > 0.02) {
          const middle = (fits + tooBig) / 2
          if (heightAt(middle) * middle <= room) fits = middle
          else tooBig = middle
        }
        scale = fits
      }
      const height = heightAt(scale) * scale
      content.style.transform = scale === 1 ? '' : `scale(${scale})`
      content.style.transformOrigin = scale > 1 ? 'top left' : 'top center'
      // The scaled content's footprint: a transform changes what you see but not the space it takes.
      space.style.height = `${height}px`
      // A little above the middle is where a page looks balanced.
      space.style.marginTop = max > 1 ? `${Math.max(0, Math.floor((room - height) * 0.4))}px` : ''
      box.dataset.fit = natural <= room ? 'fits' : scale > min ? 'scaled' : 'scrolls'
    }
    fit()
    const observer = new ResizeObserver(fit)
    observer.observe(box)
    observer.observe(content)
    return () => observer.disconnect()
  }, [min, max])

  return (
    <div ref={outer} className={`h-full min-h-0 overflow-x-hidden overflow-y-hidden data-[fit=scrolls]:overflow-y-auto ${className}`}>
      <div ref={footprint}>
        <div ref={inner}>{children}</div>
      </div>
    </div>
  )
}
