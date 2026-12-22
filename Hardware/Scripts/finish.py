import bpy as b,bmesh,math
from mathutils import Vector
s=b.context.scene
s.frame_set(1)
s.name="VITRA ONE | 1U"
root="D:/project/VITRA/Hardware/"
objects=[]
for c in list(s.collection.children):
    c.name=c.name.split('.00')[0]
    for o in c.objects:
        o.name=o.name.removesuffix('.001')
        if c.name[:2] not in ['01','02','03']:continue
        if o.name.startswith('K01'):o.name='K01 | 17.05 x 6 mm R2.2'
        objects.append(o)
        evaluated=o.evaluated_get(b.context.evaluated_depsgraph_get())
        bm=bmesh.new()
        bm.from_mesh(evaluated.data)
        print(o.name, sum(not e.is_manifold for e in bm.edges))
        assert all(e.is_manifold for e in bm.edges)
        bm.free()
for f,h,span in [(1,4,36),(12,4,36),(78,10.7,48),(105,10.7,48)]:
    cam=s.camera
    cam.location=(32,-48,(36 if f<20 else 21)+h)
    cam.rotation_euler=(Vector((0,0,h))-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.keyframe_insert(data_path='location',frame=f)
    cam.keyframe_insert(data_path='rotation_euler',frame=f)
    cam.data.ortho_scale=span
    cam.data.keyframe_insert(data_path='ortho_scale',frame=f)
s.frame_set(1)
for area in b.context.screen.areas:
    if area.type=='VIEW_3D':
        area.spaces.active.region_3d.view_perspective='CAMERA'
        area.spaces.active.overlay.show_overlays=False
        area.spaces.active.shading.light='STUDIO'
        area.spaces.active.shading.show_cavity=True
for o in s.objects:
    if o.name.startswith('Socket'):o.hide_set(True)
    if o.name.startswith('Sweep'):o.hide_set(True)
b.context.preferences.filepaths.save_version=0
b.ops.wm.save_as_mainfile(filepath=root+'Blender/VITRA_ONE_1U.blend',compress=True)
b.ops.object.select_all(action='DESELECT')
for o in objects:
    o.select_set(True)
    b.context.view_layer.objects.active=o
    for mod in list(o.modifiers):b.ops.object.modifier_apply(modifier=mod.name)
    o.animation_data_clear()
    o.location*=.001
    for v in o.data.vertices:v.co*=.001
s.unit_settings.system='NONE'
b.ops.export_scene.gltf(filepath=root+'Models/VITRA_ONE_1U.glb',use_selection=True,export_animations=False,export_format='GLB')
