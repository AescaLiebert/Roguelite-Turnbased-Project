"""Render the saved source actions without regenerating or saving the blend."""
import argparse, hashlib, json, math, sys
from pathlib import Path
import bpy

SOURCE=Path(__file__).resolve().parents[1]
ARTIFACTS=SOURCE.parents[2]/'Artifacts/Summons/Guoba-v2/Stage07-08'

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    parser=argparse.ArgumentParser();parser.add_argument('--quick',action='store_true')
    opt=parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    blend=SOURCE/'guoba_animated.blend';before=sha(blend)
    bpy.ops.wm.open_mainfile(filepath=str(blend))
    scene=bpy.data.scenes['GuobaV2_Animated'];bpy.context.window.scene=scene
    rig=next(o for o in scene.objects if o.type=='ARMATURE')
    for track in rig.animation_data.nla_tracks:track.mute=True
    scene.render.resolution_x=scene.render.resolution_y=480
    scene.eevee.taa_render_samples=16
    scene.camera.data.ortho_scale*=1.25
    scene.camera.location.z+=.18
    folder=ARTIFACTS/'AnimationFrames';folder.mkdir(exist_ok=True)
    config=json.loads((SOURCE/'config/guoba_animation.json').read_text())
    manifest={'blend_sha256':before,'fps':15,'resolution':[480,480],'clips':[]}
    for clip in config['clips']:
        action=bpy.data.actions[clip['name']];rig.animation_data.action=action
        if action.slots:rig.animation_data.action_slot=action.slots[0]
        directory=folder/clip['role'];directory.mkdir(exist_ok=True)
        frames=list(range(1,round(clip['duration']*30)+2,2))
        if frames[-1]!=round(clip['duration']*30)+1:frames.append(round(clip['duration']*30)+1)
        if opt.quick:frames=[frames[0],frames[len(frames)//2],frames[-1]]
        rows=[]
        for i,frame in enumerate(frames):
            scene.frame_set(frame);bpy.context.view_layer.update()
            path=directory/f'{i:03d}.png';scene.render.filepath=str(path)
            bpy.ops.render.render(write_still=True)
            rows.append({'index':i,'source_frame':frame,'seconds':(frame-1)/30,'path':str(path),'sha256':sha(path)})
            print('ANIMATION_REVIEW_FRAME',clip['role'],frame,flush=True)
        manifest['clips'].append({'role':clip['role'],'name':clip['name'],'duration':clip['duration'],'loop':clip['loop'],'frames':rows})
    if sha(blend)!=before:raise RuntimeError('Saved blend changed')
    manifest['blend_unchanged']=True
    (ARTIFACTS/'animation_review_manifest.json').write_text(json.dumps(manifest,indent=2))
    print('ANIMATION_REVIEW_COMPLETE',flush=True)

if __name__=='__main__':main()
