"""Download only the official level-editor projects of rooms the game uses (input of build.py)."""
import argparse, io, json, zipfile
from pathlib import Path, PurePosixPath
from urllib.request import Request, urlopen
from concurrent.futures import ThreadPoolExecutor
from threading import Lock
from rooms import ROOT, index_rooms, streaming_assets

class RemoteZip(io.RawIOBase):
    def __init__(self, url, cache):
        self.url=url; self.cache=cache; cache.mkdir(parents=True,exist_ok=True)
        self.offset=0; self.chunk=1024*1024; self.lock=Lock()
        with urlopen(Request(url,method='HEAD'),timeout=45) as r:self.size=int(r.headers['Content-Length'])
    def tell(self):return self.offset
    def seek(self,n,whence=0):
        self.offset=n+(self.offset if whence==1 else self.size if whence==2 else 0);return self.offset
    def part(self,start):
        path=self.cache/f'{start:012}.bin'
        expected=min(self.chunk,self.size-start)
        if path.is_file() and path.stat().st_size==expected:return path.read_bytes()
        req=Request(self.url,headers={'Range':f'bytes={start}-{start+expected-1}'})
        for attempt in range(3):
            try:
                with urlopen(req,timeout=60) as r:
                    if r.status!=206 or not r.headers.get('Content-Range','').startswith(f'bytes {start}-'):raise ValueError('ZIP range response mismatch')
                    data=r.read()
                if len(data)!=expected:raise ValueError('truncated ZIP range')
                path.write_bytes(data);return data
            except Exception:
                if attempt==2:raise
    def read(self,n=-1):
        end=min(self.size,self.offset+n) if n>=0 else self.size;parts=[]
        while self.offset<end:
            start=self.offset//self.chunk*self.chunk;data=self.part(start);last=min(end,start+len(data))
            parts.append(data[self.offset-start:last-start]);self.offset=last
        return b''.join(parts)

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--archive-id',default='1wXg54y1X6gYFaRW1577GoW4qd68pNGfu');p.add_argument('--output',type=Path,default=ROOT/'local/TileMaterials/editor-official');p.add_argument('--all-regions',action='store_true');a=p.parse_args()
    wanted={}
    for region,name in index_rooms(streaming_assets(),all_regions=a.all_regions):wanted.setdefault(name.casefold(),set()).add(region)
    names=set(wanted)
    remote=RemoteZip(f'https://drive.usercontent.google.com/download?id={a.archive_id}&export=download&confirm=t',a.output/'archive-cache')
    a.output.mkdir(parents=True,exist_ok=True)
    with zipfile.ZipFile(remote) as z:
        selected=[];candidates={}
        for info in z.infolist():
            path=PurePosixPath(info.filename)
            if path.suffix.lower()!='.txt':continue
            if path.name.lower()=='init.txt' and path.parent.name.lower()=='graphics':selected.append((info,'Graphics_Init.txt'));continue
            if path.stem.casefold() in names and 'LevelEditorProjects' in path.parts and 'World' in path.parts:
                # Gates, aliases and 00_SB_* projects do not necessarily share a name prefix.
                for region in wanted[path.stem.casefold()]:
                    target=region+'_'+path.name.upper()
                    priority=(path.parent.name.casefold()!=region.casefold(),path.parent.name.casefold()!=path.stem.split('_')[0].casefold(),len(path.parts))
                    if target not in candidates or priority<candidates[target][0]:candidates[target]=(priority,info)
        selected.extend((info,name) for name,(_,info) in candidates.items())
        selected.sort(key=lambda row:row[0].header_offset)
        need=[(i,n) for i,n in selected if not (a.output/n).is_file()]
        chunks=set()
        for i,_ in need:
            start=i.header_offset;end=start+30+len(i.filename.encode('utf8'))+len(i.extra)+i.compress_size+256
            chunks.update(range(start//remote.chunk*remote.chunk,min(end,remote.size)//remote.chunk*remote.chunk+1,remote.chunk))
        print(f'{len(selected)} matching projects, {len(need)} missing; {len(chunks)} ZIP chunks ({len(chunks)} MiB)',flush=True)
        with ThreadPoolExecutor(max_workers=4) as pool:
            for k,_ in enumerate(pool.map(remote.part,sorted(chunks)),1):
                if k%20==0:print(f'Cached {k}/{len(chunks)} MiB',flush=True)
        for k,(info,name) in enumerate(need,1):
            (a.output/name).write_bytes(z.read(info))
            if k%100==0:print(f'Extracted {k}/{len(need)}',flush=True)
        (a.output/'provenance.json').write_text(json.dumps({'archiveId':a.archive_id,'source':'https://steamcommunity.com/app/312520/discussions/0/682986292645115241/','projects':len(selected)},indent=2))
        print(f'Extracted {len(selected)} files',flush=True)
if __name__=='__main__':main()
