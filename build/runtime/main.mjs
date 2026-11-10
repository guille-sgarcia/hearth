import * as THREE from 'three'
import layout from '@hearth-layout'
import { propsInChunk, streamCityChunks } from './city-stream.mjs'

const status = document.querySelector('#status')
const resident = new Map()
const materials = new Map()
const keys = new Set()
const yawPitch = { yaw: 0.4, pitch: -0.28 }
const walker = new THREE.Vector3(0, 0, 22)
let dragging = false
let lastPointerX = 0
let lastPointerY = 0

const scene = new THREE.Scene()
scene.background = new THREE.Color('#9ec4de')
scene.fog = new THREE.Fog('#9ec4de', 64, 168)

const camera = new THREE.PerspectiveCamera(55, 1, 0.1, 600)
const renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' })
renderer.outputColorSpace = THREE.SRGBColorSpace
renderer.toneMapping = THREE.ACESFilmicToneMapping
renderer.toneMappingExposure = 1.05
renderer.shadowMap.enabled = true
renderer.shadowMap.type = THREE.PCFSoftShadowMap
document.body.prepend(renderer.domElement)

const sun = new THREE.DirectionalLight('#fff0dc', 3.1)
sun.castShadow = true
sun.shadow.mapSize.set(2048, 2048)
sun.shadow.bias = -0.00035
sun.shadow.camera.near = 1
sun.shadow.camera.far = 140
sun.shadow.camera.left = -70
sun.shadow.camera.right = 70
sun.shadow.camera.top = 70
sun.shadow.camera.bottom = -70
scene.add(sun)
scene.add(sun.target)
scene.add(new THREE.HemisphereLight('#d5e6ff', '#6d5a45', 0.72))

const terrainMaterial = new THREE.MeshStandardMaterial({
  vertexColors: true,
  roughness: 0.9,
  metalness: 0,
})

const lowColor = new THREE.Color('#6f8f55')
const highColor = new THREE.Color('#c6b48a')
const scratch = new THREE.Color()

function materialFor(color) {
  const key = color || '#cccccc'
  let material = materials.get(key)
  if (!material) {
    material = new THREE.MeshStandardMaterial({ color: key, roughness: 0.74, metalness: 0.02 })
    materials.set(key, material)
  }
  return material
}

function heightAt(x, z) {
  return Math.sin(x * 0.031) * 0.55 + Math.cos(z * 0.027) * 0.4 + Math.sin((x + z) * 0.02) * 0.22
}

function terrainGeometry(cx, cz) {
  const size = layout.chunkSize
  const segments = 24
  const stride = segments + 1
  const positions = new Float32Array(stride * stride * 3)
  const colors = new Float32Array(stride * stride * 3)
  const indices = []
  let offset = 0
  for (let iz = 0; iz <= segments; iz += 1) {
    for (let ix = 0; ix <= segments; ix += 1) {
      const x = cx * size + (ix / segments) * size
      const z = cz * size + (iz / segments) * size
      const y = heightAt(x, z)
      positions[offset] = x
      positions[offset + 1] = y
      positions[offset + 2] = z
      scratch.copy(lowColor).lerp(highColor, Math.min(1, Math.max(0, (y + 0.7) / 1.7)))
      colors[offset] = scratch.r
      colors[offset + 1] = scratch.g
      colors[offset + 2] = scratch.b
      offset += 3
    }
  }
  for (let iz = 0; iz < segments; iz += 1) {
    for (let ix = 0; ix < segments; ix += 1) {
      const a = iz * stride + ix
      indices.push(a, a + stride, a + 1, a + 1, a + stride, a + stride + 1)
    }
  }
  const geometry = new THREE.BufferGeometry()
  geometry.setAttribute('position', new THREE.BufferAttribute(positions, 3))
  geometry.setAttribute('color', new THREE.BufferAttribute(colors, 3))
  geometry.setIndex(indices)
  geometry.computeVertexNormals()
  return geometry
}

function addProp(group, prop) {
  const ground = heightAt(prop.x, prop.z)
  if (prop.kind === 'building') {
    const body = new THREE.Mesh(new THREE.BoxGeometry(prop.w, prop.h, prop.d), materialFor(prop.color))
    body.position.set(prop.x, ground + prop.h / 2, prop.z)
    body.castShadow = true
    body.receiveShadow = true
    group.add(body)
    const roofHeight = Math.max(1.4, prop.h * 0.42)
    const roof = new THREE.Mesh(
      new THREE.ConeGeometry(Math.max(prop.w, prop.d) * 0.58, roofHeight, 4),
      materialFor(prop.roof || '#8d4e3d'),
    )
    roof.position.set(prop.x, ground + prop.h + roofHeight / 2, prop.z)
    roof.rotation.y = Math.PI / 4
    roof.castShadow = true
    group.add(roof)
    return
  }
  const height = prop.h ?? 0.12
  const mesh = new THREE.Mesh(new THREE.BoxGeometry(prop.w, height, prop.d), materialFor(prop.color))
  mesh.position.set(prop.x, ground + height / 2 + 0.04, prop.z)
  mesh.receiveShadow = true
  mesh.castShadow = prop.kind === 'plaza'
  group.add(mesh)
}

function makeChunk(chunk) {
  const group = new THREE.Group()
  const ground = new THREE.Mesh(terrainGeometry(chunk.cx, chunk.cz), terrainMaterial)
  ground.receiveShadow = true
  group.add(ground)
  for (const prop of propsInChunk(layout, chunk.cx, chunk.cz)) addProp(group, prop)
  return group
}

function disposeChunk(group) {
  group.traverse((child) => {
    if (child.geometry) child.geometry.dispose()
  })
}

function syncChunks() {
  const wanted = streamCityChunks({ focus: walker, layout })
  const wantedIds = new Set(wanted.map((chunk) => chunk.id))
  for (const [id, group] of resident) {
    if (wantedIds.has(id)) continue
    scene.remove(group)
    disposeChunk(group)
    resident.delete(id)
  }
  for (const chunk of wanted) {
    if (resident.has(chunk.id)) continue
    const group = makeChunk(chunk)
    scene.add(group)
    resident.set(chunk.id, group)
  }
  const prefix = layout.placeholder
    ? 'Placeholder neighborhood, awaiting the published city layout. '
    : ''
  status.textContent = `${prefix}One streaming city. No lot switch. Resident chunks: ${wanted.length}. WASD to walk, mouse or arrows to look.`
}

function resize() {
  const width = window.innerWidth
  const height = window.innerHeight
  camera.aspect = width / Math.max(1, height)
  camera.updateProjectionMatrix()
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2))
  renderer.setSize(width, height, false)
}

function clampWalker() {
  const size = layout.chunkSize
  const minX = layout.bounds.minCx * size + 1.5
  const maxX = (layout.bounds.maxCx + 1) * size - 1.5
  const minZ = layout.bounds.minCz * size + 1.5
  const maxZ = (layout.bounds.maxCz + 1) * size - 1.5
  walker.x = Math.min(maxX, Math.max(minX, walker.x))
  walker.z = Math.min(maxZ, Math.max(minZ, walker.z))
}

window.addEventListener('resize', resize)
window.addEventListener('keydown', (event) => {
  keys.add(event.code)
  if (event.code.startsWith('Arrow')) event.preventDefault()
})
window.addEventListener('keyup', (event) => keys.delete(event.code))
renderer.domElement.addEventListener('pointerdown', (event) => {
  dragging = true
  lastPointerX = event.clientX
  lastPointerY = event.clientY
  renderer.domElement.setPointerCapture(event.pointerId)
})
renderer.domElement.addEventListener('pointerup', () => {
  dragging = false
})
renderer.domElement.addEventListener('pointermove', (event) => {
  if (!dragging) return
  yawPitch.yaw -= (event.clientX - lastPointerX) * 0.005
  yawPitch.pitch = Math.min(0.9, Math.max(-0.7, yawPitch.pitch - (event.clientY - lastPointerY) * 0.004))
  lastPointerX = event.clientX
  lastPointerY = event.clientY
})

const clock = new THREE.Clock()
const forward = new THREE.Vector3()
const right = new THREE.Vector3()
const look = new THREE.Vector3()

function frame() {
  const delta = Math.min(clock.getDelta(), 0.05)
  if (keys.has('ArrowLeft')) yawPitch.yaw += delta * 1.4
  if (keys.has('ArrowRight')) yawPitch.yaw -= delta * 1.4
  if (keys.has('ArrowUp')) yawPitch.pitch = Math.min(0.9, yawPitch.pitch + delta)
  if (keys.has('ArrowDown')) yawPitch.pitch = Math.max(-0.7, yawPitch.pitch - delta)

  forward.set(Math.sin(yawPitch.yaw), 0, -Math.cos(yawPitch.yaw))
  right.set(-forward.z, 0, forward.x)
  let move = 0
  let strafe = 0
  if (keys.has('KeyW')) move += 1
  if (keys.has('KeyS')) move -= 1
  if (keys.has('KeyD')) strafe += 1
  if (keys.has('KeyA')) strafe -= 1
  if (move !== 0 || strafe !== 0) {
    walker.addScaledVector(forward, move * 8 * delta)
    walker.addScaledVector(right, strafe * 8 * delta)
    clampWalker()
  }

  const eye = heightAt(walker.x, walker.z) + 1.65
  camera.position.set(walker.x, eye, walker.z)
  look.set(
    Math.sin(yawPitch.yaw) * Math.cos(yawPitch.pitch),
    Math.sin(yawPitch.pitch),
    -Math.cos(yawPitch.yaw) * Math.cos(yawPitch.pitch),
  )
  camera.lookAt(camera.position.x + look.x, camera.position.y + look.y, camera.position.z + look.z)

  sun.position.set(walker.x + 28, 46, walker.z + 12)
  sun.target.position.set(walker.x, eye, walker.z)
  sun.target.updateMatrixWorld()
  syncChunks()
  renderer.render(scene, camera)
  requestAnimationFrame(frame)
}

if (layout.placeholder) document.title = 'Hearth — placeholder city'
resize()
requestAnimationFrame(frame)
