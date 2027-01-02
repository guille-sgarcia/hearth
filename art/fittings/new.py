"""Start with a fitted field case at the chosen scale. Never overwrite an existing piece."""
import argparse
import json
import re
import subprocess
import sys
from pathlib import Path
from kit import ROOT
from sheet import sheet
from standard import LIMITS, inspect

SOURCE = '''"""Replace the example case with your own NAME. All dimensions are metres."""
from kit import Piece


def make():
    p = Piece('NAME')
    oak = p.material('oak',.48,relief='oak')
    brass = p.material('Brass',.27,.7)
    lining = p.material('Lining',.84)
    p.box(oak,'a36641',0,.26,0,.82,.4,.48,.018)
    p.box(lining,'413532',0,.466,0,.805,.016,.468)
    p.box(oak,'a36641',0,.51,0,.83,.08,.49,.012)
    for sign in [-1,1]:
        for side in [-1,1]:
            p.box(lining,'473936',sign*.34,.032,side*.17,.078,.064,.073,.009)
        p.box(brass,'e2b673',sign*.26,.459,.249,.056,.112,.02,.008)
        p.box(brass,'af7943',sign*.26,.463,-.246,.09,.047,.016,.005)
        p.disc(brass,'f7d59a',sign*.26,.447,.26,.012,.009,12)
        p.box(lining,'527272',sign*.15,.559,0,.071,.021,.079,.008)
    p.tube(brass,'ddae67',[(-.15,.56,0),(-.15,.636,0),(.15,.636,0),(.15,.56,0)],.014,10)
    if 'KIND' in ('furniture','vehicle','building'):
        for x in [-.388,.388]:
            for z in [-.218,.218]:
                p.box(brass,'ca9b64',x,.117,z,.061,.128,.061,.006)
                p.box(brass,'e0ac6e',x,.524,z,.064,.059,.064,.007)
                p.box(lining,'4b3632',x,.308,z,.053,.263,.052,.006)
        for h in [.107,.419]:
            p.box(brass,'ca9b64',0,h,.242,.686,.017,.009,.004)
    for i in range(13):
        p.box(lining,'425e61',0,.155+i*.018,.241,.68,.011,.005)
    # What a swatch does with each material: wood, cloth, body or none (see paint.py).
    p.part(oak,'wood')
    p.part(brass,'none')
    p.part(lining,'none')
    # (Every mesh needs one surface that is all one tone, first: the importer drops its corner colours.)
    p.first(oak)
    p.save('public/models/props/home/NAME.glb',{'hearth_kind':'prop'},'KIND')


if __name__ == '__main__':
    make()
'''


def start(name,kind):
    if not re.fullmatch('[a-z][a-z0-9-]*',name):
        raise ValueError('use a lowercase name with words separated by hyphens')
    source=ROOT/'art/fittings'/(name+'.py')
    path=ROOT/'public/models/props/home'/(name+'.glb')
    contract=path.with_suffix('.model.json')
    if any(f.exists() for f in (source,path,contract)):
        raise FileExistsError(name)
    # Smaller classes use the same joints at fewer segments.
    text=SOURCE.replace('NAME',name).replace('KIND',kind)
    if LIMITS[kind][1]<=3000:
        text=text.replace(',.073,.009)',',.073)').replace(',.016,.005)',',.016)')
    if kind in ('vehicle','building'):
        text=text.replace(',.011,.005)',',.011,.005,.002)')
    source.write_text(text)
    meta={'class':kind,'source':source.relative_to(ROOT).as_posix(),'stem':'home/'+name,
          'contacts':{'floor':[0,0,0],'grip':[0,.636,0]},'far':'HomeCopies'}
    contract.write_text(json.dumps(meta,indent=2)+'\n')
    subprocess.run([sys.executable,'-B',str(source)],check=True)
    print(inspect(path,meta))
    return path


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('name')
    parser.add_argument('kind',choices=LIMITS)
    parser.add_argument('--out',type=Path)
    args=parser.parse_args()
    model=start(args.name,args.kind)
    sheet(model,args.out or Path(args.name+'-review.png'))
