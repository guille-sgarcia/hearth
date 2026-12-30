import contextlib
import io
import json
from pathlib import Path
import tempfile
import unittest

from report import compare, KEYS, groups


class Gate(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        for side in 'AB':
            folder = self.root / side
            folder.mkdir()
            for q in ['low', 'medium', 'high']:
                for names in groups(q):
                    for n in range(1, 5):
                        stem = folder / f'{q}-{names}-{n}'
                        self.load(stem)
                        rows = [dict.fromkeys(KEYS, 10) | dict(stop=s, frames=180) for s in names.split(',')]
                        stem.with_suffix('.json').write_text(json.dumps(dict(
                            picture=q, window='1920x1080', build='release', software=False,
                            adapter='GTX 1050 Ti', stops=rows)))
                        stem.with_suffix('.json.stages.csv').write_text(
                            'stop,frame,cpu\n' + ''.join(f'{s},{i},10\n' for s in names.split(',') for i in range(180)))
            for n in range(1, 13):
                stem = folder / f'medium-play-{n}'
                self.load(stem)
                stem.with_suffix('.log').touch()
                stem.with_suffix('.csv').write_text(
                    'seconds,wall_ms,gpu_ms,gc_ms,draw_compiles\n50,20,12,0,0\n')

    def load(self, stem):
        n = int(stem.name.split('-')[-1])
        start = (0 if n%2 else 100) + (50 if (stem.parent.name == 'B') == bool(n%2) else 0)
        stem.with_suffix('.load').write_text(f'OK\nidle\n{start}\n{start+50}\nOK\nidle\n')
        stem.with_suffix('.cpu').write_text('external_cores,swarm_build_cores\n0.1,0\n')

    def result(self):
        with contextlib.redirect_stdout(io.StringIO()):
            return compare(self.root)

    def test_median_at_threshold_then_over(self):
        for n in range(1, 5):
            path = self.root / 'B' / f'low-{groups("low")[0]}-{n}.json'
            data = json.loads(path.read_text())
            data['stops'][3]['gpu_ms'] = 10.3 if n <= 2 else 10.31
            path.write_text(json.dumps(data))
            self.assertEqual(self.result(), int(n == 4))

    def test_hitch(self):
        with (self.root / 'B/medium-play-1.csv').open('a') as f:
            f.write('50.1,31,15,0,0\n')
        self.assertEqual(self.result(), 1)

    def test_busy(self):
        (self.root / 'A/high-night-2.load').write_text('BUSY\n')
        with self.assertRaises(ValueError):
            self.result()

    def test_concurrent_build(self):
        (self.root / 'A/high-night-2.cpu').write_text('external_cores,swarm_build_cores\n0.5,0.1\n')
        with self.assertRaises(ValueError):
            self.result()
