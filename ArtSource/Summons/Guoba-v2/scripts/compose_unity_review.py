"""Compose the verified Unity import review without changing its renders."""
from pathlib import Path
import hashlib,json
from PIL import Image,ImageDraw,ImageFont,ImageOps

SOURCE=Path(__file__).resolve().parents[1]
ARTIFACTS=SOURCE.parents[2]/'Artifacts/Summons/Guoba-v2/Stage07-08'
FOLDER=ARTIFACTS/'Unity'
BG='#101b2a';PANEL='#1b2b40';TEXT='#edf2f8';MUTED='#b7c7da';GOLD='#f7c764';CYAN='#83d7ea'

def sha(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()
def font(size,bold=False):return ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib.ttf' if bold else 'segoeui.ttf'),size)
def text(im,xy,value,size=25,color=TEXT,bold=False):ImageDraw.Draw(im).text(xy,value,font=font(size,bold),fill=color)

def fit(im,path,box):
    x,y,w,h=box;pic=Image.open(path).convert('RGB')
    # Preserve the full frame so airborne and shrinking poses remain comparable.
    pic=ImageOps.contain(pic,(w,h),Image.Resampling.LANCZOS)
    ImageDraw.Draw(im).rounded_rectangle((x,y,x+w,y+h),radius=16,fill=PANEL)
    im.paste(pic,(x+(w-pic.width)//2,y+(h-pic.height)//2))

def main():
    validation=json.loads((FOLDER/'unity_delivery_validation.json').read_text())
    imported=json.loads((FOLDER/'unity_import_validation.json').read_text())
    if validation['status']!='PASS':raise ValueError('Unity delivery is not verified')
    for name,digest in validation['render_sha256'].items():
        if sha(FOLDER/name)!=digest:raise ValueError('Unity render changed '+name)
    board=Image.new('RGB',(2600,1840),BG)
    text(board,(50,28),'GUOBA  /  STEP 8  /  UNITY IMPORT AND MATERIAL REVIEW',24,GOLD,True)
    text(board,(50,78),'Exported rig and clips in Unity URP',52,TEXT,True)
    text(board,(50,153),'Unity 6000.3.4f1, URP 17.3, Direct3D11, active Gamma. Authored colors survive the import.',26,MUTED)
    panels=[('IDLE  /  IMPORTED SKIN','Guoba_Idle_00.png'),('SUMMON  /  AIRBORNE','Guoba_Summon_01.png'),('ATTACK  /  FIRE TIMING PROOF','Guoba_Attack_02.png')]
    for i,(label,name) in enumerate(panels):
        x=50+850*i;text(board,(x,238),label,27,GOLD,True);fit(board,FOLDER/name,(x,291,800,800))
    text(board,(50,1140),'CHECKED ON THE IMPORTED ASSET',31,CYAN,True)
    items=['23-bone Generic avatar; 21 meshes across three LODs; all skin weights normalized with at most four influences.',
      'Idle 2.0 s loop; Summon 1.0 s; Attack 1.5 s; Despawn 0.6 s. Animator state playback and Root travel verified.',
      'Animated culling bounds contain sampled deformations. Base, shadow and control maps match source SHA hashes.',
      'LOD0: 217,056 tris   |   LOD1: 54,264 tris   |   LOD2: 13,236 tris   |   optional fire preview: at most 96 tris.',
      'Closed cream muzzle with no visible mouth. Fire is an authored socket/timing preview, not the final game effect.']
    for i,item in enumerate(items):text(board,(50,1200+i*60),item,26,TEXT)
    text(board,(50,1550),'Delivery: separate GuobaV2 prefab, controller, clips, maps, materials, shaders and review scene.',27,GOLD,True)
    text(board,(50,1610),'The existing Guoba gameplay prefab/profile and live editor Play session are unchanged.',26,MUTED)
    text(board,(50,1705),'Images: imported CPU BakeMesh samples rendered through URP; Animator playback is tested separately.',23,MUTED)
    text(board,(50,1744),'Frame time, other graphics APIs, player-build stripping, final VFX/audio and battle-profile hookup remain outside this validation.',23,MUTED)
    path=ARTIFACTS/'08_unity_export_review.png';board.save(path)
    result={'board':str(path),'sha256':sha(path),'unity_delivery_validation_sha256':sha(FOLDER/'unity_delivery_validation.json'),'fbx_sha256':validation['source_fbx_sha256']}
    (ARTIFACTS/'unity_review_board_manifest.json').write_text(json.dumps(result,indent=2));print(json.dumps(result,indent=2))

if __name__=='__main__':main()
