import bpy as b,struct,json
from mathutils import Matrix
from pathlib import Path
path=Path(b.data.filepath).parent.parent/'Models/VITRA_ONE.glb'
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
for mode,suffix in [(1,'_4deg'),(2,'_7deg'),(0,'')]:
    s['stand']=mode
    s.update_tag()
    b.context.view_layer.update()
    path=Path(b.data.filepath).parent.parent/'Models'/('VITRA_ONE'+suffix+'.glb')
    dg=b.context.evaluated_depsgraph_get()
    sc=b.data.scenes.new('Assembly')
    sc.unit_settings.system='NONE'
    cache={}
    groups=[]
    for name in ['Lift-off keyboard','Display base']:
        node=b.data.objects.new(name,None)
        sc.collection.objects.link(node)
        groups.append(node)
    assert len([o for o in s.objects if o.name.startswith('Locator')])==4
    assert len([o for o in s.objects if o.name.startswith('Concealed magnet')])==4
    for k in caps:
        x,y=k.location.xy
        assert abs(x)+k.dimensions.x/2<155 and abs(y-30.85)+k.dimensions.y/2<87.1875
    
    for c in s.collection.children:
        if c.name[:2] not in ['01','02','03','04','06','07','08','09','10']:continue
        for o in c.objects:
            if o.type=='EMPTY':continue
            if o.data not in cache:
                m=b.data.meshes.new_from_object(o.evaluated_get(dg))
                m.transform(Matrix.Scale(.001,4))
                cache[o.data]=m
            z=b.data.objects.new(o.name+' V84',cache[o.data])
            sc.collection.objects.link(z)
            w=o.matrix_world.copy()
            w.translation*=.001
            z.parent=groups[int(int(c.name[:2])>5)]
            z.matrix_world=w
    b.context.window.scene=sc
    b.ops.export_scene.gltf(filepath=str(path),use_active_scene=True,export_animations=False,export_format='GLB')
    with path.open('rb') as f:
        f.seek(12)
        n,kind=struct.unpack('<II',f.read(8))
        d=json.loads(f.read(n))
        print('GLB',len(d['nodes']),len(d['meshes']),len(sc.objects),d.get('extensionsUsed'))
        assert len(d.get('images',[]))>=1
        assert len(d['nodes'])==len(sc.objects)
    
    b.context.window.scene=s

