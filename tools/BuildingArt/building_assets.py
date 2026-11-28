"""Turn BuildingArtExport raw frames into committed PNG assets (requires Pillow)."""
import argparse,json
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont

def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('--raw',type=Path,default=Path('local/BuildingArt/export'));p.add_argument('--output',type=Path,default=Path('content/items/sprites'));a=p.parse_args()
 a.output.mkdir(parents=True,exist_ok=True);refs=[]
 for entry in json.loads((a.raw/'index.json').read_text()):
  name=entry['name'];im=Image.frombytes('RGBA',(entry['width'],entry['height']),(a.raw/(name+'.rgba')).read_bytes())
  if entry['flip']:im=im.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
  if name.startswith('reference_') or name.startswith('tile_reference_') or name.startswith('native_'):
   im.save(a.raw/(name+'.png'));
   if name.startswith('reference_'):refs.append((name,im))
   continue
  im.save(a.output/(name+'.png'))
 if refs:
  contact=Image.new('RGB',(len(refs)*144,160),(35,38,43));draw=ImageDraw.Draw(contact)
  for i,(name,im) in enumerate(refs):
   big=im.resize((im.width*3,im.height*3),Image.Resampling.NEAREST);contact.paste(big,(i*144+8,8),big);draw.text((i*144+8,140),name,fill='white')
  contact.save(a.raw/'tools-original.png')
 for id in [3509,3505,1,7,3515,3511,3521,3517]:
  source=a.raw/f'reference_{id}.png'
  if not source.is_file():continue
  im=Image.open(source).convert('RGBA')
  for y in range(im.height):
   for x in range(im.width):
    r,g,b,alpha=im.getpixel((x,y))
    if alpha and x<=y+3 and r>g*1.15 and g>b*1.1:
     lum=round(.3*r+.59*g+.11*b);im.putpixel((x,y),(max(30,lum-10),min(230,lum+8),min(240,lum+17),alpha))
  im.save(a.output/f'building_tool_{id}.png')
 tml_sheets(a.output,a.raw)
 print('Exported building art, tool reskins and tML placement atlases')
def material_atlas(raw,art):
 # Preserve native adjacency/corner/variant frames; never stretch an inventory icon.
 sources={'concrete_block':'native_Tiles_273','brick_block':'tile_reference_38',
          'metal_block':'native_Tiles_325','concrete_wall':'native_Wall_147',
          'stone_wall':'native_Wall_5','metal_wall':'native_Wall_167'}
 im=Image.open(raw/(sources[art]+'.png')).convert('RGBA')
 metal=art.startswith('metal');wall=art.endswith('wall')
 colors=[(42,48,53),(67,79,86),(96,115,125),(137,159,168),(183,204,208)] if metal else [(48,47,44),(76,75,69),(113,111,101),(148,144,130),(183,179,163)]
 levels=sorted({round(.3*r+.59*g+.11*b) for r,g,b,a in im.getdata() if a})
 lo,hi=levels[0],levels[-1]
 for y in range(im.height):
  for x in range(im.width):
   r,g,b,a=im.getpixel((x,y))
   if not a:continue
   t=(round(.3*r+.59*g+.11*b)-lo)/max(1,hi-lo)*4
   i=min(3,int(t));f=t-i
   rgb=tuple(round(colors[i][c]*(1-f)+colors[i+1][c]*f) for c in range(3))
   if wall:rgb=tuple(round(c*.70) for c in rgb)
   im.putpixel((x,y),rgb+(a,))
 return im

def tml_sheets(output,raw=Path('local/BuildingArt/export')):
 specs=[e['building'] for e in json.loads(Path('content/items/items.json').read_text(encoding='utf-8'))['items'].values() if 'building' in e]
 def image(art):return Image.open(output/('building_'+art+'.png')).convert('RGBA')
 def grid(im,w,h):
  im=im.resize((w*16,h*16),Image.Resampling.NEAREST);sheet=Image.new('RGBA',(w*18,h*18))
  for y in range(h):
   for x in range(w):sheet.paste(im.crop((x*16,y*16,x*16+16,y*16+16)),(x*18,y*18))
  return sheet
 for s in specs:
  role=s['role'];art=s['art'];w,h=s['w'],s['h'];im=image(art)
  if role in ('material','tool'):continue
  if role=='wall':
   if art in ('concrete_wall','stone_wall','metal_wall'):
    material_atlas(raw,art).save(output/('building_'+art+'_wall.png'));continue
   face=image('metal_block' if art=='metal_wall' else 'brick_block' if art=='stone_wall' else 'concrete_block' if art=='concrete_wall' else art).resize((16,16),Image.Resampling.NEAREST)
   frame=Image.new('RGBA',(32,32))
   for x in (0,16):
    for y in (0,16):frame.paste(face,(x,y))
   sheet=Image.new('RGBA',(468,180))
   for x in range(0,468,36):
    for y in range(0,180,36):sheet.paste(frame,(x,y))
   sheet.save(output/('building_'+art+'_wall.png'));continue
  if role=='block':
   sheet=material_atlas(raw,art)
  elif role=='platform':
   # Terraria chooses separate connection/stair frames; preserve those silhouettes.
   reference=Image.open(raw/'tile_reference_19.png').convert('RGBA')
   sheet=Image.new('RGBA',(486,18))
   colors=[(35,41,45),(82,99,108),(142,163,172),(195,213,215)] if art=='metal_platform' else [(43,43,40),(91,89,81),(146,142,129),(187,182,165)]
   for frame in range(27):
    for yy in range(16):
     for xx in range(16):
      r,g,b,alpha=reference.getpixel((frame*18+xx,yy))
      if alpha:
       lum=round(.3*r+.59*g+.11*b);index=0 if lum<45 else 1 if lum<75 else 2 if lum<100 else 3
       sheet.putpixel((frame*18+xx,yy),colors[index]+(alpha,))
  elif role=='door':
   frame=grid(im,1,3);sheet=Image.new('RGBA',(54,54))
   for x in (0,18,36):sheet.paste(frame,(x,0))
   opened=Image.new('RGBA',(72,54));opened.paste(grid(image(art+'_open_right'),2,3),(0,0));opened.paste(grid(image(art+'_open_left'),2,3),(36,0));opened.save(output/('building_'+art+'_open_tiles.png'))
  elif role=='light':
   sheet=Image.new('RGBA',(90,18))
   for k,name in enumerate([art,art+'_ceiling',art+'_left',art+'_right',art]):sheet.paste(grid(image(name),1,1),(k*18,0))
  else:sheet=grid(im,w,h)
  sheet.save(output/('building_'+art+'_tiles.png'))
 for tile,art,w,h,frames in [(18,'workbench',2,1,1),(17,'furnace',3,2,12),(16,'anvil',2,1,1),(86,'loom',3,2,1),(96,'cooking_stove',2,2,4)]:
  im=image(art);stride=h*18+(2 if tile in (17,18,16) else 0);sheet=Image.new('RGBA',(w*18,stride*frames))
  for f in range(frames):
   moving=im.copy()
   if tile in (17,96):
    px=moving.load();columns={}
    for yy in range(moving.height):
     for xx in range(moving.width):
      r,g,b,a=px[xx,yy]
      if a and r>210 and r>b*1.5:columns.setdefault(xx,[]).append(yy)
    for xx,ys in columns.items():
     shift=[0,1,0,-1,0,1,-1,0][(f+xx*2)%8];top=min(ys);height=max(1,len(ys)+shift)
     for yy in ys:px[xx,yy]=(28,30,35,255) if yy<max(ys)-height+1 else (255,175+min(75,(max(ys)-yy)*20),55,255)
   sheet.paste(grid(moving,w,h),(0,f*stride))
  sheet.save(output/f'building_native_{tile}_tiles.png')
if __name__=='__main__':main()

