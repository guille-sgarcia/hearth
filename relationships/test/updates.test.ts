import { describe, expect, it } from 'vitest'
import { getBond, influenceOn } from '../src/index.ts'
import { at, blankCity, interact } from './helpers.ts'

describe('relationship updates', () => {
  it('starts strangers who will not accept or seek company', () => {
    const city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
    const ada = influenceOn(city, 'ada', 'beck', { placeId: 'kiln-market', situation: 'social' })
    expect(ada.met).toBe(false)
    expect(ada.label).toBe('stranger')
    expect(ada.acceptSocial).toBe(false)
    expect(ada.seekCompany).toBe(false)
    expect(ada.crossHousehold).toBe(true)
    expect(getBond(city, 'ada', 'beck')).toBeNull()
  })

  it('a greeting is not enough to accept, and a real talk is', () => {
    let city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
    const greeted = interact(city, 'kiln-market', 'ada', 'beck', 'greet', 101)
    expect(greeted.target.after.met).toBe(true)
    expect(greeted.target.after.acceptSocial).toBe(false)
    expect(getBond(greeted.city, 'beck', 'ada')).toMatchObject({
      affection: 21,
      trust: 25.5,
      familiarity: 4,
      meetingCount: 1,
    })

    city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
    const talked = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 110)
    expect(talked.target.before.acceptSocial).toBe(false)
    expect(talked.target.after.acceptSocial).toBe(true)
    expect(talked.target.after.seekCompany).toBe(false)
    expect(talked.target.after.label).toBe('friendly')
    expect(getBond(talked.city, 'ada', 'beck')).toMatchObject({
      affection: 40,
      trust: 39,
      respect: 39,
      familiarity: 10,
      resentment: 0,
      compatibility: 50,
      attraction: 18,
      firstMetPlaceId: 'kiln-market',
    })
    expect(getBond(talked.city, 'beck', 'ada')).toMatchObject({ affection: 40, trust: 39 })
  })

  it('a second talk makes them seek each other out', () => {
    let city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 110).city
    const second = interact(city, 'kiln-market', 'beck', 'ada', 'pleasant_talk', 140)
    expect(second.actor.after.seekCompany).toBe(true)
    expect(second.actor.after.label).toBe('close')
    expect(second.actor.after.reasons).toContain('familiarity-warmth')
    expect(getBond(second.city, 'ada', 'beck')?.familiarity).toBe(20)
  })

  it('an insult is directed, and a betrayal later makes the target avoid them', () => {
    let city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
    const insult = interact(city, 'kiln-market', 'ada', 'beck', 'insult', 110)
    const actorBond = getBond(insult.city, 'ada', 'beck')
    const targetBond = getBond(insult.city, 'beck', 'ada')
    expect(targetBond?.resentment).toBeGreaterThan(actorBond?.resentment ?? 0)
    expect(insult.target.after.willingness).toBeLessThan(insult.actor.after.willingness)
    expect(insult.target.after.acceptSocial).toBe(false)

    city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 110).city
    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 140).city
    const close = influenceOn(city, 'beck', 'ada')
    expect(close.seekCompany).toBe(true)
    const betrayal = interact(city, 'kiln-market', 'ada', 'beck', 'betray', 180)
    expect(betrayal.target.before.avoid).toBe(false)
    expect(betrayal.target.after.avoid).toBe(true)
    expect(betrayal.target.after.acceptSocial).toBe(false)
    expect(betrayal.target.after.seekCompany).toBe(false)
    expect(betrayal.target.after.label).toBe('strained')
    expect(betrayal.target.after.reasons).toContain('betrayal-scar')
    expect(betrayal.memory.note).toBe('Broke a promise at Kiln market')
    expect(betrayal.actor.after.avoid).toBe(false)
  })

  it('deep talk builds more trust than small talk, and apologies cut resentment', () => {
    const base = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
    const chat = interact(base, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 110)
    const deep = interact(base, 'kiln-market', 'ada', 'beck', 'deep_talk', 110)
    expect(getBond(deep.city, 'beck', 'ada')?.trust).toBeGreaterThan(getBond(chat.city, 'beck', 'ada')?.trust ?? 0)

    let city = interact(base, 'kiln-market', 'ada', 'beck', 'insult', 110).city
    const wounded = getBond(city, 'beck', 'ada')?.resentment ?? 0
    const apology = interact(city, 'kiln-market', 'ada', 'beck', 'apologize', 130)
    expect(getBond(apology.city, 'beck', 'ada')?.resentment).toBeLessThan(wounded)
    expect(apology.target.after.willingness).toBeGreaterThan(apology.target.before.willingness)
  })

  it('flirtation lands differently once they actually like each other', () => {
    let city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
    const unwanted = interact(city, 'kiln-market', 'ada', 'beck', 'flirt', 110)
    expect(unwanted.memory.note).toBe('Unwanted flirtation at Kiln market')
    expect(getBond(unwanted.city, 'beck', 'ada')?.resentment).toBeGreaterThan(0)
    expect(unwanted.target.after.willingness).toBeLessThan(unwanted.target.before.willingness)

    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 120).city
    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 150).city
    const welcome = interact(city, 'kiln-market', 'ada', 'beck', 'flirt', 180)
    expect(welcome.memory.valence).toBeGreaterThan(0)
    expect(getBond(welcome.city, 'beck', 'ada')?.attraction).toBeGreaterThan(
      getBond(city, 'beck', 'ada')?.attraction ?? 0,
    )
  })

  it('repeats the same meetings into the same graph', () => {
    const run = () => {
      let city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 90)
      city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 100).city
      city = interact(city, 'kiln-market', 'beck', 'ada', 'help', 130).city
      return influenceOn(city, 'ada', 'beck')
    }
    expect(run()).toEqual(run())
  })

  it('keeps feelings inside 0..100', () => {
    let city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 10)
    for (let minute = 20; minute < 50; minute += 1) {
      city = interact(city, 'kiln-market', 'ada', 'beck', 'compliment', minute).city
    }
    const bond = getBond(city, 'beck', 'ada')
    expect(bond?.affection).toBeLessThanOrEqual(100)
    expect(bond?.affection).toBeGreaterThan(80)
  })
})
