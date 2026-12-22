import bpy as b
from mathutils import Vector
s=b.context.scene
cam=s.camera
def shoot(name,where,target,width,w,h):
    cam.location=where
    cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.ortho_scale=width
    s.render.resolution_x=w
    s.render.resolution_y=h
    s.render.filepath='//../Renders/VITRA_ONE_'+name+'.png'
    b.ops.render.render(write_still=True)
def mode(n):
    s['stand']=n
    s.update_tag()
    b.context.view_layer.update()
s.cycles.samples=12
s.view_settings.exposure+=1.15
for o in s.objects:
    if o.type=='LIGHT':o.data.energy*=3
for i,angle in enumerate((0,4,7)):
    mode(i)
    shoot('Side'+str(angle),(520,31,8),(0,31,8),204,1440,380)
for o in s.objects:
    if o.name.startswith('Sweep'):o.hide_render=True
    if o.type=='LIGHT':
        o.location.z*=-1
        o.rotation_euler=(Vector((0,31,-7))-o.location).to_track_quat('-Z','Y').to_euler()
s.cycles.samples=16
s.view_settings.exposure+=.65
lamp=b.data.lights.new('Softbox','AREA')
lamp.energy=58000
lamp.size=185
o=b.data.objects.new('Fill',lamp)
s.collection.objects.link(o)
o.location=(50,175,-145)
o.rotation_euler=(Vector((125,75,-10))-o.location).to_track_quat('-Z','Y').to_euler()
for i,angle in enumerate((0,4,7)):
    mode(i)
    shoot('Foot'+str(angle),(265,-96,-295),(132,79,-7+i*5),72,790,560)
mode(0)
s.view_settings.exposure-=1.1
s.camera.location=(-65,365,-380)
cam.rotation_euler=(Vector((0,30.85,-4))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.rotation_euler.rotate_axis("Z",3.14159265359)
cam.data.ortho_scale=390
s.render.resolution_x=2400
s.render.resolution_y=1470
s.render.filepath='//../Renders/VITRA_ONE_Rear.png'
b.ops.render.render(write_still=True)

