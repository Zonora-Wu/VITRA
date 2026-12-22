import bpy as b
from mathutils import Vector
s=b.context.scene
cam=s.camera
def render(name):
    s.render.filepath='//../Renders/VITRA_ONE'+name+'.png'
    b.ops.render.render(write_still=True)
render('')
cam.location=(0,30.85,550)
cam.rotation_euler=(0,0,0)
cam.data.ortho_scale=344
s.render.resolution_y=1470
render('_Top')
cam.location=(-65,365,-380)
cam.rotation_euler=(Vector((0,30.85,-4))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.ortho_scale=390
for o in s.objects:
    if o.name.startswith('Sweep'):o.location.z=11
    if o.type=='LIGHT':
        o.location.z*=-1
        o.data.energy*=4
        o.rotation_euler=(Vector((0,31,-7))-o.location).to_track_quat('-Z','Y').to_euler()
cam.rotation_euler.rotate_axis("Z",3.14159265359)
s.cycles.samples=16
render('_Rear')

