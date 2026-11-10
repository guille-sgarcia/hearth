import { describe, expect, it } from 'vitest'
import { serializeCity } from '../src/index.ts'
import { arrangeNeighborhood } from '../src/neighborhood.ts'
import { afterBetrayal, colleagues, friendsVisit, renderShowcaseSvg, showcaseMap } from '../src/showcase.ts'

describe('neighborhood', () => {
  it('sends warm people to visit and sit on the same sofa', () => {
    const city = friendsVisit()
    const before = serializeCity(city)
    const scene = arrangeNeighborhood(city, showcaseMap(['ada', 'beck']))
    expect(serializeCity(city)).toBe(before)
    expect(scene.lines).toContain('ada visits beck at Cinder Court house')
    expect(scene.lines).toContain('ada sits with beck at Cinder Court house')
    expect(scene.avoidances).toEqual([])
    expect(scene.visits[0]?.reasons).toContain('affection')
    expect(scene.together[0]?.reasons).toContain('affection')
    const ada = scene.presence.find((row) => row.personId === 'ada')
    const beck = scene.presence.find((row) => row.personId === 'beck')
    expect(ada).toMatchObject({ placeId: 'beck-home', posture: 'visiting' })
    expect(beck).toMatchObject({ placeId: 'beck-home', posture: 'hosting' })
    expect(scene.seats.find((seat) => seat.personId === 'ada')?.beside).toContain('beck')
  })

  it('keeps the harmed person out of the visit and off the shared seat', () => {
    const scene = arrangeNeighborhood(afterBetrayal(), showcaseMap(['ada', 'beck']))
    expect(scene.lines).toContain('beck avoids ada')
    expect(scene.lines.some((line) => line.startsWith('ada visits') || line.startsWith('beck visits'))).toBe(false)
    expect(scene.together).toEqual([])
    expect(scene.presence.find((row) => row.personId === 'ada')?.placeId).toBe('ada-home')
    expect(scene.presence.find((row) => row.personId === 'beck')?.placeId).toBe('beck-home')
    expect(scene.avoidances[0]?.reasons).toContain('betrayal-scar')
  })

  it('seats colleagues together at work without a home visit', () => {
    const scene = arrangeNeighborhood(colleagues(), showcaseMap(['ada', 'beck']))
    expect(scene.visits).toEqual([])
    expect(scene.lines.some((line) => line.includes('sits with') && line.includes('Harbor desk'))).toBe(true)
    expect(scene.together[0]?.reasons).toContain('respect')
    expect(scene.presence.every((row) => row.placeId === 'harbor-desk' && row.posture === 'gathered')).toBe(true)
    expect(scene.seats.find((seat) => seat.personId === 'ada')?.beside).toContain('beck')
  })

  it('draws the three neighborhood readings into one picture', () => {
    const svg = renderShowcaseSvg()
    expect(svg).toContain('Who visits')
    expect(svg).toContain('Who avoids')
    expect(svg).toContain('Who sits together')
    expect(svg).toContain('data-visit="ada beck"')
    expect(svg).toContain('data-avoid="beck ada"')
    expect(svg).toContain('data-posture="visiting"')
    expect(svg).toContain('data-posture="gathered"')
    expect(svg).toContain('Harbor desk')
    expect(svg).toContain('Cinder Court house')
  })
})
