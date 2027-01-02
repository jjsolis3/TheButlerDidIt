import { Link } from 'react-router'
import { allows, describeAccess, gameName, gamesIn, trialLeft } from '../lib/access'
import type { AccessView, GameKind } from '../lib/types'

/**
 * On the host page: says when the chosen game isn't in the host's plan (before they fill the form
 * in), or how long their free trial has left. The server makes the same check when they create.
 */
export function AccessNotice({ access, game }: { access: AccessView | undefined; game: GameKind }) {
  if (!access) return null
  // Only some of the games, on purpose: then asking for more is up to the host, and to the admin who chose.
  const askForMore = access.payments ? '' : ' Ask them if you’d like this one too.'
  if (!allows(access, game))
    return (
      <div role="status" className="mb-6 rounded-xl border border-blood/50 bg-blood/10 p-4 text-sm">
        <p className="font-semibold">🔒 {gameName(game)} aren't in your plan.</p>
        <p className="mt-1 text-muted">
          {access.plan === 'free'
            ? `You have ${gamesIn(access).toLowerCase()}, free, from the site's admin.${askForMore}`
            : access.plan === 'trial'
              ? `The site's admin gave you a free trial of ${gamesIn(access).toLowerCase()}.${askForMore}`
              : describeAccess(access).detail}
        </p>
        {/* With payments on (#101) the way in is a plan, on the account page. */}
        <Link to={access.payments ? '/account#plans' : '/account'} className="mt-2 inline-block text-accent underline">
          {access.payments ? 'Choose a plan' : 'Your plan'}
        </Link>
      </div>
    )
  return access.plan === 'trial' && access.endsAt ? <p className="mb-6 text-sm text-muted">🎟️ Free trial: {trialLeft(access)}</p> : null
}
