"""Build content/materials/*.rwmpack: per room tile, one byte for the front layer then one for the mid-layer wall, telling the game whether digging yields masonry or metal.

python tools/TileMaterials/build.py   (run fetch.py first)
Unknown or mismatched sources stay masonry.
"""
import argparse, json, os, struct
from collections import Counter
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
from rooms import ROOT, index_rooms, pack_name, read_geometry, read_pack, streaming_assets, write_pack
from editor import classify_room, classify_wall, read_project, tile_catalog
HERE=Path(__file__).resolve().parent

CODES={'masonry':0,'metal':1,'mixed':2,'either':2,'unresolved':0,'machinery':3}

def geometry_hash(terrain):
    w,h=terrain.shape;v=2166136261
    for n in [w,h,*map(int,terrain.T.ravel())]:v=((v^n)*16777619)&0xffffffff
    return v

def build(job):
    name,geometry,projects,catalog,saved,saved_time,resume,variant=job
    try:
        terrain,cameras,walls=read_geometry(geometry);w,h=terrain.shape
    except (OSError,ValueError,IndexError):
        return None,None,"unsupported"
    raw=bytearray(w*h);wall=None;status='fallback'
    room=name.split('/')[-1];hashed=room+'.'+format(geometry_hash(terrain),'08x')
    entry=hashed if variant else room
    inputs=[Path(geometry),Path(__file__),Path(__file__).with_name('editor.py')]+[Path(project) for project in projects]
    # A scope change can turn a duplicate/alias into a unique name. Its validated
    # hash-suffixed map is still usable even though the output name becomes plain.
    saved=saved.get(entry) or saved.get(hashed)
    if resume and saved and saved_time>=max(p.stat().st_mtime_ns for p in inputs):
        if saved[:12]==struct.pack("<4sHHI",b"RWM1",w,h,geometry_hash(terrain)) and len(saved)==12+2*w*h:
            raw[:]=saved[12:12+w*h];wall=bytearray(saved[12+w*h:]);status="authored"
    if status!="authored":
        for project in projects:
            try:
                authored=read_project(Path(project),terrain,cameras,catalog,walls)
                classified=classify_room(authored)
                for x,y,i,_ in classified['cells']:
                    src=classified['sources'][i];mat=src['material'];code=CODES[mat]
                    if mat=='mixed' and src.get('name')=='Random Machines':code=3
                    raw[x+y*w]=code
                wall=bytearray(raw)
                for e in authored['walls']:
                    mat=classify_wall(e['layer'])
                    if mat:wall[e['x']+e['y']*w]=CODES[mat]
                status='authored'
                break
            except (OSError,ValueError,KeyError,IndexError,TypeError):pass
    data=struct.pack('<4sHHI',b'RWM1',w,h,geometry_hash(terrain))+raw+(wall or raw) if status=='authored' else None
    return entry,data,status

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--source',type=Path,action='append');p.add_argument('--output',type=Path);p.add_argument('--workers',type=int,default=3);p.add_argument('--rooms',nargs='*');p.add_argument('--resume',action='store_true');p.add_argument('--all-regions',action='store_true',help='diagnostic scope: all installed regions, default output stays in local/');a=p.parse_args()
    if a.output is None:a.output=ROOT/('local/TileMaterials/materials-all' if a.all_regions else 'content/materials')
    roots=a.source or [ROOT/'local/TileMaterials/editor-official',HERE/'editor-watcher',HERE/'editor-downpour']
    catalog={}
    for source in reversed(roots):
        init=source/'Graphics_Init.txt'
        if init.is_file():catalog.update(tile_catalog(init))
    saved={f.name:read_pack(f) for f in a.output.glob('*.rwmpack')}
    times={f.name:f.stat().st_mtime_ns for f in a.output.glob('*.rwmpack')}
    installed=index_rooms(streaming_assets(),all_regions=a.all_regions);jobs=[]
    names=Counter(name for region,name in installed)
    for (region,name),geometry in sorted(installed.items()):
        if a.rooms and name not in a.rooms:continue
        projects=[s/(region+'_'+name+'.txt') for s in roots]
        projects=[str(p) for p in projects if p.is_file()]
        if names[name]>1 or not projects:
            projects=list(dict.fromkeys(projects+[str(p) for source in roots for p in sorted(source.glob("*_"+name+".txt"))]))
        key=(region+"/" if names[name]>1 else "")+name;pack=pack_name(name)
        own={k:v for k,v in saved.get(pack,{}).items() if k.split('.')[0]==name}
        jobs.append((key,str(geometry),projects,catalog,own,times.get(pack,0),a.resume,names[name]>1))
    packs={k:dict(v) for k,v in saved.items()} if a.rooms else {}
    done=Counter()
    with ProcessPoolExecutor(max_workers=a.workers) as pool:
        for i,(entry,data,status) in enumerate(pool.map(build,jobs,chunksize=2),1):
            done[status]+=1
            if entry:
                pack=packs.setdefault(pack_name(entry),{})
                if data:pack[entry]=data
                else:pack.pop(entry,None)
            if i%100==0:print(f'{i}/{len(jobs)} {dict(done)}',flush=True)
    for name in set(saved)|set(packs):
        path=a.output/name
        if not packs.get(name):path.unlink(missing_ok=True)
        elif packs[name]!=saved.get(name):
            write_pack(path,packs[name])
            # Untouched maps in a partial run are only as fresh as the old pack, which --resume compares against.
            if a.rooms and name in times:os.utime(path,ns=(times[name],times[name]))
    print(json.dumps(dict(rooms=len(jobs),totals=dict(done),output=str(a.output)),ensure_ascii=False),flush=True)
if __name__=='__main__':main()
