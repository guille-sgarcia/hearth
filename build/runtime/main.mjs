import * as THREE from 'three'
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js'
import layout from '@hearth-layout'
import { propsInChunk, streamCityChunks } from './city-stream.mjs'

const MESH_BASE = 'hearth://asset/meshes/'
const status = document.querySelector('#status')
const resident = new Map()
const inflight = new Set()
const models = new Map()
const keys = new Set()
const yawPitch = { yaw: 0.4, pitch: -0.28 }
const walker = new THREE.Vector3(0, 0, 22)
const loader = new GLTFLoader()
let dragging = false
let lastPointerX = 0
let lastPointerY = 0
let wantedIds = new Set()
let announced = false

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

function loadModel(name) {
  const url = `${MESH_BASE}${name}`
  let pending = models.get(url)
  if (!pending) {
    pending = loader.loadAsync(url)
    models.set(url, pending)
  }
  return pending
}

function cloneModel(gltf, x, y, z) {
  const object = gltf.scene.clone(true)
  object.position.set(x, y, z)
  object.traverse((child) => {
    if (!child.isMesh) return
    child.castShadow = true
    child.receiveShadow = true
  })
  return object
}

async function loadChunk(chunk) {
  const group = new THREE.Group()
  const ground = await loadModel(layout.groundMesh)
  group.add(cloneModel(ground, chunk.cx * layout.chunkSize, 0, chunk.cz * layout.chunkSize))
  for (const prop of propsInChunk(layout, chunk.cx, chunk.cz)) {
    const model = await loadModel(prop.mesh)
    group.add(cloneModel(model, prop.x, 0, prop.z))
  }
  return group
}

function writeStatus() {
  const prefix = layout.placeholder ? 'Placeholder Blender meshes, awaiting the published city layout. ' : ''
  status.textContent = `${prefix}One streaming city. Loaded chunks: ${resident.size}. WASD to walk, mouse or arrows to look.`
}

function syncChunks() {
  const wanted = streamCityChunks({ focus: walker, layout })
  wantedIds = new Set(wanted.map((chunk) => chunk.id))
  for (const [id, group] of resident) {
    if (wantedIds.has(id)) continue
    scene.remove(group)
    resident.delete(id)
  }
  for (const chunk of wanted) {
    if (resident.has(chunk.id) || inflight.has(chunk.id)) continue
    inflight.add(chunk.id)
    loadChunk(chunk)
      .then((group) => {
        inflight.delete(chunk.id)
        if (!wantedIds.has(chunk.id)) return
        scene.add(group)
        resident.set(chunk.id, group)
        if (!announced) {
          announced = true
          console.log(`hearth-meshes-ready ${resident.size}`)
        }
        writeStatus()
      })
      .catch((error) => {
        inflight.delete(chunk.id)
        console.error(`Failed to load Blender mesh: ${error.message}`)
        status.textContent = `Failed to load Blender mesh: ${error.message}`
      })
  }
  writeStatus()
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

  camera.position.set(walker.x, 1.7, walker.z)
  look.set(
    Math.sin(yawPitch.yaw) * Math.cos(yawPitch.pitch),
    Math.sin(yawPitch.pitch),
    -Math.cos(yawPitch.yaw) * Math.cos(yawPitch.pitch),
  )
  camera.lookAt(camera.position.x + look.x, camera.position.y + look.y, camera.position.z + look.z)

  sun.position.set(walker.x + 28, 46, walker.z + 12)
  sun.target.position.set(walker.x, 1.7, walker.z)
  sun.target.updateMatrixWorld()
  syncChunks()
  renderer.render(scene, camera)
  requestAnimationFrame(frame)
}

if (layout.placeholder) document.title = 'Hearth — placeholder city'
resize()
writeStatus()
requestAnimationFrame(frame)
