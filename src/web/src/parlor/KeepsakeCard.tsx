import type { KeepsakeView } from '../lib/types'
import { Sketch } from './Sketch'

/** A drawing or something someone said, with what it was about (#167). */
export function KeepsakeCard({ keepsake: k }: { keepsake: KeepsakeView }) {
  return (
    <figure className="flex h-full flex-col gap-3">
      <figcaption>
        <p className="text-xs text-muted">
          {k.icon} {k.game} · round {k.round}
        </p>
        <p className="font-semibold break-words">{k.title}</p>
      </figcaption>
      {k.drawing && <Sketch drawing={k.drawing} by={k.by} className="w-full" />}
      {k.text && <blockquote className="font-display text-2xl break-words">“{k.text}”</blockquote>}
      <p className="mt-auto text-sm text-muted">
        {k.drawing ? '✏️' : '💬'} {k.by}
        {k.foot && ` · ${k.foot}`}
      </p>
    </figure>
  )
}
