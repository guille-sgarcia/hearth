import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { propsInChunk, streamCityChunks } from './city-stream.mjs'

const layout = JSON.parse(readFileSync(new URL('./placeholder-layout.json', import.meta.url), 'utf8'))

function ids(chunks) {
  return chunks.map((chunk) => chunk.id)
}

test('placeholder layout is one streaming city', () => {
  const atOrigin = streamCityChunks({ focus: { x: 0, y: 0, z: 0 }, layout })
  assert.equal(atOrigin.length, 13)
  assert.ok(ids(atOrigin).includes('chunk-0-0'))
  assert.ok(ids(atOrigin).includes('chunk--1--1'))
  assert.equal(ids(atOrigin).includes('chunk-3-0'), false)
  assert.deepEqual(atOrigin, streamCityChunks({ focus: { x: 0, y: 0, z: 0 }, layout }))
})

test('walking streams a different chunk set instead of switching scenes', () => {
  const home = ids(streamCityChunks({ focus: { x: 0, z: 0 }, layout }))
  const east = ids(streamCityChunks({ focus: { x: 3 * layout.chunkSize + 1, z: 0 }, layout }))
  assert.equal(home.includes('chunk-0-0'), true)
  assert.equal(east.includes('chunk-0-0'), false)
  assert.equal(east.includes('chunk-3-0'), true)
  assert.equal(east.includes('chunk-4-0'), false)
})

test('outside the city streams nothing rather than opening another scene', () => {
  const outside = streamCityChunks({ focus: { x: 10000, z: -8000 }, layout })
  assert.deepEqual(outside, [])
})

test('street, homes, and plaza stay in their chunks of the same city', () => {
  assert.deepEqual(propsInChunk(layout, 0, 0).map((prop) => prop.id), ['street-east', 'home-east'])
  assert.deepEqual(propsInChunk(layout, -1, 0).map((prop) => prop.id), ['street-west', 'home-west'])
  assert.deepEqual(propsInChunk(layout, 0, -1).map((prop) => prop.id), ['home-south'])
  assert.deepEqual(propsInChunk(layout, -1, -1).map((prop) => prop.id), ['plaza'])
})

test('every streamed mesh is a Blender glb name', () => {
  assert.equal(layout.groundMesh, 'ground-chunk.glb')
  for (const prop of layout.content) assert.match(prop.mesh, /^[a-z0-9-]+\.glb$/)
  assert.throws(
    () => propsInChunk({ ...layout, content: [{ ...layout.content[0], mesh: 'house.fbx' }] }, -1, 0),
    /Blender \.glb/,
  )
  assert.throws(() => streamCityChunks({ focus: { x: 0, z: 0 }, layout: { ...layout, groundMesh: 'ground.obj' } }), /groundMesh/)
})

test('a lot loader is rejected', () => {
  assert.throws(
    () => streamCityChunks({ focus: { x: 0, z: 0 }, layout: { ...layout, mode: 'lot-loader' } }),
    /streaming city/,
  )
  assert.throws(
    () => streamCityChunks({ focus: { x: 0, z: 0 }, layout: { ...layout, lotScenes: ['house'] } }),
    /lotScenes/,
  )
  assert.throws(
    () =>
      propsInChunk(
        { ...layout, content: [{ id: 'secret', kind: 'building', x: 0, z: 0, w: 1, d: 1, scene: 'lot.tscn' }] },
        0,
        0,
      ),
    /scene/,
  )
})
