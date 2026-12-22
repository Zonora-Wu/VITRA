"""Run on a freshly loaded VITRA_ONE_84.blend in Blender 5.3."""
import bpy as b, bmesh, math, re
from pathlib import Path
from mathutils import Vector, Matrix
from math import sin,cos,pi
root=Path(b.data.filepath).parent.parent
s=b.context.scene
s.name='VITRA ONE | 14 inch'
def group(name):
    col=b.data.collections.new(name)
    s.collection.children.link(col)
    return col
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

def mat(name,color,metal=0,rough=.35):
    m=b.data.materials.new(name)
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=(*color,1)
    p.inputs['Metallic'].default_value=metal
    p.inputs['Roughness'].default_value=rough
    m.diffuse_color=(*color,1)
    return m
metal=mat('Silver | bead blast',(.52,.55,.59),.83,.3)
rubber=mat('Silicone',(.014,.017,.021))
black=mat('Black mask',(.003,.004,.007),.1,.18)
clear=mat('Cover | AR',(.99,.99,1),0,.02)
p=clear.node_tree.nodes.get('Principled BSDF')
p.inputs['Transmission Weight'].default_value=1
p.inputs['IOR'].default_value=1.46
pcb=mat('PCB | carbon',(.019,.023,.025),.25)
contacts=mat('Contacts',(.64,.37,.088),.9)
plates=group('06 | Aluminium housing')
panel=group('07 | Display')
inside=group('08 | PCB and USB-C')
dock=group('09 | Alignment')
feet=group('10 | Supports')
Y=30.85
def slab(c,name,m,x,y,w,h,a,z,r=.2,bev=.03):
    bm=bmesh.new()
    rect(bm,x,y,w/2,h/2,r,a,z)
    o=add(name,raw(name,bm,m),c)
    if bev:edge(o,bev)
    return o
def disk(bm,x,y,z,r,h):
    bmesh.ops.create_cone(bm,cap_ends=True,segments=48,radius1=r,radius2=r,depth=h,matrix=Matrix.Translation((x,y,z)))
def cyl(c,name,m,x,y,z,r,h):
    bm=bmesh.new()
    disk(bm,x,y,z,r,h)
    o=add(name,raw(name,bm,m),c)
    edge(o,.055)
    return o
shell=slab(plates,'CNC | 318 x 182',metal,0,Y,318,182,-9,-1.2,6,0)
bm=bmesh.new()
rect(bm,0,Y,157,89,4,-7.6,1)
cut(shell,bm)
# Rear openings, cut perpendicular to the rear face
bm=bmesh.new()
ports=(-126,126)
for x in ports:rect(bm,x,-5,4.72,1.84,1.77,-123,-118)
bm.transform(Matrix.Rotation(pi/2,4,'X'))
cut(shell,bm)
# Shallow laser mark traced from the two chevrons of VITRA_03
bm=bmesh.new()
for y0,y1,y2,y3 in [(235,507,645,235),(407,679,817,407)]:
    rings=[]
    for z in (-9.4,-8.91):
        vs=[bm.verts.new(((x-512)*.032,Y+(y-512)*.032,z)) for x,y in [(235,y0),(327,y3),(512,y1),(697,y3),(789,y0),(512,y2)]]
        rings.append(vs)
        bm.faces.new(vs)
    u,v=rings
    for i in range(6):bm.faces.new((u[i-1],u[i],v[i],v[i-1]))
cut(shell,bm)
bm=bmesh.new()
for x in [-155.8,155.8]:
    for y in [-38,38]:disk(bm,x,y,-2.2,1.49,2.3)
cut(shell,bm)
bm=bmesh.new()
for x in (-132,132):rect(bm,x,74.5,17.18,15.18,2.58,-11,-6)
cut(shell,bm)
edge(shell,.15)
slab(inside,'Controller PCB',pcb,0,105,288,28,-7.55,-6.85,2)
for x in ports:
    def port(name,m,w,h,r,a,z):
        o=slab(inside,name,m,x,-5,w,h,-z,-a,r)
        o.rotation_euler.x=pi/2
        return o
    barrel=slab(inside,'USB-C barrel',metal,x,-5,9.25,3.5,-121.58,-112,1.7,0)
    bm=bmesh.new()
    rect(bm,x,-5,4.37,1.52,1.48,-122,-114)
    cut(barrel,bm)
    edge(barrel,.04)
    barrel.rotation_euler.x=pi/2
    port('USB-C cavity',black,8.65,2.99,1.45,114.05,114.1)
    port('USB-C tongue',pcb,6.7,.73,.34,114.12,120.65)
    for i in range(12):port('Contact',contacts,.2,.15,.055,120.66,120.69).location.x=(i-5.5)*.48
for x in (-89,-43,0,43,89):
    slab(inside,'IC package',rubber,x,105,12,12,-6.84,-5.8,.55)
    for i in range(9):slab(inside,'SMD',metal,x-5+i*1.25,114,.75,1.45,-6.84,-6.38,.1)
slab(panel,'Backlight',pcb,0,Y,308.5,174.375,-3.88,-1.53,1)
mask=slab(panel,'Ceramic edge',black,0,Y,317.2,181.2,-1.51,-1.22,5.6,0)
glass=slab(panel,'Cover glass',clear,0,Y,317.4,181.4,-1.19,-.04,5.7,0)
for o in (mask,glass):
    bm=bmesh.new()
    for x in [-155.8,155.8]:
        for y in [-51,51]:disk(bm,x,y,-1,.79,4)
    cut(o,bm)
    edge(o,.075)
for x in [-155.8,155.8]:
    for y in [-51,51]:cyl(dock,'Locator',metal,x,y,.23,.735,3.72)
    for y in [-38,38]:cyl(dock,'Concealed magnet',metal,x,y,-2.42,1.45,1.6)
screen=mat('VITRA | static UI',(.001,.001,.001),0,.45)
tree=screen.node_tree
p=tree.nodes.get('Principled BSDF')
tex=tree.nodes.new('ShaderNodeTexImage')
tex.image=b.data.images.load(str(root/'Textures/VITRA_panel.png'))
tex.image.pack()
tree.links.new(tex.outputs['Color'],p.inputs['Emission Color'])
p.inputs['Emission Strength'].default_value=2.8
p.inputs['Specular IOR Level'].default_value=0
m=b.data.meshes.new('16:9')
m.from_pydata([(x*155,Y+y*87.1875,-1.205) for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]],[],[(0,1,2,3)])
uv=m.uv_layers.new()
for i,t in enumerate([(0,0),(1,0),(1,1),(0,1)]):uv.data[i].uv=t
m.materials.append(screen)
add('14 inch | 3840 x 2160',m,panel)
# Shared hinge and separate folding leaves. Coordinates in millimetres.
s['stand']=0
s.id_properties_ui('stand').update(min=0,max=2,description='0 = flat, 1 = 4 degrees, 2 = 7 degrees')
def drive(o,expr):
    d=o.driver_add('rotation_euler',0).driver
    v=d.variables.new()
    v.name='mode'
    v.targets[0].id_type='SCENE'
    v.targets[0].id=s
    v.targets[0].data_path='["stand"]'
    d.expression=expr
def rod(name,m,x,y,z,w,r,parent=None,bore=0):
    bm=bmesh.new()
    disk(bm,0,0,0,r,w)
    o=add(name,raw(name,bm,m),feet)
    if bore:
        bm=bmesh.new()
        disk(bm,0,0,0,bore,w+1)
        cut(o,bm)
    edge(o,.045)
    o.rotation_euler.y=pi/2
    o.location=(x,y,z)
    o.parent=parent
    return o
leaf=mat('Anodized | graphite',(.085,.098,.115),.65,.28)
ink=mat('Etched index',(.6,.62,.64),.45)
hy,hz=86,-7.65
fy,fz=-49,-9.55
stop=math.radians(109)
for x in (-132,132):
    for y in (fy,111):
        rod('Grip | front' if y==fy else 'Grip | rear',rubber,x,y,fz,31,.9)
    tray=slab(feet,'Support cassette',leaf,x,74.5,34,30,-8.98,-4.85,2.4,0)
    bm=bmesh.new()
    rect(bm,x,74.5,15.9,13.85,1.6,-10,-5.6)
    cut(tray,bm)
    bm=bmesh.new()
    disk(bm,-hz,hy,x,.52,35)
    bm.transform(Matrix.Rotation(pi/2,4,'Y'))
    cut(tray,bm)
    edge(tray,.11)
    # Back stop catches the deployed leaf at the underside of the recess.
    limit=1.31*math.tan(stop-pi/2)+.82/math.cos(stop-pi/2)
    slab(feet,'Travel stop | 109 deg',leaf,x,hy+(limit+2.35)/2,30,2.35-limit,-8.98,-8.3,.1,.02)
    rod('Pivot | stainless',metal,x,hy,hz,33.95,.49)
    for step,deg in enumerate((4,7),1):
        a=math.radians(deg)
        length=((hy-fy)*sin(a)+(hz-fz)*cos(a)+.9-1.03)/sin(stop+a)
        tag=('L' if x<0 else 'R')+str(deg)
        pivot=add('Hinge '+tag,None,feet,(x,hy,hz))
        pivot.empty_display_size=2
        pivot['reach_mm']=length
        drive(pivot,f'{stop} if mode=={step} else 0')
        def part(name,m,dx,dy,w,h,r,z=.0,t=1.64):
            ob=slab(feet,tag+' '+name,m,dx,dy,w,h,z-t/2,z+t/2,r,min(.12,t/4))
            ob.parent=pivot
            return ob
        if step==1:
            rails=[(0,17.5)]
        else:
            rails=[(-12.4,5.5),(12.4,5.5)]
            part('crossbar',leaf,0,-length+2.45,30.3,3.7,.75)
        for dx,w in rails:
            rod(tag+' knuckle',leaf,dx,0,0,w,1.17,pivot,.54)
            end=length-(.7 if step==1 else 4.2)
            part('arm',leaf,dx,-(end+.79)/2,w,end-.79,.48)
        rod('Tread '+tag,rubber,0,-length,0,17.4 if step==1 else 30.1,1.03,pivot)
        for i in range(step):
            part('index',ink,0,-length+2.45+(i-.5*(step-1))*.86,6,.31,.15,-.828,.02)
        print('Stand',tag,'reach',length)
for o in s.objects:
    if o.name.startswith('Sweep'):
        o.location.z=-10.99
        o.data.materials[0].node_tree.nodes.get('Principled BSDF').inputs['Emission Strength'].default_value=.39
    if o.type=='LIGHT':
        o.data.energy*=.22
        if o.name in ('Edge','Back ribbon','Tall strip'):
            o.location.y+=195
            o.location.z=68
            o.rotation_euler=(Vector((0,Y,0))-o.location).to_track_quat('-Z','Y').to_euler()
tilt=add('Tilt | scene stand 0 1 2',None,s.collection,(0,fy,fz))
tilt.empty_display_size=5
drive(tilt,'0.06981317007977318 if mode==1 else (0.12217304763960307 if mode==2 else 0)')
for title,ids in [('Upper | lift on Z',['01','02','03','04']),('Base | display',['06','07','08','09','10'])]:
    parent=b.data.objects.new(title,None)
    s.collection.objects.link(parent)
    parent.empty_display_size=15
    parent.parent=tilt
    parent.location=(0,-fy,-fz)
    for col in s.collection.children:
        if col.name[:2] in ids:
            for ob in col.objects:
                if not ob.parent:ob.parent=parent
cam=s.camera
cam.location=(35,-190,610)
cam.rotation_euler=(Vector((0,Y,0))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.ortho_scale=374
s.render.resolution_y=1600
s.render.resolution_percentage=100
s.cycles.samples=32
s.render.filepath='//../Renders/VITRA_ONE.png'
b.context.view_layer.update()
for o in [shell,mask,glass]:
    bm=bmesh.new()
    bm.from_mesh(o.evaluated_get(b.context.evaluated_depsgraph_get()).data)
    print('QA',o.name,len(bm.verts),sum(not e.is_manifold for e in bm.edges))
    bm.free()
for mode in (1,2,0):
    s['stand']=mode
    s.update_tag()
    b.context.view_layer.update()
    for ob in feet.objects:
        if ob.type!='MESH':continue
        low=min((ob.matrix_world@v.co).z for v in ob.data.vertices)
        assert low>=-10.452,(mode,ob.name,low)
        if ob.name.startswith(('Grip | front','Grip | rear' if mode==0 else 'Tread L'+str((0,4,7)[mode]),'Tread R'+str((0,4,7)[mode]))):
            assert abs(low+10.45)<.003,(mode,ob.name,low)
    print('Tilt verified',mode,math.degrees(tilt.rotation_euler.x))
b.context.preferences.filepaths.save_version=0
b.ops.wm.save_as_mainfile(filepath=str(root/'Blender/VITRA_ONE.blend'),compress=True)

