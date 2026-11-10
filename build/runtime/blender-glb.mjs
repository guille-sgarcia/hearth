// Reads a binary glTF file and refuses anything Blender did not export.

export function readGlbDocument(bytes) {
  const buffer = Buffer.from(bytes)
  if (buffer.toString('ascii', 0, 4) !== 'glTF') {
    throw new Error('not a GLB container')
  }
  const jsonLength = buffer.readUInt32LE(12)
  const chunkType = buffer.readUInt32LE(16)
  if (chunkType !== 0x4e4f534a) throw new Error('GLB is missing a JSON chunk')
  return JSON.parse(buffer.subarray(20, 20 + jsonLength).toString('utf8'))
}

export function assertBlenderExport(bytes, label, nodeName) {
  let doc
  try {
    doc = readGlbDocument(bytes)
  } catch (error) {
    throw new Error(`${label} is not a Blender glTF binary: ${error.message}`)
  }
  const generator = doc.asset?.generator ?? ''
  if (!generator.includes('Blender')) {
    throw new Error(`${label} was not exported by Blender (generator: ${generator || 'missing'})`)
  }
  if (!doc.meshes?.length) throw new Error(`${label} contains no meshes`)
  if (nodeName && !doc.nodes?.some((node) => node.name === nodeName)) {
    throw new Error(`${label} has no node named ${nodeName}`)
  }
  return doc
}
