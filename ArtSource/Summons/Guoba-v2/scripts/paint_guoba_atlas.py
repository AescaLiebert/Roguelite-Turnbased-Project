"""Rasterize editable, authored Guoba paint strokes onto the exact UV surface.

Run with ordinary Python + numpy/Pillow/OpenCV, called by build_textured.py.
UVs, evaluated bind-pose positions and material-region tags come from Blender.
Nothing here samples lit reference pixels or bakes studio illumination.
"""
from __future__ import annotations
import argparse, hashlib, json, math, time, os
from pathlib import Path
import numpy as np
import cv2
from PIL import Image, ImageDraw

def smooth(x,a,b):
    t=np.clip((x-a)/max(b-a,1e-9),0,1)
    return t*t*(3-2*t)

def ellipse(x,z,cx,cz,rx,rz,soft=.025,rotation=0):
    dx,dz=x-cx,z-cz
    if rotation:
        angle=math.radians(rotation); c,s=math.cos(angle),math.sin(angle)
        dx,dz=c*dx+s*dz,-s*dx+c*dz
    q=np.sqrt((dx/rx)**2+(dz/rz)**2)
    return 1-smooth(q,1-soft,1+soft)

def stroke(x,y,points,width,soft=.003):
    distance=np.full(len(x),np.inf,dtype=np.float32)
    for (ax,ay),(bx,by) in zip(points,points[1:]):
        dx,dy=bx-ax,by-ay
        t=np.clip(((x-ax)*dx+(y-ay)*dy)/max(dx*dx+dy*dy,1e-10),0,1)
        d=np.sqrt((x-ax-t*dx)**2+(y-ay-t*dy)**2)
        np.minimum(distance,d,out=distance)
    return 1-smooth(distance,width-soft,width+soft)

def mix(colour,other,alpha):
    return colour*(1-alpha[:,None])+np.asarray(other,dtype=np.float32)*alpha[:,None]

def frame(points,center,radii=(1,1,1),rotation=(0,0,0)):
    q=points-np.array(center,dtype=np.float32)
    # mathutils Euler XYZ = Rz Ry Rx; q @ R is the inverse frame.
    x,y,z=rotation; cx,sx=math.cos(x),math.sin(x);cy,sy=math.cos(y),math.sin(y);cz,sz=math.cos(z),math.sin(z)
    rx=np.array([[1,0,0],[0,cx,-sx],[0,sx,cx]])
    ry=np.array([[cy,0,sy],[0,1,0],[-sy,0,cy]])
    rz=np.array([[cz,-sz,0],[sz,cz,0],[0,0,1]])
    q=(q@(rz@ry@rx))/np.asarray(radii)
    return q[:,0],q[:,1],q[:,2]

class Painter:
    def __init__(self,manifest,paint,preview,block):
        self.a=manifest['anchors']; self.paint=paint;self.preview=preview; self.block=block
        self.palette={k:np.array([v['lit'],v['shadow']],dtype=np.float32) for k,v in paint['palette_srgb'].items()}

    def colours(self,points,region):
        family,_,side=region.partition('.'); a=self.a;cfg=self.preview
        name={'muzzle':'cream','eye':'cream','nose':'nose','chili':'chili','stem':'stem','tail':'cocoa'}.get(family,'gold')
        count=len(points)
        colour=np.broadcast_to(self.palette[name][None,:,:],(count,2,3)).copy()
        control=np.empty((count,4),np.float32);control[:]=[1,.28,0,1]
        def layer(name,alpha):
            nonlocal colour
            alpha=np.clip(alpha,0,1)
            colour=colour*(1-alpha[:,None,None])+self.palette[name][None,:,:]*alpha[:,None,None]
        if family=='head':
            h={**cfg['head'],**self.paint['head_adjustments']}
            x,y,z=frame(points,a['head_center']);gate=1-smooth(y/a['head_radii'][1],h['front_gate_full_y_normalized'],h['front_gate_start_y_normalized'])
            spacing=self.block['head']['eye_spacing']/2
            cheek=np.maximum(*[ellipse(x,z,sign*spacing*h['cheek_x_multiplier'],h['cheek_z_offset'],*h['cheek_radius'],.70) for sign in (-1,1)])
            layer('orange',cheek*gate*h['cheek_opacity'])
            lobes=np.maximum(*[ellipse(x,z,sign*spacing,h['mask_lobe_z_offset'],*h['mask_lobe_radius'],h['edge_softness'],rotation=sign*h['mask_lobe_rotation_degrees']) for sign in (-1,1)])
            squared=np.minimum((x/h['mask_bridge_half_width'])**2,1)
            top=h['mask_bridge_top_center_z']+squared*h['mask_bridge_top_edge_rise']
            bottom=h['mask_bridge_bottom_center_z']+squared*h['mask_bridge_bottom_edge_rise']
            edge=h['mask_bridge_edge_softness']
            bridge=(1-smooth(z-top,-edge,edge))*smooth(z-bottom,-edge,edge)*(1-smooth(np.abs(x),h['mask_bridge_half_width']-edge,h['mask_bridge_half_width']+edge))
            layer('cocoa',np.maximum(lobes,bridge)*gate)
            for sign in (-1,1):
                layer('cream',ellipse(x,z,sign*spacing,h['eye_z_offset'],*h['eye_radius'],h['edge_softness'])*gate)
                layer('cocoa',ellipse(x,z,sign*spacing*h['brow_x_multiplier'],h['brow_z_offset'],*h['brow_radius'],h['edge_softness'],rotation=-sign*h['brow_rotation_degrees'])*gate)
            outer=ellipse(x,z,0,h['forehead_z_offset'],*h['forehead_outer_radius'],h['edge_softness'])
            inner=ellipse(x,z,0,h['forehead_inner_z_offset'],*h['forehead_inner_radius'],h['edge_softness'])
            layer('cream',np.maximum(outer-inner,0)*gate)
        elif family=='ear':
            center=a['ears'][side]['center']
            x,y,z=frame(points,center)
            layer('ochre',ellipse(x,z,0,0,*cfg['head']['ear_inner_radius'],.09)*(1-smooth(y,-.025,.012)))
        elif family=='torso':
            x,y,z=frame(points,a['torso_center'],a['torso_radii']);c=cfg['belly']
            gate=1-smooth(y,c['front_gate_full_y_normalized'],c['front_gate_start_y_normalized'])
            belly=ellipse(x,z,0,c['center_z_fraction'],c['radius_x_fraction'],c['radius_z_fraction'],c['edge_softness'])*gate
            layer('cream',belly)
            motifs=self.paint['provisional_motifs']
            if motifs['enabled']:
                if motifs['belly_knot']:
                    t=np.linspace(0,math.tau,81)
                    curve=list(zip(.225*np.sin(t),.29+.072*np.sin(2*t)))
                    outer=stroke(x,z,curve,.025,.004);inner=stroke(x,z,curve,.011,.003)
                    layer('knot',outer*belly*.82);layer('cream',inner*belly*.52)
                if motifs['back_emblem']:
                    # Editable Geo-inspired back spiral from the fanart reference.
                    back=smooth(y,.12,.45)
                    curve=[(0,.93),(0,.36),(-.34,.08),(0,-.26),(.39,.08),(.12,.34),(-.05,.18),(.13,.02),(.25,.11)]
                    layer('motif',stroke(x,z,curve,.073,.007)*back)
        elif family in ('arm','leg','hand'):
            c=cfg['limbs'];side=side or 'L'
            if family in ('arm','hand'):
                start=np.array(a['wrists'][side]);end=np.array(a['shoulders'][side]);boundary=c['arm_dark_end_fraction'];width=c['arm_cream_band_fraction']
            else:
                start=np.array(a['ankles'][side]);end=np.array(a['hips'][side]);boundary=c['leg_dark_end_fraction'];width=c['leg_cream_band_fraction']
            axis=end-start;length=np.linalg.norm(axis);axis/=length
            t=(points-start)@axis/length
            if family=='hand':
                colour[:]=self.palette['cocoa']
                x,y,z=frame(points,a['palms'][side],(self.block['limbs']['hand_width']/2,.115,.145))
                palm=ellipse(x,z,0,-.05,.74,.82,.04)*(1-smooth(y,-.62,-.30))
                # A cream distal mitten cap remains visible when the hands aim
                # forward around the pepper. A side-only wash disappears in
                # that pose even with correct UV transfer.
                tip=a['palms'][side]
                outward=np.asarray(tip)-start;outward/=np.linalg.norm(outward)
                distal=(points-start)@outward
                cap=smooth(distal,.018,.042)
                layer('cream',np.maximum(palm,cap))
                control[:,0]=.97
            else:
                dark=1-smooth(t,boundary-.018,boundary+.018)
                layer('cocoa',dark)
                layer('cream',1-smooth(np.abs(t-boundary),width*.35,width*.65))
                if family=='arm' and self.paint['provisional_motifs']['enabled']:
                    x,y,z=frame(points,start)
                    front=1-smooth(y,-.075,-.025)
                    # Warm forearm medallion and sharp ivory lower points.
                    circle=ellipse(x,t,0,.09,.068,.115,.035)
                    inset=ellipse(x,t,0,.09,.042,.072,.04)
                    layer('ochre',np.maximum(circle-inset,0)*front*dark)
                    if self.paint['provisional_motifs']['shoulder_stars']:
                        sx,sy,sz=frame(points,a['shoulders'][side],(.2,.17,.22))
                        diamond=(np.abs(sx)+np.abs(sz))
                        star=1-smooth(diamond,.60,.68)
                        layer('motif',star*(1-smooth(sy,-.45,-.1))*.60)
                if family=='leg' and self.paint['provisional_motifs']['enabled']:
                    x,y,z=frame(points,start)
                    wave=.055+.025*np.cos((x/.115)*math.pi)
                    layer('ochre',(1-smooth(np.abs(t-wave),.018,.03))*dark)
        elif family=='foot':
            foot=a['feet'][side]; c=cfg['limbs']
            x,y,z=frame(points,foot['center'],foot['radii'],foot['rotation_euler'])
            boundary=c['foot_dark_height_normalized']
            layer('cocoa',1-smooth(z,boundary-.03,boundary+.03))
            layer('cream',1-smooth(np.abs(z-boundary),c['foot_cream_band_width_normalized']*.3,c['foot_cream_band_width_normalized']*.6))
            sole=ellipse(x,y,0,0,*c['sole_cream_radius'],.03)*(1-smooth(z,c['sole_full_z_normalized'],c['sole_start_z_normalized']))
            layer('cream',sole)
            pads=ellipse(x,y,*c['sole_main_pad'],c['edge_softness'])
            for pad in c['sole_toe_pads']: np.maximum(pads,ellipse(x,y,*pad,c['edge_softness']),out=pads)
            layer('cocoa',pads*sole)
            if self.paint['provisional_motifs']['enabled']:
                # Painted cuff curl, kept clear of the sole itself.
                curve=[(-.68,.11),(-.42,.04),(-.22,.14),(0,.02),(.24,.10),(.45,.02),(.65,.11)]
                curl=stroke(x,z,curve,.035,.009)*(1-sole)*smooth(y,-.8,-.5)
                layer('ochre',curl)
        elif family=='chili':
            x,y,z=frame(points,a['chili_center'])
            t=x/self.block['chili']['length']+.5;c=cfg['chili']
            layer('chili_orange',1-smooth(t,c['orange_stem_end_fraction']-c['transition_width']/2,c['orange_stem_end_fraction']+c['transition_width']/2))
            control[:]=[1,.16,.34,1]
        elif family in ('eye','nose','muzzle'):
            control[:]=[1,.08,.08 if family=='nose' else 0,0 if family=='eye' else 1]
        elif family=='stem': control[:]=[1,.14,.12,1]
        return np.clip(colour,0,1),control

def rasterize(data,resolution):
    positions=np.zeros((resolution,resolution,3),np.float32)
    region_at=np.full((resolution,resolution),-1,np.int16)
    overlap_samples=0
    for index,(points,uv,region) in enumerate(zip(data['positions'],data['uvs'],data['regions'])):
        uv=uv*resolution-.5
        low=np.maximum(np.ceil(uv.min(0)).astype(int),0);high=np.minimum(np.floor(uv.max(0)).astype(int),resolution-1)
        if np.any(high<low): continue
        (ax,ay),(bx,by),(cx,cy)=uv
        den=(by-cy)*(ax-cx)+(cx-bx)*(ay-cy)
        if abs(den)<1e-12: continue
        xx,yy=np.meshgrid(np.arange(low[0],high[0]+1),np.arange(low[1],high[1]+1))
        wa=((by-cy)*(xx-cx)+(cx-bx)*(yy-cy))/den
        wb=((cy-ay)*(xx-cx)+(ax-cx)*(yy-cy))/den;wc=1-wa-wb
        inside=(wa>=-1e-6)&(wb>=-1e-6)&(wc>=-1e-6)
        if not np.any(inside):continue
        px,py=xx[inside],yy[inside]
        overlap_samples+=int(np.count_nonzero(region_at[py,px]>=0))
        positions[py,px]=wa[inside,None]*points[0]+wb[inside,None]*points[1]+wc[inside,None]*points[2]
        region_at[py,px]=region
        if index%25000==0:print('RASTER',index,flush=True)
    return positions,region_at,overlap_samples

def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('manifest',type=Path)
    parser.add_argument('--regions',nargs='+',help='Repaint named regions in the existing atlas without changing its layout')
    opt=parser.parse_args()
    manifest=json.loads(opt.manifest.read_text());source=Path(manifest['source']);target=source/'Textures';target.mkdir(exist_ok=True)
    paint=json.loads((source/'config/guoba_texture_paint.json').read_text());preview=json.loads((source/'config/guoba_preview_shader.json').read_text());block=json.loads((source/'config/guoba_blockout.json').read_text())
    res=paint['resolution'];data=np.load(manifest['mesh'])
    if opt.regions:
        selection=np.isin(data['regions'],[manifest['region_names'].index(name) for name in opt.regions])
        data={name:array[selection] for name,array in data.items()}
    positions,regions,overlaps=rasterize(data,res)
    if opt.regions:
        base,shadow,control=[np.flipud(np.array(Image.open(target/f'Guoba_{name}.png'))).copy() for name in ('BaseColor','ShadowColor','ControlMap')]
    else:
        base=np.zeros((res,res,3),np.uint8);shadow=base.copy();control=np.zeros((res,res,4),np.uint8)
    painter=Painter(manifest,paint,preview,block)
    for ri,region in enumerate(manifest['region_names']):
        if opt.regions and region not in opt.regions:continue
        ys,xs=np.where(regions==ri)
        for offset in range(0,len(ys),400000):
            yy,xx=ys[offset:offset+400000],xs[offset:offset+400000]
            colour,channels=painter.colours(positions[yy,xx],region)
            base[yy,xx]=np.round(colour[:,0]*255).astype(np.uint8)
            shadow[yy,xx]=np.round(colour[:,1]*255).astype(np.uint8)
            control[yy,xx]=np.round(channels*255).astype(np.uint8)
        print('PAINT',region,len(ys),flush=True)
    coverage=regions>=0
    # Exact nearest valid texel extension, bounded by the padded UV margin.
    _,labels=cv2.distanceTransformWithLabels((~coverage).astype(np.uint8),cv2.DIST_L2,5,labelType=cv2.DIST_LABEL_PIXEL)
    valid_y,valid_x=np.where(coverage)
    distance=cv2.distanceTransform((~coverage).astype(np.uint8),cv2.DIST_L2,5)
    padding=(~coverage)&(distance<=paint['padding_pixels'])
    indices=labels[padding]-1
    for image in (base,shadow,control): image[padding]=image[valid_y[indices],valid_x[indices]]
    # Save exact authored sRGB bytes; no Blender view transform is baked here.
    hashes={}
    for name,image in (('BaseColor',base),('ShadowColor',shadow),('ControlMap',control)):
        path=target/('Guoba_'+name+'.png');staging=path.with_name(path.stem+'.painting.png')
        Image.fromarray(np.flipud(image)).save(staging)
        os.replace(staging,path)
        hashes[name]=hashlib.sha256(path.read_bytes()).hexdigest()
    if not opt.regions:Image.fromarray(np.flipud(coverage.astype(np.uint8)*255)).save(target/'Guoba_UVCoverage.png')
    report={'resolution':res,'padding_pixels':paint['padding_pixels'],'covered_pixels':int(coverage.sum()),'utilization':float(coverage.mean()),'raster_boundary_duplicate_samples':overlaps,'texture_sha256':hashes,'paint_method':paint['paint_method'],'face_policy':paint['face_policy'],'provisional_motifs':paint['provisional_motifs']}
    if opt.regions:
        previous=json.loads(Path(manifest['report']).read_text())
        for name in ('covered_pixels','utilization','raster_boundary_duplicate_samples'):report[name]=previous[name]
        report['last_repaint_regions']=opt.regions
    Path(manifest['report']).write_text(json.dumps(report,indent=2))
    print('PAINT_COMPLETE',json.dumps(report),flush=True)

if __name__=='__main__':main()
