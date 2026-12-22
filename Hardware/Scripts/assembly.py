"""Run on a freshly loaded VITRA_ONE_1U.blend in Blender 5.3."""
import bpy as b, bmesh, math, re
from pathlib import Path
from mathutils import Vector, Matrix
from math import sin,cos,pi
root=Path(b.data.filepath).parent.parent
s=b.context.scene
s.name='VITRA ONE | 84'
s.frame_set(1)
s.frame_end=1
s.timeline_markers.clear()
s['spec']='VITRA ONE | 84 keys | 19.05 mm pitch | mm | select a key and change travel_mm (0-2.5)'
pitch=19.05
layout=(root.parent/'Layout.cs').read_text(encoding='utf-8-sig')
rows=re.findall(r'Row\(\d,@?"([^"]+)"',layout)
assert len(rows)==6
keys=[]
for row,line in enumerate(rows):
    start=0
    for token in line.split():
        name,_,size=token.partition(':')
        u=float(size or 1)
        keys.append((name,(start+u/2-8)*pitch,(2.5-row)*pitch,(u-1)*pitch/2))
        start+=u
    assert start==16
assert len(keys)==84
original=list(s.objects)
def get(prefix):
    return next(o for o in original if o.name.startswith(prefix))
def group(name):
    col=b.data.collections.new(name)
    s.collection.children.link(col)
    return col
caps=group('01 | Keycaps • 84')
plates=group('02 | Clear chassis')
magnets=group('03 | Nickel • 336')
hardware=group('04 | Retainers & balance')
studio=group('05 | Studio')
source=get('K01')
clear=source.data.materials[0]
metal=get('Moving L').data.materials[0]
def bake(o):
    b.context.view_layer.update()
    return b.data.meshes.new_from_object(o.evaluated_get(b.context.evaluated_depsgraph_get()))
def add(name,data,col,location=(0,0,0),parent=None):
    o=b.data.objects.new(name,data)
    col.objects.link(o)
    o.parent=parent
    o.location=location
    return o
def raw(name,bm,mat):
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    assert all(e.is_manifold for e in bm.edges),name
    data=b.data.meshes.new(name)
    bm.to_mesh(data)
    bm.free()
    data.materials.append(mat)
    return data
def rect(bm,x,y,a,h,r,z0,z1):
    rings=[]
    for z in (z0,z1):
        ring=[]
        for i,(sx,sy) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
            for j in range(13):
                t=(i+j/12)*pi/2
                ring.append(bm.verts.new((x+sx*(a-r)+r*cos(t),y+sy*(h-r)+r*sin(t),z)))
        rings.append(ring)
        bm.faces.new(ring)
    a1,a2=rings
    for i in range(len(a1)):bm.faces.new([a1[i-1],a1[i],a2[i],a2[i-1]])
def cut(o,bm):
    cutter=add('Pocket tool',raw('Tool',bm,clear),plates)
    mod=o.modifiers.new('Milled cavities','BOOLEAN')
    mod.operation='DIFFERENCE'
    mod.object=cutter
    mod.solver='MANIFOLD'
    data=bake(o)
    o.modifiers.clear()
    o.data=data
    b.data.objects.remove(cutter,do_unlink=True)
    assert len(data.vertices)>100
def edge(o,r):
    m=o.modifiers.new('Edge polish','BEVEL')
    m.width=r
    m.segments=3
    m.harden_normals=True
    o.modifiers.new('Normals','WEIGHTED_NORMAL')
def plate(name,z0,z1,opening,corner):
    bm=bmesh.new()
    rect(bm,0,0,159,60.15,6,z0,z1)
    o=add(name,raw(name,bm,clear),plates)
    if opening:
        bm=bmesh.new()
        for label,x,y,extra in keys:
            rect(bm,x,y,opening+extra,opening,corner,z0-1,z1+1)
        cut(o,bm)
    return o
def mount(o):
    bm=bmesh.new()
    for x in (-155.8,155.8):
        for side in (-1,1):
            for y,r,z in [(51,1.15,2.45),(38,1.55,1.1)]:
                bmesh.ops.create_cone(bm,cap_ends=True,segments=48,radius1=r,radius2=r,depth=z+1,matrix=Matrix.Translation((x,side*y,(z-1)/2)))
    cut(o,bm)
bm=bmesh.new()
bmesh.ops.create_cone(bm,cap_ends=True,segments=48,radius1=1.50,radius2=1.50,depth=1)
dock=raw('Dock magnet',bm,metal)
for x in (-155.8,155.8):
    for y in (-38,38):
        edge(add('Dock magnet',dock,hardware,(x,y,.055+.5)),.045)
floor=plate('Travel stop | 0.60',0,.60,0,0)
mount(floor)
edge(floor,.09)
lower=plate('Lower relief',.601,3.828,9.04,2.715)
mount(lower)
edge(lower,.065)
guide=plate('Upper guide',3.83,5.65,8.675,2.35)
bm=bmesh.new()
for _,x,y,e in keys:
    for side in (-1,1):
        pos=Matrix.Translation((x+side*(8.995+e),y,4.74))
        bmesh.ops.create_cone(bm,cap_ends=True,segments=32,radius1=.775,radius2=.775,depth=.72,matrix=pos@Matrix.Rotation(pi/2,4,'Y'))
cut(guide,bm)
edge(guide,.045)
# Preserve the approved 1U top profile and stretch only its circular dish along X.
seed=source.data
variants={}
for e in sorted(set(k[3] for k in keys)):
    source.data=seed.copy()
    for v in source.data.vertices:
        if v.index<14*68:
            v.co.x+=math.copysign(e,v.co.x)
        else:
            v.co.x*=1+e/7
    for side in ('L','R'):
        get('Socket Moving '+side).location.x=(-1 if side=='L' else 1)*(7.985+e)
    source.data.update()
    variants[e]=bake(source)
    variants[e].name='PMMA %.2fU'%(1+2*e/pitch)
lip=bake(get('Retention lip'))
pad=bake(get('Travel pad'))
fixed=bake(get('Fixed L'))
moving=bake(get('Moving L'))
def roundbox(name,size,rad):
    bm=bmesh.new()
    rect(bm,0,0,size[0]/2,size[1]/2,rad,-size[2]/2,size[2]/2)
    return raw(name,bm,clear)
bump=roundbox('Homing ridge',(3.2,.48,.18),.23)
clip=roundbox('Transparent tab',(1.4,.47,.85),.15)
# Round wire with bent ends at the rear edge of the long keys.
def balance(label,parent,e):
    span=e+4
    curve=b.data.curves.new(label,'CURVE')
    curve.dimensions='3D'
    curve.bevel_depth=.145
    curve.bevel_resolution=3
    pts=[(-span,8.765,.63),(-span,8.765,.31)]
    for i in range(9):
        t=pi+i*pi/16
        pts.append((-span+.15+.15*cos(t),8.765,.31+.15*sin(t)))
    pts+= [(-x,y,z) for x,y,z in reversed(pts)]
    line=curve.splines.new('POLY')
    line.points.add(len(pts)-1)
    for p,v in zip(line.points,pts):p.co=(*v,1)
    curve.use_fill_caps=True
    curve.materials.append(metal)
    add(label,curve,hardware,parent=parent)
    for side in (-1,1):
        edge(add(label+' clip',clip,hardware,(side*span,8.76,.435),parent),.055)
for num,(label,x,y,e) in enumerate(keys,1):
    tag=f'{num:02} {label}'
    o=add(tag,variants[e],caps,(x,y,3.15))
    o['travel_mm']=0.
    o.id_properties_ui('travel_mm').update(min=0,max=2.5)
    d=o.driver_add('location',2).driver
    var=d.variables.new()
    var.name='travel'
    var.targets[0].id=o
    var.targets[0].data_path='["travel_mm"]'
    d.expression='3.15-min(2.5,max(0,travel))'
    for sign in [-1,1]:
        for data,distance,z,parent,kind in [(fixed,8.995,4.74,guide,'fixed'),(moving,7.985,1.22,o,'moving')]:
            disk=add(tag+' '+kind,data,magnets,(sign*(distance+e),0,z),parent)
            if parent==guide:disk.location+=Vector((x,y,0))
            disk.rotation_euler.y=pi/2
        add(tag+' pad',pad,hardware,(x,y+sign*7.85,.6245),floor)
        if e<7 or sign<0:
            add(tag+' flange',lip,hardware,(0,sign*8.75,.32),o)
    if e>=7:balance(tag+' stabilizer',o,e)
    if label in ['F','J']:
        edge(add(tag+' touch',bump,hardware,(0,-7.48,6.07),o),.065)
for old in original:
    if old.type in ('CAMERA','LIGHT') or old.name.startswith('Sweep'):
        studio.objects.link(old)
        for col in list(old.users_collection):
            if col!=studio:col.objects.unlink(old)
    else:b.data.objects.remove(old,do_unlink=True)
for col in list(s.collection.children):
    if not col.objects:b.data.collections.remove(col)
for o in studio.objects:
    if o.type=='LIGHT':
        o.location*=9.5
        o.data.size*=9
        o.data.size_y*=9
        o.data.energy*=75
        o.rotation_euler=(Vector((0,0,4))-o.location).to_track_quat('-Z','Y').to_euler()
    if o.name.startswith('Sweep'):
        o.scale.x=o.scale.y=4
        mat=o.data.materials[0]
        bs=next(n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
        bs.inputs['Emission Color'].default_value=(.28,.30,.33,1)
        bs.inputs['Emission Strength'].default_value=1
    if o.name.startswith('Back ribbon'):o.data.energy*=.27
cam=s.camera
cam.animation_data_clear()
cam.data.animation_data_clear()
cam.location=(80,-320,413)
cam.rotation_euler=(Vector((0,0,3))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.ortho_scale=374
cam.data.clip_end=2500
s.render.resolution_x=2400
s.render.resolution_y=1350
s.cycles.samples=32
s.render.filepath='//../Renders/VITRA_84.png'
for area in b.context.screen.areas:
    if area.type=='VIEW_3D':
        area.spaces.active.region_3d.view_perspective='CAMERA'
        area.spaces.active.overlay.show_overlays=False
        area.spaces.active.clip_end=4000
b.context.view_layer.update()
assert len(caps.objects)==84 and len(magnets.objects)==336
for o in list(plates.objects)+list({v.data:v for v in caps.objects}.values()):
    bm=bmesh.new()
    bm.from_mesh(o.evaluated_get(b.context.evaluated_depsgraph_get()).data)
    print('QA',o.name,len(bm.verts),sum(not e.is_manifold for e in bm.edges))
    bm.free()
b.context.preferences.filepaths.save_version=0
b.ops.wm.save_as_mainfile(filepath=str(root/'Blender/VITRA_ONE_84.blend'),compress=True)

