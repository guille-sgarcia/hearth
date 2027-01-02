"""Run the Godot near/far audit without editing the original assets."""
import os
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from kit import ROOT
import engine
import standard


def manifest_rows(root, models, legacy):
    # Keep the existing kit and prop smoke tests as well as all new contracts.
    for path in sorted(models):
        model = root / path
        base = next((b for b in (root/'src/building/assets', root/'public/models/props')
                     if b in model.parents), None)
        if base is None and path in legacy:
            continue
        sidecar = model.with_suffix('.model.json')
        contract = json.loads(sidecar.read_text()) if sidecar.exists() else {}
        stem = model.relative_to(base).with_suffix('').as_posix() if base else contract.get('stem')
        if path not in legacy and not sidecar.exists():
            raise ValueError(f'{model}: missing contract')
        if contract.get('class') == 'building' and contract.get('far') == 'levels':
            yield f"@levels\t{model}\t{contract['maxFarShare']}\n"
            continue
        if not stem or (sidecar.exists() and (contract.get('far') != 'HomeCopies'
                or contract.get('stem') != stem or not path.endswith('/'+stem+'.glb'))):
            raise ValueError(f'{model}: unknown distant mesh')
        yield f'{stem}\t{model}\t{int(sidecar.exists())}\n'


def audit():
    with TemporaryDirectory() as directory:
        manifest = Path(directory) / 'models.tsv'
        rows = list(manifest_rows(ROOT, standard.models(), standard.legacy_names()))
        rows.append(f"@lane\t{ROOT/'public/models/cinder-lane.glb'}\n")
        rows.append(f"@words\t{ROOT/'art/fittings/paint-words.json'}\n")
        manifest.write_text(''.join(rows))
        subprocess.run(['dotnet','build','game/Hearth.csproj','--nologo'], cwd=ROOT, check=True)
        cmd = [os.environ.get('GODOT','godot'),'--path',str(ROOT/'game'),'--headless',
               'res://scenes/ModelAudit.tscn','--',str(manifest)]
        if any(r.startswith('@levels') for r in rows):
            subprocess.run(['bash','game/tools/sync-models.sh'], cwd=ROOT, check=True)
            subprocess.run(cmd[:4]+['--import'], cwd=ROOT, check=True, timeout=300)
        engine.run(cmd, timeout=600)


if __name__ == '__main__':
    audit()
