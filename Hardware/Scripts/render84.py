import bpy as b
s=b.context.scene
s.render.resolution_percentage=100
s.cycles.samples=48
for name in ['VITRA_84','VITRA_84_Top']:
    if name.endswith('Top'):
        s.camera.location=(0,0,450)
        s.camera.rotation_euler=(0,0,0)
        s.camera.data.ortho_scale=345
        s.render.resolution_y=1040
    s.render.filepath='//../Renders/'+name+'.png'
    b.ops.render.render(write_still=True)

