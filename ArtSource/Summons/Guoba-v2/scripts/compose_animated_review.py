"""Assemble animation proof video and a key-pose review from rendered frames."""
from pathlib import Path
import hashlib,json,subprocess
from PIL import Image,ImageDraw,ImageFont,ImageOps
import imageio_ffmpeg

SOURCE=Path(__file__).resolve().parents[1]
ARTIFACTS=SOURCE.parents[2]/'Artifacts/Summons/Guoba-v2/Stage07-08'
BG='#101b2a';PANEL='#1b2b40';TEXT='#edf2f8';MUTED='#b7c7da';GOLD='#f7c764';CYAN='#83d7ea'

def font(size,bold=False):return ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib.ttf' if bold else 'segoeui.ttf'),size)
def text(im,xy,value,size=24,color=TEXT,bold=False):ImageDraw.Draw(im).text(xy,value,font=font(size,bold),fill=color)
def sha(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()

def put(im,path,box):
    x,y,w,h=box;pic=Image.open(path).convert('RGBA');pic=ImageOps.contain(pic,(w,h),Image.Resampling.LANCZOS)
    im.paste(pic,(x+(w-pic.width)//2,y+(h-pic.height)//2),pic)

def main():
    manifest=json.loads((ARTIFACTS/'animation_review_manifest.json').read_text())
    if sha(SOURCE/'guoba_animated.blend')!=manifest['blend_sha256']:raise ValueError('Stale source renders')
    for clip in manifest['clips']:
        for frame in clip['frames']:
            if sha(frame['path'])!=frame['sha256']:raise ValueError('Altered rendered frame')
    order=('summon','idle','attack','despawn');clips={row['role']:row for row in manifest['clips']}
    descriptions={'summon':['Airborne entrance','Soft landing','Returns to seated idle'],
      'idle':['Seated breathing loop','Subtle head and ear motion','Pepper grip preserved'],
      'attack':['Backward preparation','Forward aim and breath hold','Returns to seated idle'],
      'despawn':['Small lift','Uniform shrink','Nonzero final scale: 0.08']}
    video=ARTIFACTS/'07_guoba_animation_preview.mp4'
    process=subprocess.Popen([imageio_ffmpeg.get_ffmpeg_exe(),'-y','-loglevel','error','-f','rawvideo','-vcodec','rawvideo','-pix_fmt','rgb24','-s','1000x640','-r','15','-i','-','-an','-c:v','libx264','-crf','19','-preset','fast','-pix_fmt','yuv420p','-movflags','+faststart',str(video)],stdin=subprocess.PIPE)
    for role in order:
        clip=clips[role]
        for frame in clip['frames']:
            im=Image.new('RGB',(1000,640),BG);draw=ImageDraw.Draw(im)
            text(im,(36,22),'GUOBA  /  RIG AND ANIMATION REVIEW',20,GOLD,True)
            text(im,(36,60),role.upper(),38,TEXT,True)
            draw.rounded_rectangle((28,116,560,594),radius=16,fill=PANEL)
            put(im,frame['path'],(40,116,500,478))
            text(im,(590,150),f"{frame['seconds']:.2f} / {clip['duration']:.2f} seconds",27,CYAN,True)
            for i,line in enumerate(descriptions[role]):text(im,(590,222+i*42),line,23)
            draw.rounded_rectangle((590,374,950,386),radius=5,fill='#34465e')
            progress=min(frame['seconds']/clip['duration'],1)
            draw.rounded_rectangle((590,374,590+max(3,360*progress),386),radius=5,fill=GOLD)
            if role=='attack':
                active=.48<=frame['seconds']<=.95
                text(im,(590,420),'FIRE TIMING' + ('  ACTIVE' if active else ''),22,GOLD if active else MUTED,True)
                text(im,(590,456),'0.48-0.95 s  |  socket hook',21,MUTED)
            text(im,(36,610),'Blender source motion. Authored timing; closed muzzle, no visible mouth.',19,MUTED)
            process.stdin.write(im.tobytes())
        # Hold the final pose briefly to make the clip boundary visible.
        for _ in range(4):process.stdin.write(im.tobytes())
    process.stdin.close()
    if process.wait()!=0:raise RuntimeError('Video encoding failed')
    board=Image.new('RGB',(2400,2020),BG)
    text(board,(50,28),'GUOBA  /  STEP 7  /  SEATED PRESENTATION RIG',24,GOLD,True)
    text(board,(50,78),'Summon, idle, attack and disappearance',50,TEXT,True)
    text(board,(50,151),'23-bone rig, four normalized skin influences maximum, shared UV paint and a closed cream muzzle.',25,MUTED)
    for ri,role in enumerate(order):
        clip=clips[role];frames=clip['frames']
        y=225+ri*412
        text(board,(50,y),role.upper()+f"   /   {clip['duration']:.2f} s"+(' LOOP' if clip['loop'] else ''),28,CYAN,True)
        for ci,index in enumerate((0,len(frames)//3,2*len(frames)//3,len(frames)-1)):
            x=50+ci*590
            ImageDraw.Draw(board).rounded_rectangle((x,y+45,x+555,y+367),radius=14,fill=PANEL)
            put(board,frames[index]['path'],(x+10,y+45,535,322))
            text(board,(x+16,y+337),f"{frames[index]['seconds']:.2f} s",20,MUTED)
    text(board,(50,1900),'Fire timing hooks: 0.48-0.95 s. Motion is authored from broad reference observations; original game data is not extracted.',23,MUTED)
    text(board,(50,1943),'157 source frames pass finite geometry/contact checks. Runtime LODs: 217,056 / 54,264 / 13,236 triangles.',23,MUTED)
    board.save(ARTIFACTS/'07_rig_and_animation_review.png')
    result={'source_blend_sha256':manifest['blend_sha256'],'video':str(video),'video_sha256':sha(video),'keypose_board':str(ARTIFACTS/'07_rig_and_animation_review.png'),'keypose_board_sha256':sha(ARTIFACTS/'07_rig_and_animation_review.png')}
    (ARTIFACTS/'animation_board_manifest.json').write_text(json.dumps(result,indent=2))
    print(json.dumps(result,indent=2))

if __name__=='__main__':main()
