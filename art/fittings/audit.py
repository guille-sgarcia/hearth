"""Run the Godot near/far audit without editing the original assets."""
import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
from kit import ROOT
import engine


def audit():
    with TemporaryDirectory() as directory:
        manifest = Path(directory) / 'models.tsv'
        rows = []
        for base in (ROOT/'src/building/assets', ROOT/'public/models/props'):
            for model in sorted(base.rglob('*.glb')):
                stem = model.relative_to(base).with_suffix('').as_posix()
                rows.append(f'{stem}\t{model}\n')
        rows.append(f"@lane\t{ROOT/'public/models/cinder-lane.glb'}\n")
        manifest.write_text(''.join(rows))
        subprocess.run(['dotnet','build','game/Hearth.csproj','--nologo'], cwd=ROOT, check=True)
        cmd = [os.environ.get('GODOT','godot'),'--path',str(ROOT/'game'),'--headless',
               'res://scenes/ModelAudit.tscn','--',str(manifest)]
        engine.run(cmd, timeout=150)


if __name__ == '__main__':
    audit()
