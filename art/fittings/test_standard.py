"""A flat box stays a flat box even if somebody subdivides or repeats its faces."""
import json
import struct
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from check import geometry, hits
from kit import ROOT
from engine import check_log
from standard import check_all, check_colours, inspect, legacy_names, lost_colours, mesh_budget


class Standard(unittest.TestCase):
    def test_shell_outside_props_is_audited(self):
        from audit import manifest_rows
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for path in ('public/models/shells/home/foo.glb', 'game/assets/home/foo.glb', 'art/test/home/foo.glb'):
                model = root / path
                model.parent.mkdir(parents=True)
                model.touch()
                model.with_suffix('.model.json').write_text('{"far":"HomeCopies","stem":"home/foo"}')
                self.assertEqual(list(manifest_rows(root, {path}, set())), [f'home/foo\t{model}\t1\n'])

    def test_engine_errors_override_success(self):
        check_log('WARNING: software renderer')
        for line in ('ERROR: Condition "!begun" is true.', 'SCRIPT ERROR: missing surface'):
            with self.assertRaisesRegex(RuntimeError, 'engine errors'):
                check_log(line)

    def test_mesh_instances_and_named_motion(self):
        doc = dict(nodes=[dict(name='case', mesh=0), dict(name='lid', mesh=0)])
        with self.assertRaisesRegex(ValueError, '2 mesh nodes'):
            mesh_budget(doc, {}, 1)
        mesh_budget(doc, dict(moving_parts=['lid']), 1)
        for parts in [['lid', 'lid'], ['missing']]:
            with self.assertRaises(ValueError):
                mesh_budget(doc, dict(moving_parts=parts), 1)

    @staticmethod
    def pivots(path):
        data = (ROOT / path).read_bytes()
        size = struct.unpack_from('<I', data, 12)[0]
        doc = json.loads(data[20:20 + size])
        return {n['name']: n['translation'] for n in doc['nodes'] if 'mesh' in n}

    def test_laundry_doors_and_loads_face_positive_x(self):
        for machine in ('washer', 'dryer'):
            with self.subTest(machine=machine):
                pivots = self.pivots(f'src/building/assets/{machine}.glb')
                x, y, z = pivots['Door']
                drum_x, drum_y, drum_z = pivots['Load']
                self.assertGreater(x, .28)
                self.assertGreater(z, .20)
                self.assertAlmostEqual(y, drum_y)
                self.assertAlmostEqual(drum_z, 0)
                self.assertLess(abs(drum_x - x), .03)

    def test_shower_leaves_share_a_track(self):
        pivots = self.pivots('public/models/props/bathroom/shower-stall.glb')
        for i, leaf in enumerate(('ShowerDoor', 'ShowerDoor2', 'ShowerDoor3', 'ShowerDoor4')):
            x, y, z = pivots[leaf]
            self.assertAlmostEqual(x, -.431 + i * .212)
            self.assertAlmostEqual(y, .14)
            self.assertAlmostEqual(z, .338)

    def test_kitchen_doors_swing_from_the_right_front(self):
        for path in ('src/building/assets/fridge.glb', 'public/models/props/home/fridge-plain.glb', 'public/models/props/home/fridge-good.glb',
                     'public/models/props/kitchen/fridge.glb', 'public/models/props/home/house-cupboard.glb',
                     'src/building/assets/cupboard.glb'):
            with self.subTest(path=path):
                pivots = self.pivots(path)
                x, y, z = pivots['DoorLow']
                self.assertGreater(x, 0)
                self.assertGreater(z, 0)
                if 'fridge' in path:
                    tx, ty, tz = pivots['DoorTop']
                    self.assertGreater(ty, y)
                    self.assertEqual((tx, tz), (x, z))

    def test_throw_and_fold_stay_above_the_quilt(self):
        path = 'src/building/assets/bed.glb'
        quilt = geometry(path, 'BedCover')
        for cloth, rows in [('BedThrow', (.42, .47, .52, .57, .62)), ('BedSheet', (-.28, -.22, -.17))]:
            layer = geometry(path, cloth)
            # Sample both sides of the roll as well as the flat part between them.
            for x in (-.54, -.52, -.48, -.32, 0, .32, .48, .52, .54):
                for z in rows:
                    with self.subTest(cloth=cloth, x=x, z=z):
                        self.assertGreater(max(hits(layer, x, z)), max(hits(quilt, x, z)))

    def test_plain_box(self):
        vertices=[]
        for axis in range(3):
            for sign in (-1,1):
                for u,v in [(0,0),(1,0),(1,1),(0,0),(1,1),(0,1)]:
                    pos=[0,0,0]
                    normal=[0,0,0]
                    pos[axis]=int(sign>0)
                    normal[axis]=sign*.99863
                    normal[(axis+1)%3]=.05234  # Deliberately tilted 3 degrees.
                    pos[(axis+1)%3],pos[(axis+2)%3]=u,v
                    vertices.append(struct.pack('<6f',*pos,*normal))
        # A checkerboard ripple on the six planes still leaves every corner square.
        ripple = []
        for face in range(6):
            axis, sign = divmod(face, 2)
            for i in range(25):
                for j in range(25):
                    for u,v in [(0,0),(1,0),(1,1),(0,0),(1,1),(0,1)]:
                        x,y = i+u,j+v
                        pos, normal = [0]*3, [0]*3
                        normal[axis] = sign*2-1
                        bump = .0011 if 0<x<25 and 0<y<25 and (x+y)%2 else 0
                        pos[axis] = sign + normal[axis]*bump
                        pos[(axis+1)%3],pos[(axis+2)%3] = x/25,y/25
                        ripple.append(struct.pack('<6f',*pos,*normal))
        for points,expected in [(vertices,'triangles'),(vertices*250,'softened corners'),(ripple,'softened corners')]:
            data=b''.join(points)
            g=dict(asset={'version':'2.0'},scenes=[dict(nodes=[0])],nodes=[dict(name='Case',mesh=0)],
                   meshes=[dict(primitives=[dict(attributes=dict(POSITION=0,NORMAL=1),material=0)])],
                   materials=[dict(name='paint')],buffers=[dict(byteLength=len(data))],
                   bufferViews=[dict(buffer=0,byteLength=len(data),byteStride=24)],
                   accessors=[dict(bufferView=0,byteOffset=i,componentType=5126,type='VEC3',count=len(points))
                              for i in (0,12)])
            meta=json.dumps(g).encode()
            meta+=b' '*(-len(meta)%4)
            with tempfile.TemporaryDirectory() as d:
                file=Path(d)/'box.glb'
                file.write_bytes(struct.pack('<4s4I',b'glTF',2,28+len(meta)+len(data),len(meta),0x4e4f534a)
                                 +meta+struct.pack('<I4s',len(data),b'BIN\0')+data)
                with self.assertRaisesRegex(ValueError,expected):
                    inspect(file,{'class':'furniture'})

    @staticmethod
    def painted(file, meshes):
        """A GLB whose meshes are lists of (material, corner colour or None)."""
        data, accessors, made = b'', [], []
        for mesh in meshes:
            prims = []
            for material, color in mesh:
                attributes = {}
                if color:
                    attributes['COLOR_0'] = len(accessors)
                    accessors.append(dict(bufferView=0,byteOffset=len(data),componentType=5126,type='VEC3',count=3))
                    data += struct.pack('<9f',*color*3)
                prims.append(dict(attributes=attributes,material=material))
            made.append(dict(name=f'm{len(made)}',primitives=prims))
        meta = json.dumps(dict(meshes=made,materials=[dict(name=n) for n in 'abc'],accessors=accessors,
                               bufferViews=[dict(buffer=0,byteLength=len(data))])).encode()
        meta += b' '*(-len(meta)%4)
        file.write_bytes(struct.pack('<4s4I',b'glTF',2,28+len(meta)+len(data),len(meta),0x4e4f534a)
                         +meta+struct.pack('<I4s',len(data),b'BIN\0')+data)

    def test_colours_the_importer_drops(self):
        red, white = (1,.2,.1), (1,1,1)
        cases = [([[(0,red),(1,red)]],['m0/a']), ([[(0,white),(1,red)]],[]), ([[(0,None),(1,red),(2,red)]],['m0/b']),
                 ([[(0,red),(1,red)],[(2,white),(0,red)]],[]), ([[(0,None),(1,None)]],[])]
        with tempfile.TemporaryDirectory() as d:
            for meshes,lost in cases:
                self.painted(Path(d)/'a.glb',meshes)
                self.assertEqual(lost_colours(Path(d)/'a.glb'),lost)

    def test_the_list_of_lost_colours_only_shrinks(self):
        with tempfile.TemporaryDirectory() as d, patch('standard.ROOT',Path(d)):
            for name in ('new','old','mended'):
                self.painted(Path(d)/(name+'.glb'),[[(0,(1,1,1) if name == 'mended' else (.2,.2,.2))]])
            with patch('standard.legacy_names',return_value={'old.glb','mended.glb','gone.glb'}):
                errors = check_colours({'new.glb','old.glb','mended.glb'})
        self.assertEqual(len(errors),3)
        for part in ('retire deleted gone.glb','new.glb: the game will not show the corner colours of m0/a','mended.glb keeps its colours now'):
            self.assertTrue(any(part in line for line in errors),part)
        with patch('standard.git',return_value='[]'), self.assertRaisesRegex(ValueError,'lost colours list grew'):
            legacy_names('parent','art/fittings/colours-lost.json')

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
