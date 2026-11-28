import { findBond, findPerson, requirePerson, requirePlace } from './city.ts'
import { influenceOn } from './behavior.ts'
import { CityRelationshipError } from './errors.ts'
import { introduced, jealousOf, latestRomanceMemory, marriedWith, romanticWith, snubbed, takingSpace } from './romance.ts'
import { isSharedPlaceKind } from './types.ts'
import type { CityRelationships, PlaceKind } from './types.ts'
import { round2 } from './num.ts'

/** Home visits need warmth. Sitting can also come from respect. Avoiding overrides both. */
export const NEIGHBORHOOD = {
  visitAffection: 55,
  visitTrust: 45,
  visitResentment: 20,
  welcomeAffection: 40,
  welcomeResentment: 25,
  sitMin: 40,
  /** A friend is invited on affection and trust. A colleague can be invited on respect. */
  inviteAffection: 40,
  inviteTrust: 35,
  inviteRespect: 55,
  inviteFamiliarity: 20,
  inviteRespectAffection: 25,
  /** An introduction is enough to invite someone a host does not know well yet. */
  introducedAffection: 30,
  introducedTrust: 30,
} as const

export interface NeighborhoodPlace {
  id: string
  name: string
  kind: PlaceKind
  x: number
  z: number
}

export interface SeatSpot {
  id: string
  placeId: string
  clusterId: string
  /** Neighbors differ by 1. Ends of a longer bench are not neighbors. */
  index: number
}

export interface NeighborhoodHome {
  personId: string
  placeId: string
}

export interface NeighborhoodMap {
  places: NeighborhoodPlace[]
  homes: NeighborhoodHome[]
  seats: SeatSpot[]
  /** When set, one hosted gathering replaces visits for the host and the invited guests. */
  gathering?: { hostId: string; placeId: string }
}

export type Posture = 'home' | 'hosting' | 'visiting' | 'gathered' | 'apart'

export interface Presence {
  personId: string
  placeId: string
  posture: Posture
}

export interface Visit {
  guestId: string
  hostId: string
  placeId: string
  reasons: string[]
}

export interface Avoidance {
  personId: string
  otherId: string
  reasons: string[]
}

export interface Seating {
  personId: string
  seatId: string
  placeId: string
  clusterId: string
  beside: string[]
}

export interface SittingTogether {
  a: string
  b: string
  placeId: string
  clusterId: string
  reasons: string[]
}

export interface RomancePair {
  a: string
  b: string
  placeId: string
  reasons: string[]
}

export interface Parting {
  actorId: string
  otherId: string
  resentment: number
}

export interface GatheringGuest {
  personId: string
  reasons: string[]
}

export interface GatheringExclusion {
  personId: string
  reasons: string[]
}

export interface HostedGathering {
  hostId: string
  placeId: string
  guests: GatheringGuest[]
  excluded: GatheringExclusion[]
}

export interface SharedHome {
  a: string
  b: string
  placeId: string
}

export interface Jealousy {
  personId: string
  otherId: string
}

export interface NeighborhoodScene {
  visits: Visit[]
  avoidances: Avoidance[]
  romances: RomancePair[]
  partings: Parting[]
  sharedHomes: SharedHome[]
  jealousies: Jealousy[]
  gathering: HostedGathering | null
  presence: Presence[]
  seats: Seating[]
  together: SittingTogether[]
  lines: string[]
}

interface SitRead {
  score: number
  reason: string
}

/**
 * Place everyone in the neighborhood from the relationship graph.
 * One person is in one place: visiting a home, sitting with someone in public,
 * or staying apart from a person they avoid.
 */
export function arrangeNeighborhood(city: CityRelationships, map: NeighborhoodMap): NeighborhoodScene {
  const people = validateMap(city, map)
  const homes = new Map(
    people.map((personId) => {
      const listed = map.homes.find((home) => home.personId === personId)?.placeId
      if (!listed) throw new CityRelationshipError('invalid-place', `${personId} has no home`)
      return [personId, homePlace(city, map, personId, listed)] as const
    }),
  )
  const avoidances = people.flatMap((personId) =>
    people
      .filter((otherId) => otherId !== personId && influenceOn(city, personId, otherId).avoid)
      .map((otherId) => ({
        personId,
        otherId,
        reasons: avoidReasons(city, personId, otherId),
      })),
  )
  const avoids = (personId: string, otherId: string) =>
    avoidances.some((row) => row.personId === personId && row.otherId === otherId)

  const gathering = map.gathering ? planGathering(city, map.gathering.hostId, map.gathering.placeId, people, map) : null
  const hostedIds = new Set<string>()
  if (gathering) {
    hostedIds.add(gathering.hostId)
    for (const guest of gathering.guests) hostedIds.add(guest.personId)
  }
  const visits = chooseVisits(
    city,
    people.filter((personId) => !hostedIds.has(personId)),
    homes,
    avoids,
  )
  const presence = new Map<string, Presence>()
  for (const personId of people) {
    const homeId = homes.get(personId)
    if (!homeId) throw new CityRelationshipError('invalid-place', `${personId} has no home`)
    presence.set(personId, { personId, placeId: homeId, posture: 'home' })
  }
  for (const visit of visits) {
    presence.set(visit.hostId, { personId: visit.hostId, placeId: visit.placeId, posture: 'hosting' })
    presence.set(visit.guestId, { personId: visit.guestId, placeId: visit.placeId, posture: 'visiting' })
  }

  const busy = new Set([...hostedIds, ...visits.flatMap((visit) => [visit.guestId, visit.hostId])])
  const gatherings = chooseGatherings(
    city,
    people.filter((personId) => !busy.has(personId)),
    map,
    avoids,
  )
  for (const gathering of gatherings) {
    for (const personId of gathering.personIds) {
      presence.set(personId, { personId, placeId: gathering.placeId, posture: 'gathered' })
    }
  }
  if (gathering) {
    for (const personId of hostedIds) {
      presence.set(personId, { personId, placeId: gathering.placeId, posture: 'gathered' })
    }
  }

  const seats: Seating[] = []
  const together: SittingTogether[] = []
  for (const place of map.places) {
    const here = people.filter((personId) => presence.get(personId)?.placeId === place.id)
    const placed = seatPeople(
      here,
      map.seats.filter((seat) => seat.placeId === place.id),
      (a, b) => readSit(city, a, b),
      (a, b) => avoids(a, b) || jealousOf(city, a, b),
    )
    for (const row of placed.seats) seats.push(row)
    together.push(...placed.together)
    for (const personId of placed.apart) {
      const current = presence.get(personId)
      if (current && here.length > 1) presence.set(personId, { ...current, posture: 'apart' })
    }
  }

  const scene: NeighborhoodScene = {
    visits: visits.sort(byGuest),
    avoidances: avoidances.sort((a, b) => a.personId.localeCompare(b.personId) || a.otherId.localeCompare(b.otherId)),
    romances: collectRomances(city, people, presence),
    partings: collectPartings(city, people),
    sharedHomes: collectSharedHomes(city, people, presence),
    jealousies: collectJealousies(city, people),
    gathering,
    presence: [...presence.values()].sort((a, b) => a.personId.localeCompare(b.personId)),
    seats: seats.sort((a, b) => a.placeId.localeCompare(b.placeId) || a.seatId.localeCompare(b.seatId)),
    together: together.sort((a, b) => a.a.localeCompare(b.a) || a.b.localeCompare(b.b)),
    lines: [],
  }
  scene.lines = describeScene(scene, map)
  return scene
}

export function describeScene(scene: NeighborhoodScene, map: NeighborhoodMap): string[] {
  const placeName = new Map(map.places.map((place) => [place.id, place.name]))
  const lines: string[] = []
  for (const visit of scene.visits) {
    lines.push(`${visit.guestId} visits ${visit.hostId} at ${placeName.get(visit.placeId) ?? visit.placeId}`)
  }
  for (const avoidance of scene.avoidances) {
    lines.push(`${avoidance.personId} avoids ${avoidance.otherId}`)
  }
  for (const pair of scene.together) {
    lines.push(`${pair.a} sits with ${pair.b} at ${placeName.get(pair.placeId) ?? pair.placeId}`)
  }
  for (const romance of scene.romances) {
    lines.push(`${romance.a} is romantic with ${romance.b} at ${placeName.get(romance.placeId) ?? romance.placeId}`)
  }
  for (const parting of scene.partings) {
    lines.push(`${parting.actorId} ended the romance with ${parting.otherId}`)
  }
  for (const home of scene.sharedHomes) {
    lines.push(`${home.a} lives with ${home.b} at ${placeName.get(home.placeId) ?? home.placeId}`)
  }
  for (const jealousy of scene.jealousies) {
    lines.push(`${jealousy.personId} is jealous of ${jealousy.otherId}`)
  }
  if (scene.gathering && scene.gathering.guests.length > 0) {
    const names = scene.gathering.guests.map((guest) => guest.personId)
    const list = names.length === 1 ? names[0] : `${names.slice(0, -1).join(', ')} and ${names[names.length - 1]}`
    const where = placeName.get(scene.gathering.placeId) ?? scene.gathering.placeId
    lines.push(`${scene.gathering.hostId} gathers ${list} at ${where}`)
  }
  return lines.sort()
}

export function renderNeighborhoodSvg(scene: NeighborhoodScene, map: NeighborhoodMap, title: string): string {
  const width = 640
  const height = 420
  const xs = map.places.map((place) => place.x)
  const zs = map.places.map((place) => place.z)
  const minX = Math.min(...xs) - 40
  const maxX = Math.max(...xs) + 40
  const minZ = Math.min(...zs) - 40
  const maxZ = Math.max(...zs) + 40
  const sx = (x: number) => ((x - minX) / Math.max(1, maxX - minX)) * (width - 48) + 24
  const sz = (z: number) => ((z - minZ) / Math.max(1, maxZ - minZ)) * (height - 78) + 46
  const seatById = new Map(map.seats.map((seat) => [seat.id, seat]))

  const parts: string[] = []
  parts.push(
    `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}" role="img">`,
  )
  parts.push(`<title>${escapeXml(title)}</title>`)
  parts.push(`<rect width="100%" height="100%" fill="#f4efe6"/>`)
  parts.push(`<text x="24" y="28" font-family="Georgia, serif" font-size="18" fill="#2c241c">${escapeXml(title)}</text>`)

  for (const place of map.places) {
    const x = sx(place.x)
    const y = sz(place.z)
    parts.push(
      `<g data-place="${escapeXml(place.id)}"><circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="46" fill="${placeFill(place.kind)}" stroke="#8a7560" stroke-width="1.5"/><text x="${x.toFixed(1)}" y="${(y - 28).toFixed(1)}" text-anchor="middle" font-family="Georgia, serif" font-size="11" fill="#3c3128">${escapeXml(place.name)}</text></g>`,
    )
  }

  for (const visit of scene.visits) {
    const home = map.homes.find((row) => row.personId === visit.guestId)
    const from = home ? map.places.find((place) => place.id === home.placeId) : undefined
    const to = map.places.find((place) => place.id === visit.placeId)
    if (!from || !to) continue
    parts.push(
      `<path data-visit="${escapeXml(visit.guestId)} ${escapeXml(visit.hostId)}" d="M ${sx(from.x).toFixed(1)} ${sz(from.z).toFixed(1)} L ${sx(to.x).toFixed(1)} ${sz(to.z).toFixed(1)}" fill="none" stroke="#2f6f62" stroke-width="2" stroke-dasharray="5 4"/>`,
    )
  }

  for (const row of scene.seats) {
    const place = map.places.find((item) => item.id === row.placeId)
    const spot = seatById.get(row.seatId)
    if (!place || !spot) continue
    const x = sx(place.x) + (spot.index - 0.5) * 16
    const y = sz(place.z) + 8
    const posture = scene.presence.find((item) => item.personId === row.personId)?.posture ?? 'home'
    parts.push(
      `<g data-person="${escapeXml(row.personId)}" data-posture="${posture}" data-beside="${escapeXml(row.beside.join(' '))}"><circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="9" fill="${personFill(posture)}" stroke="#2c241c" stroke-width="1"/><text x="${x.toFixed(1)}" y="${(y + 22).toFixed(1)}" text-anchor="middle" font-family="Georgia, serif" font-size="10" fill="#2c241c">${escapeXml(row.personId)}</text></g>`,
    )
  }

  const seated = new Set(scene.seats.map((row) => row.personId))
  for (const row of scene.presence) {
    if (seated.has(row.personId)) continue
    const place = map.places.find((item) => item.id === row.placeId)
    if (!place) continue
    const x = sx(place.x)
    const y = sz(place.z) + (row.posture === 'apart' ? 24 : 6)
    parts.push(
      `<g data-person="${escapeXml(row.personId)}" data-posture="${row.posture}"><circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="9" fill="${personFill(row.posture)}" stroke="#2c241c" stroke-width="1"/><text x="${x.toFixed(1)}" y="${(y + 22).toFixed(1)}" text-anchor="middle" font-family="Georgia, serif" font-size="10" fill="#2c241c">${escapeXml(row.personId)}</text></g>`,
    )
  }

  scene.avoidances.forEach((avoidance, index) => {
    parts.push(
      `<text data-avoid="${escapeXml(avoidance.personId)} ${escapeXml(avoidance.otherId)}" x="24" y="${height - 16 - index * 14}" font-family="Georgia, serif" font-size="11" fill="#8a3d32">${escapeXml(avoidance.personId)} avoids ${escapeXml(avoidance.otherId)}</text>`,
    )
  })
  scene.romances.forEach((romance, index) => {
    parts.push(
      `<text data-romance="${escapeXml(romance.a)} ${escapeXml(romance.b)}" x="24" y="${46 + index * 14}" font-family="Georgia, serif" font-size="11" fill="#8a3d55">${escapeXml(romance.a)} is romantic with ${escapeXml(romance.b)}</text>`,
    )
  })
  scene.sharedHomes.forEach((home, index) => {
    parts.push(
      `<text data-lives="${escapeXml(home.a)} ${escapeXml(home.b)}" x="24" y="${64 + index * 14}" font-family="Georgia, serif" font-size="11" fill="#6a4a2a">${escapeXml(home.a)} lives with ${escapeXml(home.b)}</text>`,
    )
  })
  scene.jealousies.forEach((jealousy, index) => {
    parts.push(
      `<text data-jealous="${escapeXml(jealousy.personId)} ${escapeXml(jealousy.otherId)}" x="220" y="${64 + index * 14}" font-family="Georgia, serif" font-size="11" fill="#8a3d32">${escapeXml(jealousy.personId)} is jealous of ${escapeXml(jealousy.otherId)}</text>`,
    )
  })
  scene.partings.forEach((parting, index) => {
    parts.push(
      `<text data-parting="${escapeXml(parting.actorId)} ${escapeXml(parting.otherId)}" x="24" y="${height - 32 - index * 14}" font-family="Georgia, serif" font-size="11" fill="#8a3d32">${escapeXml(parting.actorId)} ended the romance with ${escapeXml(parting.otherId)}</text>`,
    )
  })
  if (scene.gathering && scene.gathering.guests.length > 0) {
    const ids = [scene.gathering.hostId, ...scene.gathering.guests.map((guest) => guest.personId)].sort()
    parts.push(
      `<text data-gather="${escapeXml(ids.join(' '))}" x="24" y="${height - 16}" font-family="Georgia, serif" font-size="11" fill="#3d6f8a">${escapeXml(scene.gathering.hostId)} gathers ${escapeXml(scene.gathering.guests.map((guest) => guest.personId).join(', '))}</text>`,
    )
  }
  parts.push(`</svg>`)
  return parts.join('')
}

function chooseVisits(
  city: CityRelationships,
  people: string[],
  homes: Map<string, string>,
  avoids: (personId: string, otherId: string) => boolean,
): Visit[] {
  const candidates: (Visit & { score: number })[] = []
  for (const guestId of people) {
    for (const hostId of people) {
      if (guestId === hostId) continue
      if (livingTogether(city, guestId, hostId)) continue
      if (snubbed(city, guestId, hostId) || takingSpace(city, guestId, hostId)) continue
      if (avoids(guestId, hostId) || avoids(hostId, guestId)) continue
      const guestBond = findBond(city, guestId, hostId)
      const hostBond = findBond(city, hostId, guestId)
      const hostView = influenceOn(city, hostId, guestId)
      if (!guestBond || !hostBond || !hostView.acceptSocial) continue
      if (
        guestBond.affection < NEIGHBORHOOD.visitAffection ||
        guestBond.trust < NEIGHBORHOOD.visitTrust ||
        guestBond.resentment >= NEIGHBORHOOD.visitResentment
      ) {
        continue
      }
      if (
        hostBond.affection < NEIGHBORHOOD.welcomeAffection ||
        hostBond.resentment >= NEIGHBORHOOD.welcomeResentment
      ) {
        continue
      }
      const placeId = homes.get(hostId)
      if (!placeId) continue
      const reasons = [...new Set([sitReason(guestBond), sitReason(hostBond)])]
      if (romanticWith(city, guestId, hostId)) reasons.push('attraction')
      reasons.sort()
      candidates.push({
        guestId,
        hostId,
        placeId,
        reasons,
        score: round2(guestBond.affection + hostBond.affection + guestBond.trust * 0.25),
      })
    }
  }
  candidates.sort(
    (a, b) => b.score - a.score || a.guestId.localeCompare(b.guestId) || a.hostId.localeCompare(b.hostId),
  )
  const role = new Map<string, 'guest' | 'host'>()
  const chosen: Visit[] = []
  for (const visit of candidates) {
    if (role.has(visit.guestId) || role.has(visit.hostId)) continue
    role.set(visit.guestId, 'guest')
    role.set(visit.hostId, 'host')
    chosen.push({ guestId: visit.guestId, hostId: visit.hostId, placeId: visit.placeId, reasons: visit.reasons })
  }
  return chosen
}

/**
 * One gathering. The guest list is whoever the host's bonds actually welcome:
 * affection and trust, respect from shared work, or an ongoing romance.
 * Strangers, people they avoid, and people carrying a grudge stay off the list.
 */
export function planGathering(
  city: CityRelationships,
  hostId: string,
  placeId: string,
  people: string[],
  map?: NeighborhoodMap,
): HostedGathering {
  requirePerson(city, hostId)
  requirePlace(city, placeId)
  if (!people.includes(hostId)) {
    throw new CityRelationshipError('invalid-place', `${hostId} is not in this neighborhood`)
  }
  if (map) {
    const place = map.places.find((item) => item.id === placeId)
    if (!place) throw new CityRelationshipError('unknown-place', `No place ${placeId}`)
    if (place.kind === 'residence') {
      const home = map.homes.find((item) => item.personId === hostId)
      if (home?.placeId !== placeId) {
        throw new CityRelationshipError('invalid-place', `${hostId} cannot host a gathering at ${placeId}`)
      }
    }
  }
  const guests: GatheringGuest[] = []
  const excluded: GatheringExclusion[] = []
  for (const personId of [...people].sort()) {
    if (personId === hostId) continue
    const read = inviteRead(city, hostId, personId)
    if (read.invited) guests.push({ personId, reasons: read.reasons })
    else excluded.push({ personId, reasons: read.reasons })
  }
  return { hostId, placeId, guests, excluded }
}

function inviteRead(city: CityRelationships, hostId: string, guestId: string): { invited: boolean; reasons: string[] } {
  const hostView = influenceOn(city, hostId, guestId)
  const guestView = influenceOn(city, guestId, hostId)
  if (!hostView.met || !guestView.met) return { invited: false, reasons: ['never-met'] }
  const hostBond = findBond(city, hostId, guestId)
  const guestBond = findBond(city, guestId, hostId)
  const blocked: string[] = []
  if (hostView.avoid || guestView.avoid) blocked.push('avoid')
  if (snubbed(city, hostId, guestId)) blocked.push('snub')
  if (
    (hostBond?.resentment ?? 0) >= NEIGHBORHOOD.welcomeResentment ||
    (guestBond?.resentment ?? 0) >= NEIGHBORHOOD.welcomeResentment
  ) {
    blocked.push('resentment')
  }
  if (blocked.length > 0 || !hostBond) return { invited: false, reasons: blocked.sort() }
  const reasons: string[] = []
  if (romanticWith(city, hostId, guestId)) reasons.push('attraction')
  if (
    hostBond.affection >= NEIGHBORHOOD.inviteAffection &&
    hostBond.trust >= NEIGHBORHOOD.inviteTrust &&
    hostBond.resentment < NEIGHBORHOOD.visitResentment
  ) {
    reasons.push('affection')
  }
  if (
    introduced(city, hostId, guestId) &&
    hostBond.affection >= NEIGHBORHOOD.introducedAffection &&
    hostBond.trust >= NEIGHBORHOOD.introducedTrust &&
    hostBond.resentment < NEIGHBORHOOD.visitResentment
  ) {
    reasons.push('introduced')
  }
  if (
    hostBond.respect >= NEIGHBORHOOD.inviteRespect &&
    hostBond.familiarity >= NEIGHBORHOOD.inviteFamiliarity &&
    hostBond.affection >= NEIGHBORHOOD.inviteRespectAffection &&
    hostBond.resentment < NEIGHBORHOOD.visitResentment
  ) {
    reasons.push('respect')
  }
  if (reasons.length === 0) return { invited: false, reasons: ['not-close'] }
  return { invited: true, reasons: [...new Set(reasons)].sort() }
}

function collectRomances(city: CityRelationships, people: string[], presence: Map<string, Presence>): RomancePair[] {
  const rows: RomancePair[] = []
  for (let i = 0; i < people.length; i += 1) {
    for (let j = i + 1; j < people.length; j += 1) {
      const a = people[i]
      const b = people[j]
      if (!a || !b || !romanticWith(city, a, b)) continue
      const left = presence.get(a)
      const right = presence.get(b)
      if (!left || !right || left.placeId !== right.placeId) continue
      const bond = findBond(city, a, b)
      const reasons = ['attraction']
      if (bond && bond.affection >= NEIGHBORHOOD.welcomeAffection) reasons.push('affection')
      if (bond && bond.trust >= NEIGHBORHOOD.visitTrust) reasons.push('trust')
      rows.push({ a, b, placeId: left.placeId, reasons: reasons.sort() })
    }
  }
  return rows.sort((left, right) => left.a.localeCompare(right.a) || left.b.localeCompare(right.b))
}

function livingTogether(city: CityRelationships, a: string, b: string): boolean {
  if (!marriedWith(city, a, b)) return false
  const left = findPerson(city, a)
  const right = findPerson(city, b)
  return left !== undefined && right !== undefined && left.householdId === right.householdId
}

/** A married couple uses the residence of the household they moved into. */
function homePlace(city: CityRelationships, map: NeighborhoodMap, personId: string, listed: string): string {
  const person = requirePerson(city, personId)
  const spouse = map.homes.some((home) => home.personId !== personId && livingTogether(city, personId, home.personId))
  if (!spouse) return listed
  const residence = city.places.find(
    (place) =>
      place.kind === 'residence' &&
      place.householdId === person.householdId &&
      map.places.some((item) => item.id === place.id),
  )
  return residence?.id ?? listed
}

function collectSharedHomes(city: CityRelationships, people: string[], presence: Map<string, Presence>): SharedHome[] {
  const rows: SharedHome[] = []
  for (let i = 0; i < people.length; i += 1) {
    for (let j = i + 1; j < people.length; j += 1) {
      const a = people[i]
      const b = people[j]
      if (!a || !b || !livingTogether(city, a, b)) continue
      const left = presence.get(a)
      const right = presence.get(b)
      if (!left || !right || left.placeId !== right.placeId) continue
      if (left.posture === 'visiting' || right.posture === 'visiting') continue
      rows.push({ a, b, placeId: left.placeId })
    }
  }
  return rows.sort((left, right) => left.a.localeCompare(right.a) || left.b.localeCompare(right.b))
}

function collectJealousies(city: CityRelationships, people: string[]): Jealousy[] {
  const rows: Jealousy[] = []
  for (let i = 0; i < people.length; i += 1) {
    for (let j = i + 1; j < people.length; j += 1) {
      const a = people[i]
      const b = people[j]
      if (!a || !b || !jealousOf(city, a, b)) continue
      const memory = city.memories
        .filter(
          (entry) =>
            entry.kind === 'jealousy' &&
            ((entry.participantA === a && entry.participantB === b) || (entry.participantA === b && entry.participantB === a)),
        )
        .sort((left, right) => right.simSeconds - left.simSeconds || right.id.localeCompare(left.id))[0]
      if (!memory) continue
      const otherId = memory.actorId === a ? b : a
      rows.push({ personId: memory.actorId, otherId })
    }
  }
  return rows.sort((left, right) => left.personId.localeCompare(right.personId) || left.otherId.localeCompare(right.otherId))
}

function collectPartings(city: CityRelationships, people: string[]): Parting[] {
  const rows: Parting[] = []
  for (let i = 0; i < people.length; i += 1) {
    for (let j = i + 1; j < people.length; j += 1) {
      const a = people[i]
      const b = people[j]
      if (!a || !b) continue
      const latest = latestRomanceMemory(city, a, b)
      if (!latest || latest.kind !== 'breakup') continue
      const otherId = latest.actorId === a ? b : a
      rows.push({
        actorId: latest.actorId,
        otherId,
        resentment: findBond(city, otherId, latest.actorId)?.resentment ?? 0,
      })
    }
  }
  return rows.sort((left, right) => left.actorId.localeCompare(right.actorId) || left.otherId.localeCompare(right.otherId))
}

function chooseGatherings(
  city: CityRelationships,
  free: string[],
  map: NeighborhoodMap,
  avoids: (personId: string, otherId: string) => boolean,
): { placeId: string; personIds: string[] }[] {
  const pairs: { a: string; b: string; placeId: string; score: number }[] = []
  for (let i = 0; i < free.length; i += 1) {
    for (let j = i + 1; j < free.length; j += 1) {
      const a = free[i]
      const b = free[j]
      if (!a || !b || avoids(a, b) || avoids(b, a) || jealousOf(city, a, b) || livingTogether(city, a, b)) continue
      const left = readSit(city, a, b)
      const right = readSit(city, b, a)
      const score = Math.min(left.score, right.score)
      if (score < NEIGHBORHOOD.sitMin) continue
      const placeId = gatherPlace(city, a, b, map)
      if (!placeId) continue
      pairs.push({ a, b, placeId, score })
    }
  }
  pairs.sort((a, b) => b.score - a.score || a.a.localeCompare(b.a) || a.b.localeCompare(b.b))
  const assigned = new Map<string, string>()
  for (const pair of pairs) {
    const left = assigned.get(pair.a)
    const right = assigned.get(pair.b)
    if (left && right) continue
    if (left && left !== pair.placeId) continue
    if (right && right !== pair.placeId) continue
    const crowd = [...assigned.entries()].filter(([, placeId]) => placeId === pair.placeId).map(([id]) => id)
    if (crowd.some((personId) => avoids(pair.a, personId) || avoids(personId, pair.a) || avoids(pair.b, personId) || avoids(personId, pair.b))) {
      continue
    }
    assigned.set(pair.a, pair.placeId)
    assigned.set(pair.b, pair.placeId)
  }
  const groups = new Map<string, string[]>()
  for (const [personId, placeId] of assigned) {
    const list = groups.get(placeId) ?? []
    list.push(personId)
    groups.set(placeId, list)
  }
  return [...groups.entries()]
    .map(([placeId, personIds]) => ({ placeId, personIds: personIds.sort() }))
    .sort((a, b) => a.placeId.localeCompare(b.placeId))
}

function gatherPlace(city: CityRelationships, a: string, b: string, map: NeighborhoodMap): string | null {
  const bond = findBond(city, a, b)
  if (!bond) return null
  const last = map.places.find((place) => place.id === bond.lastMetPlaceId)
  if (last && isSharedPlaceKind(last.kind) && map.seats.some((seat) => seat.placeId === last.id)) return last.id
  const park = map.places.find((place) => place.kind === 'park' && map.seats.some((seat) => seat.placeId === place.id))
  return park?.id ?? null
}

function seatPeople(
  people: string[],
  seats: SeatSpot[],
  read: (a: string, b: string) => SitRead,
  avoids: (a: string, b: string) => boolean,
): { seats: Seating[]; together: SittingTogether[]; apart: string[] } {
  const clusters = new Map<string, SeatSpot[]>()
  for (const seat of [...seats].sort((a, b) => a.clusterId.localeCompare(b.clusterId) || a.index - b.index)) {
    const list = clusters.get(seat.clusterId) ?? []
    list.push(seat)
    clusters.set(seat.clusterId, list)
  }
  const occupied = new Set<string>()
  const seatOf = new Map<string, SeatSpot>()
  const unseated = new Set([...people].sort())

  const pairs: { a: string; b: string; score: number; reason: string; avoid: boolean }[] = []
  const ids = [...unseated]
  for (let i = 0; i < ids.length; i += 1) {
    for (let j = i + 1; j < ids.length; j += 1) {
      const a = ids[i]
      const b = ids[j]
      if (!a || !b) continue
      const left = read(a, b)
      const right = read(b, a)
      pairs.push({
        a,
        b,
        score: Math.min(left.score, right.score),
        reason: left.score <= right.score ? left.reason : right.reason,
        avoid: avoids(a, b) || avoids(b, a),
      })
    }
  }
  pairs.sort((a, b) => b.score - a.score || a.a.localeCompare(b.a) || a.b.localeCompare(b.b))

  const placePair = (a: string, b: string) => {
    const spot = freeAdjacent(clusters, occupied)
    if (!spot) return false
    occupied.add(spot.left.id)
    occupied.add(spot.right.id)
    seatOf.set(a, spot.left)
    seatOf.set(b, spot.right)
    unseated.delete(a)
    unseated.delete(b)
    return true
  }

  for (const pair of pairs) {
    if (pair.avoid || pair.score < NEIGHBORHOOD.sitMin) continue
    if (unseated.has(pair.a) && unseated.has(pair.b)) placePair(pair.a, pair.b)
  }

  for (const personId of [...unseated]) {
    const seat = freeSeatAwayFrom(personId, clusters, occupied, seatOf, avoids)
    if (!seat) continue
    occupied.add(seat.id)
    seatOf.set(personId, seat)
    unseated.delete(personId)
  }

  const seating: Seating[] = []
  for (const [personId, seat] of seatOf) {
    const beside = [...seatOf.entries()]
      .filter(([otherId, other]) => otherId !== personId && other.clusterId === seat.clusterId && Math.abs(other.index - seat.index) === 1)
      .map(([otherId]) => otherId)
      .sort()
    seating.push({ personId, seatId: seat.id, placeId: seat.placeId, clusterId: seat.clusterId, beside })
  }
  const together: SittingTogether[] = []
  const seen = new Set<string>()
  for (const row of seating) {
    for (const otherId of row.beside) {
      const [a, b] = row.personId < otherId ? [row.personId, otherId] : [otherId, row.personId]
      const key = `${a}\0${b}`
      if (seen.has(key)) continue
      seen.add(key)
      const left = read(a, b)
      const right = read(b, a)
      together.push({
        a,
        b,
        placeId: row.placeId,
        clusterId: row.clusterId,
        reasons: [...new Set([left.reason, right.reason])].sort(),
      })
    }
  }
  return { seats: seating, together, apart: [...unseated].sort() }
}

function freeAdjacent(
  clusters: Map<string, SeatSpot[]>,
  occupied: Set<string>,
): { left: SeatSpot; right: SeatSpot } | null {
  const groups = [...clusters.entries()].sort((a, b) => a[0].localeCompare(b[0]))
  for (const [, seats] of groups) {
    for (let i = 0; i < seats.length - 1; i += 1) {
      const left = seats[i]
      const right = seats[i + 1]
      if (!left || !right) continue
      if (right.index !== left.index + 1) continue
      if (occupied.has(left.id) || occupied.has(right.id)) continue
      return { left, right }
    }
  }
  return null
}

function freeSeatAwayFrom(
  personId: string,
  clusters: Map<string, SeatSpot[]>,
  occupied: Set<string>,
  seatOf: Map<string, SeatSpot>,
  avoids: (a: string, b: string) => boolean,
): SeatSpot | null {
  const avoidedClusters = new Set<string>()
  for (const [otherId, seat] of seatOf) {
    if (avoids(personId, otherId) || avoids(otherId, personId)) avoidedClusters.add(seat.clusterId)
  }
  const seats = [...clusters.values()]
    .flat()
    .filter((seat) => !occupied.has(seat.id))
    .sort((a, b) => a.clusterId.localeCompare(b.clusterId) || a.index - b.index)
  return seats.find((seat) => !avoidedClusters.has(seat.clusterId)) ?? seats.find((seat) => !adjacentToAvoid(personId, seat, seatOf, avoids)) ?? null
}

function adjacentToAvoid(
  personId: string,
  seat: SeatSpot,
  seatOf: Map<string, SeatSpot>,
  avoids: (a: string, b: string) => boolean,
): boolean {
  for (const [otherId, other] of seatOf) {
    if (other.clusterId !== seat.clusterId || Math.abs(other.index - seat.index) !== 1) continue
    if (avoids(personId, otherId) || avoids(otherId, personId)) return true
  }
  return false
}

function readSit(city: CityRelationships, personId: string, otherId: string): SitRead {
  const view = influenceOn(city, personId, otherId)
  const bond = findBond(city, personId, otherId)
  if (jealousOf(city, personId, otherId)) return { score: -1, reason: 'jealousy' }
  if (!view.met || view.avoid || !bond) return { score: -1, reason: view.avoid ? 'avoid' : 'unmet' }
  const weighted = [
    ['affection', bond.affection * 0.34],
    ['trust', bond.trust * 0.2],
    ['respect', bond.respect * 0.22],
    ['familiarity', bond.familiarity * 0.1],
    ['attraction', bond.attraction * 0.08],
    ['compatibility', bond.compatibility * 0.06],
  ] as const
  const score = round2(weighted.reduce((sum, [, value]) => sum + value, 0) - bond.resentment * 0.55)
  const top = [...weighted].sort((a, b) => b[1] - a[1])[0]
  return { score, reason: bond.resentment >= 35 ? 'resentment' : (top?.[0] ?? 'affection') }
}

function sitReason(bond: { affection: number; trust: number; respect: number; familiarity: number }): string {
  const ranked = [
    ['affection', bond.affection],
    ['trust', bond.trust],
    ['respect', bond.respect],
    ['familiarity', bond.familiarity],
  ].sort((a, b) => Number(b[1]) - Number(a[1]))
  return String(ranked[0]?.[0] ?? 'affection')
}

function avoidReasons(city: CityRelationships, personId: string, otherId: string): string[] {
  const view = influenceOn(city, personId, otherId)
  const reasons = view.reasons.filter((reason) => reason === 'betrayal-scar' || reason === 'resentment' || reason.startsWith('memory:'))
  if (reasons.length === 0) reasons.push('avoid')
  return [...new Set(reasons)].sort()
}

function validateMap(city: CityRelationships, map: NeighborhoodMap): string[] {
  if (!map || !Array.isArray(map.places) || !Array.isArray(map.homes) || !Array.isArray(map.seats)) {
    throw new CityRelationshipError('invalid-place', 'A neighborhood map needs places, homes, and seats')
  }
  const placeIds = new Set<string>()
  for (const place of map.places) {
    if (placeIds.has(place.id)) throw new CityRelationshipError('duplicate', `Duplicate place ${place.id}`)
    placeIds.add(place.id)
    if (!Number.isFinite(place.x) || !Number.isFinite(place.z)) {
      throw new CityRelationshipError('invalid-place', `${place.id} needs a position on the city plane`)
    }
  }
  const people: string[] = []
  for (const home of map.homes) {
    if (people.includes(home.personId)) throw new CityRelationshipError('duplicate', `Duplicate home for ${home.personId}`)
    requirePerson(city, home.personId)
    if (!placeIds.has(home.placeId)) throw new CityRelationshipError('unknown-place', `No place ${home.placeId}`)
    const place = map.places.find((item) => item.id === home.placeId)
    if (place?.kind !== 'residence') {
      throw new CityRelationshipError('invalid-place', `${home.personId} lives at ${home.placeId}, which is not a residence`)
    }
    people.push(home.personId)
  }
  const seatIds = new Set<string>()
  for (const seat of map.seats) {
    if (seatIds.has(seat.id)) throw new CityRelationshipError('duplicate', `Duplicate seat ${seat.id}`)
    seatIds.add(seat.id)
    if (!placeIds.has(seat.placeId)) throw new CityRelationshipError('unknown-place', `No place ${seat.placeId}`)
    if (!Number.isInteger(seat.index) || seat.index < 0) {
      throw new CityRelationshipError('invalid-place', `Seat ${seat.id} needs a non-negative index`)
    }
  }
  return people.sort()
}

function byGuest(a: Visit, b: Visit): number {
  return a.guestId.localeCompare(b.guestId) || a.hostId.localeCompare(b.hostId)
}

function placeFill(kind: PlaceKind): string {
  if (kind === 'residence') return '#f3e2c8'
  if (kind === 'workplace') return '#d5e2ea'
  if (kind === 'shop') return '#ead9bf'
  return '#d7e6d4'
}

function personFill(posture: Posture): string {
  if (posture === 'visiting') return '#2f6f62'
  if (posture === 'hosting') return '#e0a15a'
  if (posture === 'gathered') return '#3d6f8a'
  if (posture === 'apart') return '#8a3d32'
  return '#c4b39a'
}

function escapeXml(value: string): string {
  return value
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;')
}
