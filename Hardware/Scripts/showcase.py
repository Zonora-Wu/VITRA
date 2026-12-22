"""Run on VITRA_ONE.blend with -- preview or -- final plus shot names."""
import bpy as b,sys,math
from mathutils import Vector,Matrix
from pathlib import Path
s=b.context.scene
root=Path(b.data.filepath).parent.parent
preview='preview' in sys.argv
s.render.resolution_percentage=30 if preview else 100
s.cycles.samples=10 if preview else 72
s.cycles.use_adaptive_sampling=True
s.cycles.adaptive_threshold=.045 if preview else .018
s.cycles.use_denoising=True
s.render.image_settings.file_format='PNG'
s.render.image_settings.color_mode='RGB'
s.view_settings.view_transform='AgX'
s.view_settings.look='AgX - Medium High Contrast'
b.context.preferences.filepaths.save_version=0
s['stand']=0
s.update_tag()
b.context.view_layer.update()
studio=next(c for c in s.collection.children if c.name.startswith('05'))
floor=next(o for o in studio.objects if o.name.startswith('Sweep'))
bs=floor.data.materials[0].node_tree.nodes.get('Principled BSDF')
bg=s.world.node_tree.nodes['Background']
for o in list(studio.objects):
    if o.type=='LIGHT':o.hide_render=True
cameras=b.data.collections.new('COL_Cameras')
s.collection.children.link(cameras)
cam=s.camera
cameras.objects.link(cam)
studio.objects.unlink(cam)
cam.data.clip_end=6000
def aim(o,pos,target):
    o.location=pos
    o.rotation_euler=(Vector(target)-Vector(pos)).to_track_quat('-Z','Y').to_euler()
def light(name,pos,energy,w,h,tint,target=(0,28,0)):
    data=b.data.lights.new(name,'AREA')
    data.shape='RECTANGLE'
    data.size=w
    data.size_y=h
    data.energy=energy
    data.color=tint
    o=b.data.objects.new(name,data)
    studio.objects.link(o)
    aim(o,pos,target)
    return o
cool=(.65,.8,1)
warm=(1,.9,.8)
white=(1,1,1)
def shoot(name,pos,target,width,w,h,persp=False):
    cam.name='CAM_'+name
    aim(cam,pos,target)
    cam.data.type='PERSP' if persp else 'ORTHO'
    cam.data.ortho_scale=width
    cam.data.lens=36*(Vector(pos)-Vector(target)).length/width
    s.render.resolution_x=w
    s.render.resolution_y=h
    s.render.filepath='//../Renders/VITRA_ONE_'+name+('_test' if preview else '')+'.png'
    b.context.view_layer.update()
    if not preview and name in ['Exploded','Hero']:
        b.ops.wm.save_as_mainfile(filepath=str(root/('Blender/VITRA_ONE_'+name+'.blend')),compress=True)
    b.ops.render.render(write_still=True)
bs.inputs['Base Color'].default_value=(.032,.038,.052,1)
bs.inputs['Emission Strength'].default_value=.016
bs.inputs['Roughness'].default_value=.4
bg.inputs[0].default_value=(.10,.12,.16,1)
light('Rim',(-306,110,95),48000,26,360,cool)
light('Edge light',(299,105,115),42000,24,300,white)
light('Softbox',(40,-260,285),96000,340,150,white)
light('Grazing',(-45,310,75),42000,410,16,cool)
if 'hero' in sys.argv:
    shoot('Hero',(-103,-308,721),(0,25,2),432,2880,1920,True)
if 'detail' in sys.argv:
    shoot('Detail',(-98,-90,325),(-63,27,4),100,2250,1500,True)
if 'layers' in sys.argv:
    for o in list(studio.objects):
        if o.type=='LIGHT':o.hide_render=True
    # Keep the keys' local travel drivers, hinges and magnet parents intact.
    upper=b.data.objects['Upper | lift on Z']
    base=b.data.objects['Base | display']
    levels=(443,347,259,145,35,0)
    anchors=[]
    for name,z in zip(('Keycaps','Magnetic guide','Travel stop','Display','Electronics','Enclosure'),levels):
        node=b.data.objects.new('Layer | '+name,None)
        s.collection.objects.link(node)
        node.empty_display_size=6
        node.location=(0,0,z)
        anchors.append(node)
    before={o:o.matrix_world.copy() for o in s.objects if o.type in ('MESH','CURVE') and o!=floor}
    for o in before:
        if o.parent not in (upper,base):continue
        idx=int(o.users_collection[0].name[:2])
        n={1:0,2:1 if o.name=='Upper guide' else 2,4:2,6:5,7:3,8:4,9:5,10:5}[idx]
        o.matrix_parent_inverse=o.parent.matrix_world@o.matrix_parent_inverse
        o.parent=anchors[n]
    b.context.view_layer.update()
    for o,m in before.items():
        delta=o.matrix_world.translation-m.translation
        assert abs(delta.x)+abs(delta.y)<.001 and min(abs(delta.z-z) for z in levels)<.001,(o.name,delta)
    print('Verified vertical offsets',len(before))
    bs.inputs['Base Color'].default_value=(.45,.48,.52,1)
    bs.inputs['Emission Strength'].default_value=.72
    bs.inputs['Roughness'].default_value=.65
    bg.inputs[0].default_value=(.21,.24,.30,1)
    floor.scale.x=floor.scale.y=10
    light('Column L',(-380,35,275),680000,110,730,cool,(0,0,225))
    light('Column R',(380,75,275),650000,75,730,white,(0,0,225))
    light('Top',(-60,-200,705),820000,390,190,white,(0,0,225))
    light('Front',(0,-440,150),350000,510,160,white,(0,0,225))
    shoot('Exploded',(181,-900,660),(0,18,210),590,2048,3072)

