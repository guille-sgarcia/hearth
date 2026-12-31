"""Restore flat highlights to the Rowan kitchen fronts after the Blender export."""
import json
import struct
from standard import ROOT, section, require


def satin(path):
    data = bytearray(path.read_bytes())
    size, = struct.unpack_from('<I', data, 12)
    doc = json.loads(data[20:20+size])
    start = 28+size
    # The bevel modifier smoothed each large flat door into its neighbouring
    # roundover. On the fridge this tilts the highlights by up to 14 degrees.
    for prim in doc['meshes'][0]['primitives']:
        material = doc['materials'][prim['material']]
        if material['name'] not in ('Cream enamel', 'Cream paint'):
            continue
        material['pbrMetallicRoughness']['roughnessFactor'] = .55
        attr = prim['attributes']
        normals = section(data, doc, start, attr['NORMAL'])
        a = doc['accessors'][attr['NORMAL']]
        view = doc['bufferViews'][a['bufferView']]
        require(a['componentType']==5126 and a['type']=='VEC3','expected float normals')
        at = start + view.get('byteOffset',0) + a.get('byteOffset',0)
        for i,n in enumerate(normals):
            axis = max(range(3), key=lambda k:abs(n[k]))
            if abs(n[axis]) < .96:
                continue  # Keep the intermediate bevel normals.
            unit = [0.,0.,0.]
            unit[axis] = 1. if n[axis]>0 else -1.
            struct.pack_into('<3f',data,at+i*view.get('byteStride',12),*unit)
    meta = json.dumps(doc,separators=(',',':')).encode()
    meta += b' '*(-len(meta)%4)
    path.write_bytes(struct.pack('<4sIII4s',b'glTF',2,28+len(meta)+len(data)-start,len(meta),b'JSON')
                     +meta+data[start-8:])


if __name__ == '__main__':
    for stem in ('fridge','counter','stove'):
        satin(ROOT/f'public/models/props/kitchen/{stem}.glb')
