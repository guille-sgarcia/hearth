import { spawnSync } from 'node:child_process'
import { closeSync, copyFileSync, existsSync, mkdirSync, openSync, readFileSync, readSync, statSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import esbuild from 'esbuild'
import packager from '@electron/packager'
import { assertBlenderExport } from '../runtime/blender-glb.mjs'
import { assertStreamCity } from '../runtime/city-stream.mjs'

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

function layoutPath() {
  const published = path.join(repo, 'world', 'layout.json')
  if (existsSync(published)) return published
  return path.join(root, 'runtime', 'placeholder-layout.json')
}

function copyBlenderMeshes(layout) {
  const source = path.join(root, 'assets', 'meshes')
  const destination = path.join(root, 'renderer', 'meshes')
  mkdirSync(destination, { recursive: true })
  const names = [layout.groundMesh, ...layout.content.map((prop) => prop.mesh)]
  const generators = new Set()
  for (const name of names) {
    const file = path.join(source, name)
    if (!existsSync(file)) throw new Error(`Missing Blender mesh ${file}`)
    const doc = assertBlenderExport(readFileSync(file), name, name.replace(/\.glb$/, ''))
    generators.add(doc.asset.generator)
    copyFileSync(file, path.join(destination, name))
  }
  return [...generators]
}

function bundle(layoutFile, layout) {
  const renderer = path.join(root, 'renderer')
  mkdirSync(renderer, { recursive: true })
  copyFileSync(path.join(root, 'runtime', 'index.html'), path.join(renderer, 'index.html'))
  const generators = copyBlenderMeshes(layout)
  console.log(`Blender meshes: ${generators.join('; ')}`)
  return esbuild.build({
    entryPoints: [path.join(root, 'runtime', 'main.mjs')],
    bundle: true,
    format: 'iife',
    platform: 'browser',
    target: 'es2022',
    outfile: path.join(renderer, 'app.js'),
    alias: { '@hearth-layout': layoutFile },
    define: { 'process.env.NODE_ENV': '"production"' },
  })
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
const chosenLayout = layoutPath()
const layout = assertStreamCity(JSON.parse(readFileSync(chosenLayout, 'utf8')))
console.log(`Layout: ${chosenLayout} (placeholder=${Boolean(layout.placeholder)})`)
await bundle(chosenLayout, layout)
console.log('Bundled renderer to build/renderer')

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
