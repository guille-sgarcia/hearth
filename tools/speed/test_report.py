import contextlib
import io
import json
from pathlib import Path
import tempfile
import unittest

from report import compare, KEYS, STOPS


class Gate(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        for side in 'AB':
            folder = self.root / side
            folder.mkdir()
            for q in ['low', 'medium', 'high']:
                for n in range(1, 4):
                    stem = folder / f'{q}-{n}'
                    self.load(stem)
                    rows = [dict.fromkeys(KEYS, 10) | dict(stop=s, frames=300) for s in STOPS]
                    stem.with_suffix('.json').write_text(json.dumps(dict(
                        picture=q, window='1920x1080', build='release', software=False,
                        adapter='GTX 1050 Ti', stops=rows)))
            for n in range(1, 4):
                stem = folder / f'medium-play-{n}'
                self.load(stem)
                stem.with_suffix('.log').touch()
                stem.with_suffix('.csv').write_text(
                    'seconds,wall_ms,gpu_ms,gc_ms,draw_compiles\n200,20,12,0,0\n')

    def load(self, stem):
        stem.with_suffix('.load').write_text('OK\nidle\n0\n100\nOK\nidle\n')

    def result(self):
        with contextlib.redirect_stdout(io.StringIO()):
            return compare(self.root)

    def test_median_at_threshold_then_over(self):
        for n in range(1, 4):
            path = self.root / 'B' / f'low-{n}.json'
            data = json.loads(path.read_text())
            data['stops'][3]['frame_ms_p50'] = 10.3 if n == 1 else 10.31
            path.write_text(json.dumps(data))
            self.assertEqual(self.result(), int(n == 3))

    def test_hitch(self):
        with (self.root / 'B/medium-play-1.csv').open('a') as f:
            f.write('200.1,31,15,0,0\n')
        self.assertEqual(self.result(), 1)

    def test_busy(self):
        (self.root / 'A/high-2.load').write_text('BUSY\n')
        with self.assertRaises(ValueError):
            self.result()
