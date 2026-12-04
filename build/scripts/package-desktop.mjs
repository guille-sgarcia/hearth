import { spawnSync } from 'node:child_process'
import { closeSync, cpSync, existsSync, mkdirSync, openSync, readFileSync, readSync, rmSync, statSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import packager from '@electron/packager'
import { assertBlenderExport } from '../runtime/blender-glb.mjs'

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const repo = path.resolve(root, '..')
const ALLOWED = new Set(['darwin:arm64', 'win32:x64'])

function parseArgs(argv) {
  const args = { bundleOnly: false }
  for (let i = 2; i < argv.length; i += 1) {
    const token = argv[i]
    if (token === '--bundle-only') args.bundleOnly = true
    else if (token === '--platform') args.platform = argv[++i]
    else if (token === '--arch') args.arch = argv[++i]
    else throw new Error(`Unknown argument ${token}`)
  }
  return args
}

const PLACEHOLDER_MESHES = new Set([
  'ground-chunk.glb',
  'home-east.glb',
  'home-south.glb',
  'home-west.glb',
  'plaza.glb',
  'street-east.glb',
  'street-west.glb',
])

function neighborhoodModels() {
  const manifest = JSON.parse(readFileSync(path.join(repo, 'art', 'manifest.json'), 'utf8'))
  const files = manifest.files.filter((file) => file.endsWith('.glb'))
  const expected = ['public/models/person.glb', 'public/models/furniture.glb', 'public/models/cinder-lane.glb']
  if (files.join('|') !== expected.join('|')) {
    throw new Error(`Refusing to package a mesh list other than the Cinder Lane exports: ${files.join(', ')}`)
  }
  const generators = []
  for (const relative of files) {
    if (relative.includes('build/assets') || PLACEHOLDER_MESHES.has(path.basename(relative))) {
      throw new Error(`Refusing placeholder mesh ${relative}`)
    }
    const file = path.join(repo, relative)
    const doc = assertBlenderExport(readFileSync(file), relative)
    generators.push(`${relative}: ${doc.asset.generator}`)
  }
  return generators
}

function bundleNeighborhood() {
  const generators = neighborhoodModels()
  console.log(generators.join('\n'))
  // npm is a .cmd shim on Windows, which only a shell can start.
  const built = spawnSync('npm', ['run', 'build'], { cwd: repo, stdio: 'inherit', shell: process.platform === 'win32' })
  if (built.status !== 0) {
    const why = built.error ? built.error.message : `exit ${built.status}`
    throw new Error(`Neighborhood build failed (${why}). Run npm ci in the repository root first.`)
  }
  const dist = path.join(repo, 'dist')
  const renderer = path.join(root, 'renderer')
  rmSync(renderer, { recursive: true, force: true })
  mkdirSync(renderer, { recursive: true })
  cpSync(dist, renderer, { recursive: true })
  for (const name of ['cinder-lane.glb', 'person.glb', 'furniture.glb']) {
    const packed = path.join(renderer, 'models', name)
    if (!existsSync(packed)) throw new Error(`Built app is missing ${packed}`)
    if (PLACEHOLDER_MESHES.has(name)) throw new Error(`Refusing placeholder mesh ${name}`)
    assertBlenderExport(readFileSync(packed), packed)
  }
  console.log('Packaged renderer is the Cinder Lane build')
}

function binaryIn(appDir, platform) {
  if (platform === 'win32') return path.join(appDir, 'Hearth.exe')
  const nested = path.join(appDir, 'Hearth.app', 'Contents', 'MacOS', 'Hearth')
  if (existsSync(nested)) return nested
  return path.join(appDir, 'Contents', 'MacOS', 'Hearth')
}

function readAt(file, position, length) {
  const fd = openSync(file, 'r')
  try {
    const bytes = Buffer.alloc(length)
    const got = readSync(fd, bytes, 0, length, position)
    if (got < length) throw new Error(`${file} is shorter than ${position + length} bytes`)
    return bytes
  } finally {
    closeSync(fd)
  }
}

function assertMachOArm64(file) {
  const bytes = readAt(file, 0, 8)
  const magic = bytes.readUInt32LE(0)
  const cpu = bytes.readUInt32LE(4)
  if (magic !== 0xfeedfacf) throw new Error(`${file} is not 64-bit Mach-O (magic 0x${magic.toString(16)})`)
  if (cpu !== 0x0100000c) throw new Error(`${file} is not Apple Silicon arm64 (cputype 0x${cpu.toString(16)})`)
}

function assertTargetBinary(file, platform) {
  if (platform === 'win32') {
    const dos = readAt(file, 0, 64)
    if (dos[0] !== 0x4d || dos[1] !== 0x5a) throw new Error(`${file} is not a Windows executable`)
    const pe = dos.readUInt32LE(0x3c)
    const header = readAt(file, pe, 6)
    if (header.toString('ascii', 0, 4) !== 'PE\0\0') throw new Error(`${file} has no PE header`)
    const machine = header.readUInt16LE(4)
    if (machine !== 0x8664) throw new Error(`${file} is not x64 (machine 0x${machine.toString(16)})`)
    return 'PE x64'
  }
  assertMachOArm64(file)
  const framework = path.join(
    path.dirname(file),
    '..',
    'Frameworks',
    'Electron Framework.framework',
    'Versions',
    'A',
    'Electron Framework',
  )
  if (!existsSync(framework)) throw new Error(`Apple Silicon framework missing at ${framework}`)
  assertMachOArm64(framework)
  return 'Mach-O arm64'
}

const args = parseArgs(process.argv)
bundleNeighborhood()

if (args.bundleOnly) process.exit(0)
if (!args.platform || !args.arch) {
  throw new Error('Pass --platform darwin --arch arm64 or --platform win32 --arch x64')
}
const key = `${args.platform}:${args.arch}`
if (!ALLOWED.has(key)) {
  throw new Error(`Unsupported target ${key}. Ship darwin arm64 and win32 x64 only.`)
}

const apps = await packager({
  dir: root,
  name: 'Hearth',
  executableName: 'Hearth',
  platform: args.platform,
  arch: args.arch,
  out: path.join(root, 'out'),
  overwrite: true,
  asar: true,
  prune: true,
  appBundleId: 'com.hearth.desktop',
  ignore: [
    /^\/node_modules($|\/)/,
    /^\/out($|\/)/,
    /^\/runtime($|\/)/,
    /^\/scripts($|\/)/,
    /^\/assets($|\/)/,
    /^\/blender($|\/)/,
    /^\/README\.md$/,
  ],
})

if (!apps || apps.length !== 1) throw new Error(`Expected one packaged app, got ${JSON.stringify(apps)}`)
const binary = binaryIn(apps[0], args.platform)
if (!existsSync(binary)) throw new Error(`Packager did not write ${binary}`)
const kind = assertTargetBinary(binary, args.platform)
const size = statSync(binary).size
console.log(`Binary: ${binary}`)
console.log(`Format: ${kind}, ${size} bytes`)
const file = spawnSync('file', [binary], { encoding: 'utf8' })
if (file.stdout) process.stdout.write(file.stdout)
console.log('Packaged only. This host did not launch the target binary.')
