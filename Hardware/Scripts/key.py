import bpy as b, math, bmesh, os
from mathutils import Vector
from math import sin,cos,pi
root='D:/project/VITRA/Hardware/'
s=b.data.scenes.new('VITRA ONE • 1U')
b.context.window.scene=s
s.unit_settings.system='METRIC'
s.unit_settings.scale_length=.001
s.unit_settings.length_unit='MILLIMETERS'
def group(name):
    c=b.data.collections.new(name)
    s.collection.children.link(c)
    return c
key=group('01  |  Keycap')
frame=group('02  |  Guide & travel stops')
mag=group('03  |  Nickel magnets')
studio=group('04  |  Studio')
tools=group('05  |  Pocket cutters')
def material(name,color,rough,metal=0,trans=0):
    m=b.data.materials.new(name)
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    for k,v in [('Base Color',(*color,1)),('Metallic',metal),('Roughness',rough),('Transmission Weight',trans),('IOR',1.49)]:
        p.inputs[k].default_value=v
    return m
clear=material('PMMA | optical 1.490',(.99,.996,1),.028,0,1)
silver=material('NdFeB | satin nickel',(.73,.75,.78),.22,1)
ground=material('Graphite',(.038,.043,.052),.34)
def obj(name,mesh,col,mat=None):
    o=b.data.objects.new(name,mesh)
    col.objects.link(o)
    if mat:o.data.materials.append(mat)
    return o
def mesh(name,verts,faces,col,mat):
    data=b.data.meshes.new(name)
    data.from_pydata(verts,[],faces)
    data.update()
    bm=bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    assert all(e.is_manifold for e in bm.edges),name
    bm.to_mesh(data)
    bm.free()
    return obj(name,data,col,mat)
def bevel(o,r):
    mod=o.modifiers.new('Polished edge','BEVEL')
    mod.width=r
    mod.segments=5
    mod.harden_normals=True
    o.modifiers.new('Face normals','WEIGHTED_NORMAL')
def box(name,size,loc,col,mat,r=0):
    vs=[(x*size[0]/2,y*size[1]/2,z*size[2]/2) for z in (-1,1) for x,y in [(-1,-1),(1,-1),(1,1),(-1,1)]]
    o=mesh(name,vs,[(0,1,2,3),(4,5,6,7)]+[(i,(i+1)%4,(i+1)%4+4,i+4) for i in range(4)],col,mat)
    o.location=loc
    if r:bevel(o,r)
    return o
def ring(a,r,z):
    return [(x*(a-r)+r*cos(t),y*(a-r)+r*sin(t),z) for i,(x,y) in enumerate([(1,1),(-1,1),(-1,-1),(1,-1)]) for t in [(i+j/16)*pi/2 for j in range(17)]]
def loft(name,loops,col,closed=False):
    n=len(loops[0])
    faces=[]
    for i in range(len(loops) if closed else len(loops)-1):
        for k in range(n):
            j=(k+1)%n
            a=i*n
            c=(i+1)%len(loops)*n
            faces.append((a+k,a+j,c+j,c+k))
    if not closed:faces.extend([tuple(range(n)),tuple(range((len(loops)-1)*n,len(loops)*n))])
    return mesh(name,sum(loops,[]),faces,col,clear)
# Smooth finger dish with zero slope at its rim.
loops=[ring(8.525,2.2,0),ring(8.525,2.2,5.55)]
for i in range(1,13):
    t=pi*i/24
    d=.45*(1-cos(t))
    loops.append(ring(8.525-d,2.2-d,5.55+.45*sin(t)))
# Continuous shallow bowl. Radial slope is proportional to x*(1-x**20)**2.
# The first and second derivatives vanish at the flat top.
def dish_profile():
    radius, depth = 7.0, .65
    def rise(x):
        return x*x - (2/11)*x**22 + x**42/21
    for i in range(49):
        r = radius-(radius-.04)*i/48
        yield r, 6-depth+depth*rise(r/radius)/rise(1)
for r,z in dish_profile():
    loops.append([(r*cos(t),r*sin(t),z) for t in [2*pi*(j+.5)/68 for j in range(68)]])
cap=loft('K01 | 17.05 x 6 • R2.20',loops,key)
cap.location.z=3.15
for f in cap.data.polygons:f.use_smooth=len(f.vertices)==4
cap['travel_mm']=2.5
cap['dish_depth_mm']=.65
cap['pressed_z_mm']=.65
def surround(name,a,r,z,h):
    return loft(name,[ring(9.525,2.7,0),ring(9.525,2.7,h),ring(a,r,h),ring(a,r,0)],frame,True)
guide=surround('Upper | 0.15 per side',8.675,2.35,0,1.82)
guide.location.z=3.83
lower=surround('Lower | flange relief',9.04,2.715,0,3.227)
lower.location.z=.601
base=loft('Base | travel stop',[ring(9.525,2.7,0),ring(9.525,2.7,.6)],frame)
bevel(base,.075)
bevel(lower,.065)
for sign in (-1,1):
    lug=box('Retention lip '+str(sign),(8,.45,.60),(0,sign*8.75,.32),key,clear,.065)
    lug.parent=cap
def cylinder(name,x,z,length,r,col,mat):
    b.ops.mesh.primitive_cylinder_add(vertices=64,radius=r,depth=length,location=(x,0,z),rotation=(0,pi/2,0))
    o=b.context.object
    for c in list(o.users_collection):c.objects.unlink(o)
    col.objects.link(o)
    o.name=name
    if mat:
        o.data.materials.append(mat)
        bevel(o,.048)
    return o
for side in (-1,1):
    for fixed in (False,True):
        target=guide if fixed else cap
        depth=.56 if fixed else 1
        x=side*(8.675+.04+depth/2 if fixed else 8.525-.04-depth/2)
        z=4.74 if fixed else 4.37
        r=.75 if fixed else 1
        name=('Fixed' if fixed else 'Moving')+(' L' if side<0 else ' R')
        disk=cylinder(name,x,z,depth,r,mag,silver)
        disk.parent=target
        disk.location.z-=target.location.z
        cutter=cylinder('Socket '+name,x,z,depth+.16,r+.025,tools,None)
        cutter.parent=target
        cutter.location.z-=target.location.z
        cutter.display_type='WIRE'
        cutter.hide_render=True
        cutter.hide_set(True)
        mod=target.modifiers.new('Socket '+name,'BOOLEAN')
        mod.operation='DIFFERENCE'
        mod.object=cutter
bevel(guide,.055)
bevel(cap,.055)
for side in (-1,1):
    pad=box("Travel pad "+str(side),(6,.8,.049),(0,side*7.85,.6245),frame,clear,.01)
    pad.parent=base
def explode(o,delta,begin,end):
    start=o.location.copy()
    for f,k in [(1,0),(begin,0),(end,1),(105,1)]:
        o.location=start+Vector(delta)*k
        o.keyframe_insert(data_path='location',frame=f)
explode(cap,(0,0,7),36,78)
explode(guide,(0,0,16),12,71)
explode(lower,(0,0,2.3),45,88)
for disk in mag.objects:
    begin=60 if disk.parent==cap else 16
    explode(disk,(math.copysign(5.2,disk.location.x),0,0),begin,begin+29)
s.frame_end=105
s.render.fps=30
s.frame_set(1)
box('Sweep',(500,500,1),(0,0,-.52),studio,ground)
def aim(o,point):
    o.rotation_euler=(Vector(point)-o.location).to_track_quat('-Z','Y').to_euler()
def light(name,loc,w,h,energy,color):
    lamp=b.data.lights.new(name,'AREA')
    lamp.shape='RECTANGLE'
    lamp.size=w
    lamp.size_y=h
    lamp.energy=energy
    lamp.color=color
    o=obj(name,lamp,studio)
    o.location=loc
    aim(o,(0,0,5))
light('Nickel',(32,-16,7),12,26,2900,(1,.96,.93))
light('Key',(-18,-18,32),24,9,6400,(1,.98,.96))
light('Tall strip',(24,10,13),4,32,3400,(.84,.91,1))
light('Back ribbon',(-8,24,17),32,3,4500,(1,1,1))
light('Edge',(-22,3,8),3,20,3200,(.77,.86,1))
s.world=b.data.worlds.new('Studio')
s.world.color=(.12,.13,.15)
camera=obj('Product camera',b.data.cameras.new('85mm'),studio)
s.camera=camera
camera.data.type='ORTHO'
for f,h,span in [(1,4,36),(12,4,36),(78,10.6,49),(105,10.6,49)]:
    camera.location=(32,-48,36+h)
    aim(camera,(0,0,h))
    camera.data.ortho_scale=span
    camera.keyframe_insert(data_path='location',frame=f)
    camera.data.keyframe_insert(data_path='ortho_scale',frame=f)
s.frame_set(1)
s.render.engine='CYCLES'
s.cycles.samples=48
s.cycles.use_denoising=True
s.cycles.max_bounces=18
s.cycles.transmission_bounces=16
s.cycles.transparent_max_bounces=16
s.render.resolution_x=1600
s.render.resolution_y=1400
s.render.resolution_percentage=100
s.render.image_settings.file_format='PNG'
s.render.filepath='//../Animation/Key_'
s.view_settings.view_transform='AgX'
s.view_settings.look='AgX - Medium High Contrast'
for area in b.context.screen.areas:
    if area.type=='VIEW_3D':
        area.spaces.active.region_3d.view_perspective='CAMERA'
        area.spaces.active.overlay.show_overlays=False
s['spec']='1 unit = 1 mm. Frame 1 assembled / 90 exploded. Concept dimensions.'
b.context.view_layer.update()
b.data.libraries.write(root+'Blender/VITRA_ONE_1U.blend',{s},fake_user=True,compress=True)
print('Saved',len(s.objects))
