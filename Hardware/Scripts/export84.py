import bpy as b,struct,json
from mathutils import Matrix
from pathlib import Path
path=Path(b.data.filepath).parent.parent/'Models/VITRA_ONE_84.glb'
s=b.context.scene
caps=list(next(c for c in s.collection.children if c.name.startswith('01')).objects)
assert len(caps)==84
for i,k in enumerate(caps):
    for j in caps[:i]:
        assert max(abs(k.location[a]-j.location[a])-(k.dimensions[a]+j.dimensions[a])/2 for a in (0,1))>=1.999
for t in (2.5,0.):
    for k in caps:
        k['travel_mm']=t
        k.update_tag()
    b.context.view_layer.update()
    assert all(abs(o.location.z-(3.15-t))<.001 for o in caps)
dg=b.context.evaluated_depsgraph_get()
sc=b.data.scenes.new('Assembly')
sc.unit_settings.system='NONE'
cache={}
for c in s.collection.children:
    if c.name[:2] not in ['01','02','03','04']:continue
    for o in c.objects:
        if o.data not in cache:
            m=b.data.meshes.new_from_object(o.evaluated_get(dg))
            m.transform(Matrix.Scale(.001,4))
            cache[o.data]=m
        z=b.data.objects.new(o.name+' V84',cache[o.data])
        sc.collection.objects.link(z)
        w=o.matrix_world.copy()
        w.translation*=.001
        z.matrix_world=w
b.context.window.scene=sc
b.ops.export_scene.gltf(filepath=str(path),use_active_scene=True,export_animations=False,export_format='GLB')
with path.open('rb') as f:
    f.seek(12)
    n,kind=struct.unpack('<II',f.read(8))
    d=json.loads(f.read(n))
    print('GLB',len(d['nodes']),len(d['meshes']),len(sc.objects),d.get('extensionsUsed'))
    assert len(d['nodes'])==len(sc.objects)

