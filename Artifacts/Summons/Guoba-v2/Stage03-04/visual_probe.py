"""In-memory seated preview for visual iteration; never saves a blend."""
import sys,json
from pathlib import Path
import bpy
ROOT=Path(__file__).resolve().parents[4];SOURCE=ROOT/'ArtSource/Summons/Guoba-v2'
sys.path.insert(0,str(SOURCE/'scripts'))
import build_refined as build
import build_blockout as base
import guoba_refined_topology as topo
import guoba_preview_shader as shader
bpy.ops.wm.read_factory_settings(use_empty=True)
bc=json.loads((SOURCE/'config/guoba_blockout.json').read_text());rc=json.loads((SOURCE/'config/guoba_refined.json').read_text());sc=json.loads((SOURCE/'config/guoba_preview_shader.json').read_text())
rc['render']['resolution']=720;rc['render']['samples']=64;rc['render']['shadow_ray_count']=2
clay=base.material('ProbeClay',bc['clay']['color_srgb']);entries=[]
for pose in ('neutral','seated'):
 scene=bpy.data.scenes.new(pose);bpy.context.window.scene=scene;entries.append(topo.build_refined_character(scene,bc,rc,pose,clay))
build.normalize_entries(entries,bc['nominal_standing_height_m'])
entry=entries[1];build.configure_studio(entry,bc,rc,base);shader.apply_preview(entry,bc,sc);build.camera_view(entry,'three_quarter',base)
entry['scene'].render.filepath=str(Path(__file__).with_name('ShaderTests')/'seated_compact_check.png');bpy.ops.render.render(write_still=True,scene=entry['scene'].name)
print('VISUAL_PROBE_OK',flush=True)
