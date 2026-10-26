"""Deterministic seated Guoba rig with explicit anatomical skinning.

Weights follow the reviewed socket/routing loops. No automatic heat weights or
mesh remeshing is used; cage/UV indices and the earlier source remain intact.
"""
from __future__ import annotations
import json, math
from collections import defaultdict
import bpy
from mathutils import Vector

OWNER='GuobaV2_Stage07_SeatedRig'

def average(points):
    return sum(points,Vector())/len(points)

def smooth(t):
    t=max(0,min(1,t));return t*t*(3-2*t)

def _loop_center(obj,name):
    loops=json.loads(obj['topology_loops'])
    return average([obj.data.vertices[i].co for i in loops[name]])

def create_bones(scene,parts,anchors):
    body=next(o for o in parts if o.get('guoba_region')=='torso')
    head=next(o for o in parts if o.get('guoba_region')=='head')
    data=bpy.data.armatures.new('GuobaV2_Seated_Skeleton')
    rig=bpy.data.objects.new('Guoba_Rig',data);scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active=rig;rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    names=[]
    def bone(name,point,tail,parent=None,deform=True):
        b=data.edit_bones.new(name);b.head=point;b.tail=tail;b.roll=0
        if (b.tail-b.head).length<.01:b.tail=b.head+Vector((0,0,.05))
        if parent:b.parent=data.edit_bones[parent]
        b.use_connect=False;b.use_deform=deform;names.append(name)
        return b
    z=Vector((0,0,1));bc=Vector(anchors['torso_center']);hc=Vector(anchors['head_center'])
    bone('Root',(0,0,0),(0,0,.16))
    bone('Pelvis',bc-z*.21,bc-z*.07,'Root')
    bone('Spine',bc-z*.07,bc+z*.15,'Pelvis')
    bone('Chest',bc+z*.15,bc+z*.30,'Spine')
    bone('Neck',hc-z*.39,hc-z*.27,'Chest')
    bone('Head',hc-z*.27,hc+z*.25,'Neck')
    for side in ('L','R'):
        shoulder=_loop_center(body,'Shoulder_Transition.'+side)
        elbow=_loop_center(body,'Elbow.'+side)
        wrist=_loop_center(body,'Wrist.'+side)
        tip=_loop_center(body,'Palm_End.'+side)
        bone('UpperArm.'+side,shoulder,elbow,'Chest')
        bone('Forearm.'+side,elbow,wrist,'UpperArm.'+side)
        bone('Hand.'+side,wrist,tip,'Forearm.'+side)
        hip=_loop_center(body,'Hip_Transition.'+side)
        knee=_loop_center(body,'Knee.'+side)
        ankle=_loop_center(body,'Ankle.'+side)
        foot=Vector(anchors['feet'][side]['center'])
        bone('Thigh.'+side,hip,knee,'Pelvis')
        bone('Shin.'+side,knee,ankle,'Thigh.'+side)
        bone('Foot.'+side,ankle,foot+Vector((0,-.08,.02)),'Shin.'+side)
        earbase=_loop_center(head,'Ear_Socket.'+side)
        eartip=_loop_center(head,'Ear_End.'+side)
        bone('Ear.'+side,earbase,eartip,'Head')
    tailbase=_loop_center(body,'Tail_Socket');tailend=_loop_center(body,'Tail_End')
    bone('Tail',tailbase,tailend,'Pelvis')
    pepper=Vector(anchors['chili_center'])
    bone('Pepper',pepper,pepper+z*.15,'Chest')
    fire=Vector(anchors['fire_emission'])
    bone('FireSocket',fire,fire+Vector((0,-.13,0)),'Head',False)
    bpy.ops.object.mode_set(mode='OBJECT')
    for p in rig.pose.bones:p.rotation_mode='XYZ'
    rig.show_in_front=True;data.display_type='BBONE'
    rig['generator']=OWNER
    rig['face_policy']='Closed cream muzzle with no visible mouth or mouth animation'
    rig['bind_pose']='Approved textured seated pose; meter transforms applied; Z-up, -Y front'
    rig['bone_names']=json.dumps(names)
    return rig

def region_indices(obj,name):
    group=obj.vertex_groups.get(name)
    if not group:return []
    return [v.index for v in obj.data.vertices if any(g.group==group.index and g.weight>0 for g in v.groups)]

def bind_weights(parts,rig,anchors):
    names=[b.name for b in rig.data.bones if b.use_deform]
    reports=[];bc=Vector(anchors['torso_center'])
    for obj in parts:
        role=obj.get('guoba_region','')
        # Retain anatomical guide groups when their old names match bone names.
        for group in list(obj.vertex_groups):
            if group.name in names:group.name='GUIDE_'+group.name
        weights=[{} for _ in obj.data.vertices]
        def assign(indices,pairs):
            values={name:max(0,float(value)) for name,value in pairs.items() if value>1e-8}
            total=sum(values.values())
            if not total:raise ValueError('Empty skin assignment')
            values={n:v/total for n,v in values.items()}
            for index in indices:weights[index]=values.copy()
        if role=='torso':
            for vertex in obj.data.vertices:
                dz=vertex.co.z-bc.z
                if dz<.02:
                    t=smooth((dz+.18)/.20);weights[vertex.index]={'Pelvis':1-t,'Spine':t}
                else:
                    t=smooth((dz-.02)/.22);weights[vertex.index]={'Spine':1-t,'Chest':t}
            loops=json.loads(obj['topology_loops'])
            for side in ('L','R'):
                assign(region_indices(obj,'arm.'+side),{'UpperArm.'+side:1})
                assign(region_indices(obj,'hand.'+side),{'Hand.'+side:1})
                assign(region_indices(obj,'leg.'+side),{'Thigh.'+side:1})
                assign(region_indices(obj,'foot.'+side),{'Foot.'+side:1})
                assign(loops['Arm.'+side+'_Socket_Collar'],{'Chest':.85,'UpperArm.'+side:.15})
                for i in range(19):
                    if i<5:
                        t=smooth(i/4);pairs={'Chest':1-t,'UpperArm.'+side:t}
                    elif i<8:pairs={'UpperArm.'+side:1}
                    elif i<=10:
                        t=(i-7)/4;pairs={'UpperArm.'+side:1-t,'Forearm.'+side:t}
                    elif i<16:pairs={'Forearm.'+side:1}
                    else:
                        t=(i-15)/3;pairs={'Forearm.'+side:1-t,'Hand.'+side:t}
                    assign(loops['Arm.'+side+'_Routing_%02d'%i],pairs)
                assign(region_indices(obj,'Hand.'+side+'_Tip'),{'Hand.'+side:1})
                assign(loops['Hip_Socket.'+side],{'Pelvis':1})
                assign(loops['Leg.'+side+'_Socket_Collar'],{'Pelvis':.85,'Thigh.'+side:.15})
                for i in range(19):
                    if i<5:
                        t=smooth(i/4);pairs={'Pelvis':1-t,'Thigh.'+side:t}
                    elif i<8:pairs={'Thigh.'+side:1}
                    elif i<=10:
                        t=(i-7)/4;pairs={'Thigh.'+side:1-t,'Shin.'+side:t}
                    elif i<16:pairs={'Shin.'+side:1}
                    else:
                        t=(i-15)/3;pairs={'Shin.'+side:1-t,'Foot.'+side:t}
                    assign(loops['Leg.'+side+'_Routing_%02d'%i],pairs)
                assign(region_indices(obj,'Sole_Pole.'+side),{'Foot.'+side:1})
            assign(region_indices(obj,'tail'),{'Tail':1})
            for i in range(5):
                t=smooth((i+1)/3);assign(loops['Tail_Routing_%02d'%i],{'Pelvis':1-t,'Tail':t})
            assign(region_indices(obj,'Tail_Tip'),{'Tail':1})
        elif role=='head':
            assign(range(len(weights)),{'Head':1})
            loops=json.loads(obj['topology_loops'])
            for side in ('L','R'):
                assign(region_indices(obj,'ear.'+side),{'Ear.'+side:1})
                assign(loops['Ear.'+side+'_Socket_Collar'],{'Head':.9,'Ear.'+side:.1})
                for i in range(6):
                    t=smooth((i+1)/3);assign(loops['Ear.'+side+'_Routing_%02d'%i],{'Head':1-t,'Ear.'+side:t})
                assign(region_indices(obj,'Ear.'+side+'_Tip'),{'Ear.'+side:1})
        else:assign(range(len(weights)),{'Pepper' if role in ('chili','stem') else 'Head':1})
        for name in names:obj.vertex_groups.new(name=name)
        for index,pairs in enumerate(weights):
            assign([index],pairs)
            for name,value in weights[index].items():obj.vertex_groups[name].add([index],value,'REPLACE')
        arm=obj.modifiers.new('Guoba_Explicit_Skin','ARMATURE');arm.object=rig;arm.use_deform_preserve_volume=False
        # Subdivision precedes skin, matching the baked export meshes.
        obj.parent=rig;obj['skin_policy']='Explicit socket/ring weights; linear skin; at most four normalized bone influences'
        reports.append({'object':obj.name,'vertices':len(weights),'max_influences':max(sum(v>1e-7 for v in w.values()) for w in weights),'max_weight_sum_error':max(abs(sum(w.values())-1) for w in weights)})
    return reports

def prune_skin(obj,rig,limit=4):
    bones={g.index:g for g in obj.vertex_groups if g.name in rig.data.bones and rig.data.bones[g.name].use_deform}
    weights=[]
    for v in obj.data.vertices:
        pairs=sorted([(bones[g.group].name,g.weight) for g in v.groups if g.group in bones and g.weight>1e-8],key=lambda p:p[1],reverse=True)[:limit]
        total=sum(w for _,w in pairs)
        if total<1e-8:raise ValueError('Unweighted export vertex '+obj.name)
        weights.append([(name,w/total) for name,w in pairs])
    for group in list(obj.vertex_groups):
        if group.name not in rig.data.bones:obj.vertex_groups.remove(group)
    for group in obj.vertex_groups:group.remove(range(len(obj.data.vertices)))
    for index,pairs in enumerate(weights):
        for name,value in pairs:obj.vertex_groups[name].add([index],value,'REPLACE')
    return {'vertices':len(weights),'max_influences':max(len(w) for w in weights),'max_weight_sum_error':max(abs(sum(v for _,v in w)-1) for w in weights)}
