import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { assertBlenderExport } from './blender-glb.mjs'

const repo = new URL('../../', import.meta.url)
const manifest = JSON.parse(readFileSync(new URL('art/manifest.json', repo), 'utf8'))
const models = manifest.files.filter((file) => file.endsWith('.glb'))

test('the desktop package uses the Cinder Lane Blender exports', () => {
  assert.deepEqual(models, [
    'public/models/person.glb',
    'public/models/furniture.glb',
    'public/models/cinder-lane.glb',
  ])
  assert.equal(models.some((file) => file.includes('build/assets')), false)
  const city = assertBlenderExport(readFileSync(new URL('public/models/cinder-lane.glb', repo)), 'cinder-lane.glb')
  const chunks = city.nodes
    .filter((node) => node.extras?.hearth_kind === 'chunk')
    .map((node) => node.extras.hearth_chunk)
  assert.ok(chunks.includes('cinder-street'))
  assert.ok(chunks.includes('ash-house'))
  assert.ok(chunks.includes('cinder-green'))
  const bath = city.nodes.find((node) => node.name === 'AshYard.bird-bath')
  assert.ok(bath, 'the Ash House yard is missing its bird bath')
  assert.equal(bath.translation[1], 0, 'the bird bath base sits on the ground')
  const kit = assertBlenderExport(readFileSync(new URL('src/building/assets/bird-bath.glb', repo)), 'bird-bath.glb')
  const kitNames = new Set(kit.nodes.map((node) => node.name))
  assert.ok(kitNames.has('bird-bath.pedestal'))
  assert.ok(kitNames.has('bird-bath.basin'))
  for (const file of models) {
    const doc = assertBlenderExport(readFileSync(new URL(file, repo)), file)
    assert.match(doc.asset.generator, /Blender/)
  }
})

test('a glTF written without Blender is rejected', () => {
  const json = Buffer.from(JSON.stringify({ asset: { generator: 'handmade' }, meshes: [{ name: 'box' }] }))
  const pad = (4 - (json.length % 4)) % 4
  const padded = Buffer.concat([json, Buffer.alloc(pad, 0x20)])
  const header = Buffer.alloc(20)
  header.write('glTF', 0)
  header.writeUInt32LE(2, 4)
  header.writeUInt32LE(12 + 8 + padded.length, 8)
  header.writeUInt32LE(padded.length, 12)
  header.writeUInt32LE(0x4e4f534a, 16)
  assert.throws(() => assertBlenderExport(Buffer.concat([header, padded]), 'handmade.glb'), /Blender/)
})
