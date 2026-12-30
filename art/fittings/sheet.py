"""One four-view sheet from the same Godot materials and far-copy code as play."""
import argparse
import json
import os
from pathlib import Path
import subprocess
from kit import ROOT


def sheet(path,output):
    path=Path(path).resolve()
    data=json.loads(path.with_suffix('.model.json').read_text())
    dest=Path(output).resolve()
    dest.parent.mkdir(parents=True,exist_ok=True)
    subprocess.run(['dotnet','build','game/Hearth.csproj','--nologo'],cwd=ROOT,check=True)
    cmd=[os.environ.get('GODOT','godot'),'--path',str(ROOT/'game'),'--resolution','960x540',
         '--audio-driver','Dummy','res://scenes/ModelReview.tscn','--','--hud=off',
         '--model='+str(path),'--stem='+data.get('stem',path.stem),'--sheet='+str(dest)]
    if data.get('front')=='+X': cmd.append('--side')
    subprocess.run(cmd,check=True)
    print(dest)


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('model')
    parser.add_argument('output')
    args=parser.parse_args()
    sheet(args.model,args.output)
