"""A flat box stays a flat box even if somebody subdivides or repeats its faces."""
import json
import struct
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from standard import check_all, inspect, legacy_names


class Standard(unittest.TestCase):
    def test_plain_box(self):
        vertices=[]
        for axis in range(3):
            for sign in (-1,1):
                for u,v in [(0,0),(1,0),(1,1),(0,0),(1,1),(0,1)]:
                    pos=[0,0,0]
                    normal=[0,0,0]
                    pos[axis]=int(sign>0)
                    normal[axis]=sign
                    pos[(axis+1)%3],pos[(axis+2)%3]=u,v
                    vertices.append(struct.pack('<6f',*pos,*normal))
        for copies,expected in [(1,'triangles'),(250,'softened corners')]:
            data=b''.join(vertices)*copies
            g=dict(asset={'version':'2.0'},scenes=[dict(nodes=[0])],nodes=[dict(name='Case',mesh=0)],
                   meshes=[dict(primitives=[dict(attributes=dict(POSITION=0,NORMAL=1),material=0)])],
                   materials=[dict(name='paint')],buffers=[dict(byteLength=len(data))],
                   bufferViews=[dict(buffer=0,byteLength=len(data),byteStride=24)],
                   accessors=[dict(bufferView=0,byteOffset=i,componentType=5126,type='VEC3',count=36*copies)
                              for i in (0,12)])
            meta=json.dumps(g).encode()
            meta+=b' '*(-len(meta)%4)
            with tempfile.TemporaryDirectory() as d:
                file=Path(d)/'box.glb'
                file.write_bytes(struct.pack('<4s4I',b'glTF',2,28+len(meta)+len(data),len(meta),0x4e4f534a)
                                 +meta+struct.pack('<I4s',len(data),b'BIN\0')+data)
                with self.assertRaisesRegex(ValueError,expected):
                    inspect(file,{'class':'furniture'})

    def test_reports_every_path_and_multiple_faults(self):
        with patch('standard.models',return_value={'first.glb','second.glb'}), patch('standard.legacy_names',return_value=set()):
            errors=check_all()
        for name in ['first.glb','second.glb']:
            self.assertGreaterEqual(sum(line.startswith(name+':') for line in errors),2)

    def test_cannot_grandfather_a_new_path(self):
        with patch('standard.git',return_value='[]'):
            with self.assertRaisesRegex(ValueError,'legacy list grew'):
                legacy_names('parent')


if __name__=='__main__':
    unittest.main()
