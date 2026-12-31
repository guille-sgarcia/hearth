"""Geometry, coverage, height and swatch checks for living-room and bedroom fittings.

Run from repo root: python3 -B art/fittings/check_living.py
"""
import json
import struct
from pathlib import Path
from kit import ROOT
from check import geometry, hits
from standard import inspect

WOOD_WORDS = ('wood', 'oak', 'walnut', 'pine', 'mahogany', 'frame', 'timber', 'shelf', 'board', 'coffee_')
FABRIC_WORDS = ('cloth', 'linen', 'fabric', 'cushion', 'shade', 'welt', 'sage', 'sofa_')


def glb_meta(path):
    data = (ROOT / path).read_bytes()
    size = struct.unpack_from('<I', data, 12)[0]
    doc = json.loads(data[20:20 + size])
    mats = [m['name'] for m in doc['materials']]
    nodes = [n['name'] for n in doc['nodes']]
    return mats, nodes


def probe_piece(path, max_w, max_d, expected_node, need_wood=False, need_fabric=False,
                height_checks=(), full_cover=True):
    contract = json.loads((ROOT / path).with_suffix('.model.json').read_text())
    assert contract['front'] == '+Z', path
    summary = inspect(ROOT / path, contract)
    tris = geometry(path)
    low = list(map(min, zip(*(v for t in tris for v in t))))
    high = list(map(max, zip(*(v for t in tris for v in t))))
    w, h, d = high[0] - low[0], high[1] - low[1], high[2] - low[2]
    assert abs(low[1]) < 1e-4, f'{path}: min y = {low[1]}'
    assert w <= max_w + 0.005, f'{path}: width {w:.3f} > {max_w}'
    assert d <= max_d + 0.005, f'{path}: depth {d:.3f} > {max_d}'

    mats, nodes = glb_meta(path)
    assert expected_node in nodes, f'{path}: missing node {expected_node} in {nodes}'
    if need_wood:
        assert any(any(k in m.lower() for k in WOOD_WORDS) for m in mats), f'{path}: no wood mat in {mats}'
    if need_fabric:
        assert any(any(k in m.lower() for k in FABRIC_WORDS) for m in mats), f'{path}: no fabric mat in {mats}'

    if full_cover:
        # Central 80% 9x9 overhead coverage probe (like check.py)
        for i in range(-4, 5):
            for j in range(-4, 5):
                x, z = i * w / 10.0, j * d / 10.0
                col = list(hits(tris, x, z))
                assert col, f'{path}: open column at ({x:.3f}, {z:.3f})'

    for key, (x, y, z) in contract['contacts'].items():
        if key == 'seat_right' or key == 'seat' and ('seat_right' in contract['contacts'] or 'armchair' in path):
            assert abs(max(hits(tris, x, z)) - y) < 0.002, (path, key)
    for label, x, z, y_lo, y_hi in height_checks:
        col = list(hits(tris, x, z))
        assert col, f'{path}: height probe {label} missed at ({x}, {z})'
        top = max(col)
        assert y_lo <= top <= y_hi, f'{path}: {label} top={top:.3f}, expected [{y_lo}, {y_hi}]'

    print(f'OK  {path} ({w:.3f}x{h:.3f}x{d:.3f})  {summary}')


def check_group1():
    probe_piece('public/models/props/bedroom/single-bed.glb', 1.13, 1.99, 'single_bed',
                need_wood=True, need_fabric=True,
                height_checks=[
                    ('headboard', 0.0, -0.95, 1.02, 1.13),
                    ('pillow', 0.0, -0.68, 0.67, 0.75),
                    ('duvet_mid', 0.0, 0.15, 0.59, 0.65),
                    ('footboard', 0.0, 0.95, 0.53, 0.62),
                ])
    probe_piece('public/models/props/bedroom/nightstand.glb', 0.55, 0.46, 'nightstand',
                need_wood=True,
                height_checks=[
                    ('top_mid', 0.0, 0.0, 0.580, 0.592),
                    ('top_corner', 0.22, 0.16, 0.580, 0.592),
                ])
    probe_piece('public/models/props/bedroom/bedside-lamp.glb', 0.36, 0.36, 'bedside_lamp',
                need_fabric=True, full_cover=False,
                height_checks=[('finial', 0.0, 0.0, 0.47, 0.49)])
    probe_piece('public/models/props/living/table-lamp.glb', 0.34, 0.34, 'table-lamp',
                need_fabric=True, full_cover=False,
                height_checks=[('finial', 0.0, 0.0, 0.76, 0.79)])
    probe_piece('src/building/assets/sofa.glb', 1.72, 0.86, 'Sofa.kit',
                need_wood=True, need_fabric=True,
                height_checks=[
                    ('back', 0.0, -0.32, 0.73, 0.82),
                    ('seat_l', -0.33, 0.08, 0.42, 0.47),
                    ('seat_r', 0.33, 0.08, 0.42, 0.47),
                ])
    probe_piece('public/models/props/living/sofa.glb', 2.17, 0.90, 'sofa',
                need_wood=True, need_fabric=True,
                height_checks=[
                    ('back', 0.0, -0.35, 0.71, 0.80),
                    ('seat_mid', 0.0, 0.08, 0.41, 0.46),
                    ('seat_side', 0.58, 0.08, 0.41, 0.46),
                ])
    probe_piece('public/models/props/home/sofa-plain.glb', 1.70, 0.82, 'sofa',
                need_wood=True, need_fabric=True,
                height_checks=[('seat_l', -0.37, 0.05, 0.42, 0.46)])
    probe_piece('public/models/props/home/sofa-good.glb', 2.00, 0.88, 'sofa',
                need_wood=True, need_fabric=True,
                height_checks=[('seat_l', -0.40, 0.08, 0.42, 0.47)])
    probe_piece('public/models/props/home/sofa-fine.glb', 2.16, 0.90, 'sofa',
                need_wood=True, need_fabric=True,
                height_checks=[('seat_l', -0.44, 0.08, 0.43, 0.48)])
    probe_piece('public/models/props/living/armchair.glb', 0.91, 0.88, 'armchair',
                need_wood=True, need_fabric=True,
                height_checks=[
                    ('back', 0.0, -0.34, 0.71, 0.77),
                    ('seat', 0.0, 0.12, 0.42, 0.47),
                ])
    probe_piece('public/models/props/living/coffee-table.glb', 1.32, 0.72, 'coffee-table',
                need_wood=True,
                height_checks=[
                    ('top_clear', 0.0, 0.0, 0.460, 0.470),
                    ('top_dish', 0.255, -0.085, 0.470, 0.505),
                ])

    # Verify plain/good/fine material sets are all distinct (HomeShelfTests contract)
    for kind in ('sofa', 'bed', 'lamp', 'table', 'chair', 'tv'):
        m0 = sorted(glb_meta(f'public/models/props/home/{kind}-plain.glb')[0])
        m1 = sorted(glb_meta(f'public/models/props/home/{kind}-good.glb')[0])
        m2 = sorted(glb_meta(f'public/models/props/home/{kind}-fine.glb')[0])
        assert m0 != m1 and m1 != m2 and m0 != m2, (kind, m0, m1, m2)
    print('All 6 graded material families distinct: OK')


def check_group2():
    # Rest of Group 1
    probe_piece('public/models/props/decor/table-lamp.glb', 0.25, 0.25, 'table_lamp',
                need_fabric=True, full_cover=False,
                height_checks=[('finial', 0.0, 0.0, 0.48, 0.50)])
    probe_piece('public/models/props/living/side-table.glb', 0.49, 0.49, 'side-table',
                need_wood=True, full_cover=False,
                height_checks=[('top', 0.0, 0.0, 0.544, 0.552)])
    probe_piece('public/models/props/living/loveseat.glb', 1.56, 0.85, 'loveseat',
                need_wood=True, need_fabric=True,
                height_checks=[('seat_l', -0.29, 0.08, 0.42, 0.465)])
    probe_piece('public/models/props/home/bed-plain.glb', 1.05, 2.00, 'bed',
                need_wood=True, need_fabric=True,
                height_checks=[('duvet', 0.0, 0.15, 0.53, 0.57)])
    probe_piece('public/models/props/home/bed-good.glb', 1.40, 2.16, 'bed',
                need_wood=True, need_fabric=True,
                height_checks=[('duvet', 0.0, 0.15, 0.58, 0.63)])
    probe_piece('public/models/props/home/bed-fine.glb', 1.80, 2.22, 'bed',
                need_wood=True, need_fabric=True,
                height_checks=[('duvet', 0.0, 0.15, 0.62, 0.67)])
    # Floor lamps
    probe_piece('public/models/props/decor/floor-lamp.glb', 0.40, 0.40, 'floor_lamp',
                need_wood=True, need_fabric=True, full_cover=False,
                height_checks=[('finial', 0.0, 0.0, 1.49, 1.51)])
    probe_piece('public/models/props/living/floor-lamp.glb', 0.40, 1.00, 'floor-lamp',
                need_fabric=True, full_cover=False,
                height_checks=[('arch', 0.0, 0.14, 1.57, 1.62)])
    probe_piece('public/models/props/bedroom/floor-lamp.glb', 0.46, 0.46, 'floor_lamp',
                need_wood=True, need_fabric=True, full_cover=False,
                height_checks=[('finial', 0.0, 0.0, 1.46, 1.50)])
    probe_piece('public/models/props/home/lamp-plain.glb', 0.40, 0.40, 'lamp',
                need_fabric=True, full_cover=False,
                height_checks=[('finial', 0.0, 0.0, 1.48, 1.52)])
    probe_piece('public/models/props/home/lamp-good.glb', 0.50, 0.50, 'lamp',
                need_wood=True, need_fabric=True, full_cover=False,
                height_checks=[('finial', 0.0, 0.0, 1.56, 1.60)])
    probe_piece('public/models/props/home/lamp-fine.glb', 0.50, 0.50, 'lamp',
                full_cover=False,
                height_checks=[('finial', 0.0, 0.0, 1.66, 1.78)])
    # Dining tables
    probe_piece('src/building/assets/table.glb', 1.13, 0.71, 'Table.kit',
                need_wood=True,
                height_checks=[('top', 0.0, 0.0, 0.755, 0.765)])
    probe_piece('public/models/props/home/table-plain.glb', 1.10, 0.70, 'table',
                need_wood=True,
                height_checks=[('top', 0.0, 0.0, 0.746, 0.754)])
    probe_piece('public/models/props/home/table-good.glb', 1.44, 0.85, 'table',
                need_wood=True, need_fabric=True,
                height_checks=[('top', 0.0, 0.0, 0.750, 0.760)])
    probe_piece('public/models/props/home/table-fine.glb', 1.70, 0.94, 'table',
                need_wood=True,
                height_checks=[('top', 0.0, 0.0, 0.748, 0.756)])
    # Dining chairs
    probe_piece('public/models/props/dining/dining-chair.glb', 0.46, 0.49, 'dining-chair',
                need_wood=True, full_cover=False,
                height_checks=[('seat', 0.0, 0.0, 0.450, 0.470)])
    probe_piece('public/models/props/home/chair-plain.glb', 0.45, 0.45, 'chair',
                need_wood=True, full_cover=False,
                height_checks=[('seat', 0.0, 0.0, 0.448, 0.468)])
    probe_piece('public/models/props/home/chair-good.glb', 0.46, 0.50, 'chair',
                need_wood=True, need_fabric=True, full_cover=False,
                height_checks=[('seat', 0.0, 0.0, 0.452, 0.472)])
    probe_piece('public/models/props/home/chair-fine.glb', 0.48, 0.54, 'chair',
                need_wood=True, need_fabric=True, full_cover=False,
                height_checks=[('seat', 0.0, 0.0, 0.455, 0.475)])
    # Televisions
    probe_piece('src/building/assets/television.glb', 0.92, 0.33, 'Television',
                need_wood=True,
                height_checks=[('top', 0.0, -0.01, 0.88, 0.91)])
    probe_piece('public/models/props/living/television.glb', 1.16, 0.27, 'television',
                need_wood=True,
                height_checks=[('top', 0.0, -0.01, 0.80, 0.83)])
    probe_piece('public/models/props/home/tv-plain.glb', 0.68, 0.44, 'tv',
                need_wood=True,
                height_checks=[('top', 0.0, 0.02, 0.94, 0.99)])
    probe_piece('public/models/props/home/tv-good.glb', 1.24, 0.44, 'tv',
                need_wood=True,
                height_checks=[('top', -0.075, -0.02, 1.12, 1.16)])
    probe_piece('public/models/props/home/tv-fine.glb', 1.84, 0.50, 'tv',
                need_wood=True,
                height_checks=[('top', -0.08, -0.06, 1.41, 1.45)])


if __name__ == '__main__':
    check_group1()
    check_group2()
