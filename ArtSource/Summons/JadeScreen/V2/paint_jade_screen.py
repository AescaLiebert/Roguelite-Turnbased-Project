"""Step 5: durable atlas painting from UV-space geometric bakes, no screenshot pixels.

Run with Python + NumPy + Pillow after uv_bake.py. Colors are sRGB art-direction
starting values. Shadows are painted colors, never black multiplied into gold.
"""
from pathlib import Path
import json, hashlib, shutil
import numpy as np
from PIL import Image

HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[3]
WORK=HERE/'Textures/Work'
OUT=ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Textures/Anime'
REPORT=ROOT/'Artifacts/Summons/JadeScreen-v2/Texturing'
OUT.mkdir(parents=True,exist_ok=True);REPORT.mkdir(parents=True,exist_ok=True)

# Smooth ivory gold, cream edges and warm red/brown insets. No noise or metal flecks.
PALETTE={
    85:dict(name='gold',light=[244,213,154],highlight=[255,239,195],shadow=[207,127,52],deep=[175,86,39],roughness=.88),
    170:dict(name='edge',light=[255,232,183],highlight=[255,246,215],shadow=[225,153,66],deep=[190,104,43],roughness=.85),
    255:dict(name='recess',light=[136,81,52],highlight=[180,116,65],shadow=[111,52,40],deep=[100,43,36],roughness=.94),
}
CONFIG=HERE/'paint_config.json'
if CONFIG.exists():
    PALETTE={int(code):entry for code,entry in json.loads(CONFIG.read_text())['palette'].items()}

def rgb(v):return np.asarray(v,dtype=np.float32)/255
def mix(a,b,t):return a*(1-t)+b*t
def save(image,name):
    path=OUT/name;image.save(path,optimize=True)
    return dict(path=str(path.relative_to(ROOT)).replace('\\','/'),size=list(image.size),sha256=hashlib.sha256(path.read_bytes()).hexdigest())

names=['MaterialRoles','WorldPosition','Curvature','AO','Normal','Height']
inputs={n:Image.open(WORK/f'JadeScreen_{n}.png').convert('RGBA') for n in names}
size=inputs['AO'].size
assert size==(4096,4096) and all(im.size==size for im in inputs.values()),'Expected matched 4K bake atlases'
outputs={name:Image.new('RGBA',size) for name in ['BaseColor','ShadowColor','Surface','Normal']}
coverage_count=0;role_counts={str(k):0 for k in PALETTE};rough_min=255;metal_max=0;shadow_saturation=[]

for top in range(0,size[1],128):
    box=(0,top,size[0],min(size[1],top+128))
    maps={n:np.asarray(im.crop(box)) for n,im in inputs.items()}
    role=maps['MaterialRoles'][:,:,0];coverage=maps['MaterialRoles'][:,:,3]>0
    coverage_count+=int(coverage.sum())
    convex=maps['Curvature'][:,:,0:1].astype(np.float32)/255
    concave=maps['Curvature'][:,:,1:2].astype(np.float32)/255
    height=maps['WorldPosition'][:,:,2:3].astype(np.float32)/255
    base=np.zeros((*role.shape,3),np.float32);shadow=np.zeros_like(base)
    rough=np.full(role.shape,.88,np.float32)
    for code,p in PALETTE.items():
        selected=(role==code);role_counts[str(code)]+=int((selected&coverage).sum())
        edge=np.clip(convex*.24,0,.24)
        broad=np.clip((height-.5)*.055,-.025,.025)
        lit=mix(rgb(p['light']),rgb(p['highlight']),np.clip(edge+broad,0,.27))
        shaded=mix(rgb(p['shadow']),rgb(p['deep']),concave*.14)
        base[selected]=lit[selected];shadow[selected]=shaded[selected];rough[selected]=p['roughness']
    base[~coverage]=rgb(PALETTE[85]['light']);shadow[~coverage]=rgb(PALETTE[85]['shadow'])
    alpha=np.full((*role.shape,1),255,np.uint8)
    for label,data in [('BaseColor',base),('ShadowColor',shadow)]:
        data=np.concatenate([np.uint8(np.clip(data,0,1)*255+.5),alpha],axis=2)
        outputs[label].paste(Image.fromarray(data),box)
    # Numeric packing: R metallic=0; G real AO; B geometric relief influence; A roughness.
    surface=np.zeros((*role.shape,4),np.uint8)
    surface[:,:,1]=maps['AO'][:,:,0]
    surface[:,:,2]=np.uint8(np.clip(.32+convex[:,:,0]*.5+concave[:,:,0]*.18,0,1)*255+.5)
    surface[:,:,3]=np.uint8(rough*255+.5)
    surface[~coverage]=[0,255,82,224]
    outputs['Surface'].paste(Image.fromarray(surface),box)
    normal=maps['Normal'].copy();normal[:,:,3]=255;normal[~coverage]=[128,128,255,255]
    outputs['Normal'].paste(Image.fromarray(normal),box)
    if coverage.any():
        rough_min=min(rough_min,int(surface[:,:,3][coverage].min()))
        color=shadow[coverage];maximum=color.max(axis=1);minimum=color.min(axis=1)
        shadow_saturation.append([float(((maximum-minimum)/np.maximum(maximum,.001)).mean()),int(len(color))])

assert coverage_count>0 and sum(role_counts.values())==coverage_count,'UV role map contains unpainted or unknown opaque texels'
layers={}
for name in ['BaseColor','ShadowColor']:
    path=HERE/'Textures/PaintLayers'/f'{name}.png'
    if path.exists():
        layer=Image.open(path).convert('RGBA');assert layer.size==size,'Paint correction layer must match 4K atlas'
        outputs[name]=Image.alpha_composite(outputs[name],layer)
        layers[name]=hashlib.sha256(path.read_bytes()).hexdigest()
files=[save(im,'JadeScreen_'+name+'.png') for name,im in outputs.items()]
# Preserve exact traced veil artwork. Its UV/mask contract is independent of the opaque atlas.
veil=ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Textures/Proof/JadeScreenVeilMask.png'
target=OUT/'JadeScreen_VeilMask.png';shutil.copyfile(veil,target)
files.append(dict(path=str(target.relative_to(ROOT)).replace('\\','/'),size=list(Image.open(target).size),sha256=hashlib.sha256(target.read_bytes()).hexdigest()))
manifest=dict(stage='Step 5 anime paint',palette=PALETTE,atlas_size=list(size),files=files,paint_layers=layers,
    config_sha256=hashlib.sha256(CONFIG.read_bytes()).hexdigest(),
    atlas_contract_sha256=hashlib.sha256((WORK/'atlas-contract.json').read_bytes()).hexdigest(),
    input_hashes={n:hashlib.sha256((WORK/f'JadeScreen_{n}.png').read_bytes()).hexdigest() for n in names},
    surface_channels={'R':'metallic zero; shader does not sample metal reflection','G':'genuine Cycles AO','B':'geometric curvature relief influence','A':'roughness, high is matte'},
    base_color_space='sRGB',shadow_color_space='sRGB',normal_and_surface_space='linear numeric',
    role_codes=role_counts,covered_texels=coverage_count,metallic_max=metal_max,roughness_min_byte=rough_min,
    mean_shadow_saturation=sum(a*n for a,n in shadow_saturation)/sum(n for _,n in shadow_saturation),
    method='Role palettes plus gentle curvature/height-aware painted highlights. No directional light, HUD, watermark, screenshot pixels, random grain or black AO are painted into base color.',
    bake_provenance='uv_bake.py and its atlas metadata document actual AO, tangent normal and geometric curvature/depth fields.',
    remaining=['Entry/impact/break animation','Target-device performance acceptance'])
(HERE/'paint.manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
(REPORT/'paint.manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
# A small palette review is generated from the authored colors, separate from exported maps.
swatch=Image.new('RGB',(900,300))
for row,p in enumerate(PALETTE.values()):
    for col,key in enumerate(['highlight','light','shadow','deep']):
        swatch.paste(tuple(p[key]),(col*225,row*100,(col+1)*225,(row+1)*100))
swatch.save(REPORT/'paint-palette.png')
print(json.dumps(dict(status='PASS',atlas=list(size),covered_texels=coverage_count,files=len(files),metallic_max=0,roughness_min_byte=rough_min)))
