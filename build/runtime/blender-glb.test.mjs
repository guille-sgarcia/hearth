import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { assertBlenderExport } from './blender-glb.mjs'

const layout = JSON.parse(readFileSync(new URL('./placeholder-layout.json', import.meta.url), 'utf8'))
const meshDir = new URL('../assets/meshes/', import.meta.url)

function readMesh(name) {
  return readFileSync(new URL(name, meshDir))
}

test('placeholder meshes were exported by Blender', () => {
  const names = [layout.groundMesh, ...layout.content.map((prop) => prop.mesh)]
  assert.equal(new Set(names).size, names.length)
  for (const name of names) {
    const doc = assertBlenderExport(readMesh(name), name, name.replace(/\.glb$/, ''))
    assert.match(doc.asset.generator, /Blender/)
    assert.ok(doc.meshes.length >= 1)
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
  assert.throws(() => assertBlenderExport(Buffer.concat([header, padded]), 'handmade.glb', 'box'), /Blender/)
})
