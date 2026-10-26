"""Exercise QA predicates against known failures before the final asset audit."""
import bpy, importlib.util, json, sys
from pathlib import Path
import numpy as np
HERE=Path(__file__).resolve().parent
def load(name,file):
    spec=importlib.util.spec_from_file_location(name,HERE/file);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
qa=load('animation_qa','independent_animation_qa.py');fbx=load('fbx_qa','independent_fbx_roundtrip.py')
cases=[]
def case(name,passed,detail=None):cases.append({'case':name,'pass':bool(passed),'detail':detail})
points=np.array([(0,0,0),(1,0,0),(0,1,0),(.8,.8,0),(1,.8,0),(.8,1,0)],dtype=float)
row={'coordinates':points,'faces':np.array([(0,1,2),(3,4,5)])}
r=qa.self_intersection(row);case('overlapping_AABBs_disjoint_triangles',r['nonadjacent_triangle_pairs']==0,r)
points[3:]=[(.2,.2,0),(.4,.2,0),(.2,.4,0)];r=qa.self_intersection(row)
case('coplanar_contained_triangle_detected',r['nonadjacent_triangle_pairs']>0,r)
points[3:]=[(.2,.2,-1),(.2,.2,1),(.5,.5,0)];r=qa.self_intersection(row)
case('crossing_triangle_detected',r['nonadjacent_triangle_pairs']>0,r)
a=[[0,0,0,.1,.2],[0,0,0,.3,.4],[1,0,0,1,1]]
b=[[.000001,0,0,.1,.200001],[0,0,0,.3,.4],[1,0,0,1,1]]
r=fbx.tolerant_pairs(a,b,with_uv=True);case('tiny_export_float_error_allowed',r['pass'],r)
b[1][3]=.7;r=fbx.tolerant_pairs(a,b,with_uv=True);case('corrupted_UV_detected',not r['pass'],r)
data=bpy.data.armatures.new('QA_Armature');arm=bpy.data.objects.new('QA_Armature',data);bpy.context.collection.objects.link(arm);bpy.context.view_layer.objects.active=arm;arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT');bone=data.edit_bones.new('Root');bone.head=(0,0,0);bone.tail=(0,0,1);bpy.ops.object.mode_set(mode='POSE')
arm.pose.bones['Root'].rotation_mode='XYZ'
for frame in (1,31):arm.pose.bones['Root'].rotation_euler=(0,0,0);arm.pose.bones['Root'].keyframe_insert('rotation_euler',frame=frame)
action=arm.animation_data.action;action.name='QA_Idle';bpy.ops.object.mode_set(mode='OBJECT')
qa.set_action(arm,action);fc=fbx.action_curves(action)
case('Blender_5_1_layered_action_API',len(fc)==3 and qa.clip_role(action)=='idle',{'curve_count':len(fc),'slot_count':len(action.slots)})
case('despawn_role_not_confused_with_spawn',qa.clip_role(type('Action',(),{'name':'Guoba_Despawn','get':lambda self,k,default:default})())=='despawn')
out={'pass':all(c['pass'] for c in cases),'checks':cases}
(HERE/'qa_predicate_checks.json').write_text(json.dumps(out,indent=2));print(json.dumps(out,indent=2))
if not out['pass']:raise RuntimeError('QA predicates failed their own known-case checks')
