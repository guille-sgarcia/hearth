// One continuous city. Chunks page in and out by the walker's position.
// A house is geometry in that city, not a scene to load.

const CONTENT_KINDS = new Set(['building', 'road', 'plaza'])
const FORBIDDEN_LAYOUT_KEYS = ['lotScenes', 'lots', 'scenes']
const FORBIDDEN_PROP_KEYS = ['lot', 'lotId', 'lotScene', 'scene', 'scenePath']
const BLENDER_MESH = /^[a-z0-9-]+\.glb$/

function assertBlenderMeshName(name, label) {
  if (typeof name !== 'string' || !BLENDER_MESH.test(name)) {
    throw new Error(`${label} must be a Blender .glb file name`)
  }
}

export function assertStreamCity(layout) {
  if (!layout || typeof layout !== 'object') {
    throw new Error('City layout must be an object')
  }
  if (layout.mode !== 'stream-city') {
    throw new Error('Hearth ships one streaming city (mode "stream-city"), not a lot loader')
  }
  for (const key of FORBIDDEN_LAYOUT_KEYS) {
    if (layout[key] != null) {
      throw new Error(`"${key}" would split the city into separate scenes`)
    }
  }
  if (typeof layout.chunkSize !== 'number' || !(layout.chunkSize > 0)) {
    throw new Error('chunkSize must be a positive number of meters')
  }
  if (!Number.isInteger(layout.streamRadius) || layout.streamRadius < 1) {
    throw new Error('streamRadius must be a positive integer')
  }
  const bounds = layout.bounds
  if (!bounds) throw new Error('bounds are required so the city has a finite stream extent')
  for (const key of ['minCx', 'maxCx', 'minCz', 'maxCz']) {
    if (typeof bounds[key] !== 'number' || !Number.isFinite(bounds[key])) {
      throw new Error(`bounds.${key} must be a finite number`)
    }
  }
  if (bounds.minCx > bounds.maxCx || bounds.minCz > bounds.maxCz) {
    throw new Error('bounds min must be less than or equal to max')
  }
  assertBlenderMeshName(layout.groundMesh, 'groundMesh')
  if (layout.content != null && !Array.isArray(layout.content)) {
    throw new Error('content must be an array of streamed props')
  }
  for (const prop of layout.content ?? []) {
    if (!prop || typeof prop !== 'object') throw new Error('each content entry must be an object')
    for (const key of FORBIDDEN_PROP_KEYS) {
      if (prop[key] != null) {
        throw new Error(`content "${prop.id ?? '?'}" uses ${key}; keep it in the city stream`)
      }
    }
    if (!CONTENT_KINDS.has(prop.kind)) {
      throw new Error(`content "${prop.id ?? '?'}" has unknown kind "${prop.kind}"`)
    }
    assertBlenderMeshName(prop.mesh, `content "${prop.id ?? '?'}"`)
    for (const key of ['x', 'z', 'w', 'd']) {
      if (typeof prop[key] !== 'number' || !Number.isFinite(prop[key])) {
        throw new Error(`content "${prop.id ?? '?'}" needs a finite ${key}`)
      }
    }
    if (prop.h != null && (typeof prop.h !== 'number' || !Number.isFinite(prop.h))) {
      throw new Error(`content "${prop.id ?? '?'}" has a bad height`)
    }
  }
  return layout
}

export function chunkCoord(value, chunkSize) {
  return Math.floor(value / chunkSize)
}

export function streamCityChunks({ focus, layout }) {
  assertStreamCity(layout)
  const { chunkSize, streamRadius, bounds } = layout
  const cx = chunkCoord(focus.x, chunkSize)
  const cz = chunkCoord(focus.z, chunkSize)
  const chunks = []
  for (let z = cz - streamRadius; z <= cz + streamRadius; z += 1) {
    for (let x = cx - streamRadius; x <= cx + streamRadius; x += 1) {
      if (x < bounds.minCx || x > bounds.maxCx || z < bounds.minCz || z > bounds.maxCz) continue
      const dx = x - cx
      const dz = z - cz
      if (dx * dx + dz * dz > streamRadius * streamRadius) continue
      chunks.push({ cx: x, cz: z, id: `chunk-${x}-${z}` })
    }
  }
  chunks.sort((a, b) => a.cz - b.cz || a.cx - b.cx)
  return chunks
}

export function propsInChunk(layout, cx, cz) {
  assertStreamCity(layout)
  return (layout.content ?? []).filter((prop) => {
    return chunkCoord(prop.x, layout.chunkSize) === cx && chunkCoord(prop.z, layout.chunkSize) === cz
  })
}
