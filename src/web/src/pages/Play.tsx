import { useEffect, useMemo, useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { PlayerScreen } from '../components/PlayerScreen'
import { UnsupportedGame } from '../components/UnsupportedGame'
import { WithTv } from '../components/WithTv'
import { EscapePhone } from '../escape/EscapePhone'
import { api } from '../lib/api'
import { seats } from '../lib/seats'
import { ParlorPhone } from '../parlor/ParlorPhone'
import { useThemePalette } from '../lib/theme'
import type { PartyInfo } from '../lib/types'

/** A guest's phone. Uses the seat token saved on this device when they joined. */
export default function Play() {
  const code = (useParams().code ?? '').toUpperCase()
  const navigate = useNavigate()
  // Read once: it comes as a new object every time, and that would fetch the party again after every render.
  const seat = useMemo(() => seats.mine(code), [code])
  const [party, setParty] = useState<PartyInfo>()
  // Only a mystery is played in its theme's colours; the other games have their own.
  useThemePalette(party?.kind === 'mystery' ? party.themeSlug : undefined)

  useEffect(() => {
    if (!seat) navigate(`/join/${code}`, { replace: true })
    else api.party(code).then(setParty, () => {})
  }, [seat, code, navigate])

  if (!seat) return null
  const leave = () => {
    seats.forget(code, seat.seatId)
    navigate(`/join/${code}`)
  }
  // Each kind of game has its own phone screen, so wait until we know which this is.
  if (!party) return <p className="p-8 text-center text-muted">Finding your seat…</p>
  const Phone = { mystery: PlayerScreen, escapeRoom: EscapePhone, parlor: ParlorPhone }[party.kind]
  if (!Phone) return <UnsupportedGame kind={party.kind} />
  return (
    <WithTv party={party} seat={seat}>
      <Phone code={code} token={seat.token} onLeave={leave} />
    </WithTv>
  )
}
