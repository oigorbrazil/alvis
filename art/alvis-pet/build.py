"""Blender -b --factory-startup -t 6 --python-exit-code 1 -P art/alvis-pet/build.py
The camera is 4.6 units across. Layers share their origin, so the native player
can animate the expression independently from the keyframed shoulder.
"""
from pathlib import Path
import bpy
from math import pi, sin, cos, sqrt, copysign, radians
from mathutils import Vector
import random, os

root=Path(__file__).resolve().parents[2]
out=root/"native-desktop"/"Pet"
out.mkdir(exist_ok=True)
work=root/"dist"/"pet"
work.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
scene.render.engine='CYCLES'
scene.render.film_transparent=True
scene.render.image_settings.file_format="PNG"
scene.render.image_settings.color_mode="RGBA"
scene.render.resolution_percentage=100
scene.render.fps=24
scene.cycles.samples=16
scene.cycles.max_bounces=3
scene.cycles.use_denoising=True
scene.view_settings.view_transform="AgX"
scene.view_settings.look="AgX - Medium High Contrast"
scene.render.use_persistent_data=True
scene.world=bpy.data.worlds.new("Studio")
scene.world.use_nodes=True
scene.world.node_tree.nodes.get("Background").inputs[0].default_value=(.53,.58,.68,1)
scene.world.node_tree.nodes.get("Background").inputs[1].default_value=.6
if os.getenv("ALVIS_OPTIX")=="1":
    pref=bpy.context.preferences.addons["cycles"].preferences
    try:
        pref.compute_device_type="OPTIX"
        pref.get_devices()
        for device in pref.devices: device.use=device.type=="OPTIX"
        if any(d.use for d in pref.devices):scene.cycles.device="GPU"
    except (TypeError,RuntimeError): pass
bpy.ops.object.camera_add(location=(0,-12,0),rotation=(pi/2,0,0))
scene.camera=bpy.context.object
scene.camera.data.type='ORTHO'
scene.camera.data.ortho_scale=4.6

def light(name,power,xyz,width,color):
    bpy.ops.object.light_add(type="AREA", location=xyz)
    obj=bpy.context.object
    obj.name=name
    obj.data.energy=power
    obj.data.shape="DISK"
    obj.data.color=color
    obj.data.size=width
    obj.rotation_euler=(-Vector(xyz)).to_track_quat('-Z','Y').to_euler()

light("Key",490,(-3,-4,5),3.5,(1,.94,.89))
light("Skylight",155,(4,-4,1),4,(.75,.88,1))
light("Edge",570,(2,1,3),2.6,(.86,.96,1))
light("Bounce",55,(-2,-3,-4),3,(1,.83,.76))

def mat(name,color,rough=.7,fluff=False):
    m=bpy.data.materials.new(name)
    m.diffuse_color=(*color,1)
    m.use_nodes=True
    tree=m.node_tree
    surf=tree.nodes.get("Principled BSDF")
    surf.inputs["Base Color"].default_value=m.diffuse_color
    surf.inputs["Roughness"].default_value=rough
    if fluff:
        surf.inputs["Sheen Weight"].default_value=.34
        noise=tree.nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value=126
        bump=tree.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value=.26
        bump.inputs["Distance"].default_value=.013
        tree.links.new(noise.outputs["Fac"],bump.inputs["Height"])
        tree.links.new(bump.outputs["Normal"],surf.inputs["Normal"])
    return m

coat=mat("Polar fleece",(.65,.69,.75),.83,True)
pile=mat("Fine down",(.83,.87,.94),.94)
cream=mat("Vanilla velvet",(.95,.813,.663),.82,True)
night=mat("Blueberry",(.032,.054,.103),.43)
peach=mat("Apricot",(.94,.28,.072),.45)
metal=mat("Champagne",(.97,.57,.16),.29)
black=mat("Glass",(.009,.012,.021),.15)
pink=mat("Cheeks",(1,.37,.26))
glint=mat("Glints",(1,1,1),.21)

layers={}
def add(obj,name,layer,m):
    obj.name=name
    obj.data.materials.append(m)
    layers.setdefault(layer,[]).append(obj)
    return obj

def mesh(name,vs,fs,m,layer):
    data=bpy.data.meshes.new(name)
    data.from_pydata(vs,[],fs)
    data.update()
    ob=bpy.data.objects.new(name,data)
    scene.collection.objects.link(ob)
    return add(ob,name,layer,m)

def soft(name,pos,size,m,layer,k=.83,fur=0,rot=0):
    def f(t):return copysign(abs(t)**k,t)
    def point(u,v):
        return Vector((size[0]*f(cos(u))*f(cos(v)),size[1]*f(sin(u))*f(cos(v)),size[2]*f(sin(v))))
    n=96
    vs=[point(i*2*pi/n,(j/n-.5)*pi) for j in range(n+1) for i in range(n)]
    fs=[(j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i) for j in range(n) for i in range(n)]
    ob=mesh(name,vs,fs,m,layer)
    ob.location=pos
    ob.rotation_euler.y=radians(rot)
    for poly in ob.data.polygons:poly.use_smooth=True
    if fur:
        rng=random.Random(70312)
        vs,fs=[],[]
        for i in range(fur):
            u=rng.uniform(-pi,0)
            v=rng.uniform(-1.567,1.567)
            pt=point(u,v)
            a=(point(u+.0001,v)-pt).normalized()
            b=(point(u,v+.0001)-pt).normalized()
            normal=a.cross(b).normalized()
            length=rng.uniform(.014,.049)
            side=a*rng.uniform(-.006,.006)+b*.004
            offset=a*rng.uniform(-.012,.012)+b*rng.uniform(-.023,.004)
            base=pt-normal*.004
            tip=pt+normal*length+offset
            j=len(vs)
            vs.extend((base-side,base+side,tip))
            fs.append((j,j+1,j+2))
        strands=mesh(name+" • nap",vs,fs,pile,layer)
        strands.parent=ob
    return ob

def cord(name,coords,r,m,layer="face",loop=False):
    cr=bpy.data.curves.new(name,'CURVE')
    cr.dimensions='3D'
    cr.bevel_depth=r
    cr.bevel_resolution=4
    line=cr.splines.new('POLY')
    line.points.add(len(coords)-1)
    for p,co in zip(line.points,coords):p.co=(*co,1)
    line.use_cyclic_u=loop
    obj=bpy.data.objects.new(name,cr)
    scene.collection.objects.link(obj)
    return add(obj,name,layer,m)

soft("Puff",(0,0,-.04),(1.27,.86,1.19),coat,"body",.69,89000)
soft("Curl A",(-.105,0,1.19),(.136,.17,.315),coat,"body",.97,2700,-36)
soft("Curl B",(.12,.04,1.16),(.113,.15,.234),coat,"body",1,1900,40)
soft("Face",(0,-.688,.094),(1.012,.36,.718),cream,"mask",.79)
for sign in [-1,1]:
    soft("Foot",(.617*sign,-.16,-1.165),(.36,.45,.26),coat,"body",.86,6300,sign*-8)
    side="right" if sign==1 else "left"
    bpy.ops.object.empty_add(type='PLAIN_AXES',location=(sign*1.13,-.19,-.19))
    shoulder=bpy.context.object
    shoulder.name=side+" • shoulder"
    arm=soft("Mitten",(.224*sign,0,-.305),(.238,.322,.453),coat,side,.93,11000,-sign*34)
    arm.parent=shoulder
    for frame,angle in enumerate([0,16,32,48,64,80,96,112,128]):
        shoulder.rotation_euler.y=radians(-sign*angle)
        shoulder.keyframe_insert(data_path="rotation_euler",frame=frame+1)
    x=sign*.434
    soft("Eye",(x,-1.046,.153),(.087,.062,.111),black,"face",.9)
    soft("Light",(x-.026,-1.108,.194),(.021,.011,.021),glint,"face",1)
    soft("Blush",(sign*.64,-1,-.039),(.104,.027,.052),pink,"face",1)
    cord("Spectacles",[(x+.331*cos(a*.02*pi),-1.184,.147+.313*sin(a*.02*pi)) for a in range(100)],.026,night,"glasses",True)
    cord("Temple",[(sign*.752,-1.18,.153),(sign*.94,-1.1,.22)],.022,night,"glasses")
    soft("Headphones", (sign*1.273,-.24,.06),(.242,.39,.463),night,"phones",.8)
    soft("Ear cushion",(sign*1.394,-.34,.069),(.156,.339,.351),peach,"phones",.74)
    soft("Button",(sign*1.404,-.66,.08),(.06,.04,.086),metal,"phones",.89)
cord("Band",[(1.3*cos(a*pi/100),-.24,.08+1.195*sin(a*pi/100)) for a in range(101)],.071,night,"phones")
cord("Bridge",[(-.1,-1.18,.165),(0,-1.18,.19),(.1,-1.18,.165)],.024,night,"glasses")
cord("Smile",[(i/100,-1.095,-.144+.055*(i/14)**2) for i in range(-14,15)],.02,night)
# The personal badge is a rounded four-point glimmer.
star=[(.898,-1.01,.78)]
for n in range(80):
    t=pi*n/40
    r=.255/(1+1.2*sin(2*t)**2)
    star.append((.898+r*cos(t+.2),-.966,.78+r*sin(t+.2)))
badge=mesh("Sun pin",star,[(0,i+1,1+(i+1)%80) for i in range(80)],metal,"star")
solid=badge.modifiers.new("Pin","SOLIDIFY");solid.thickness=.048
bevel=badge.modifiers.new("Rounded","BEVEL");bevel.width=.018;bevel.segments=4

scene.frame_start=1
scene.frame_end=9
scene.frame_set(1)
def choose(keep):
    for key,objs in layers.items():
        for obj in objs:obj.hide_render=obj.hide_viewport=key not in keep

def render(name,keep,size,folder=out):
    choose(keep)
    scene.render.resolution_x=scene.render.resolution_y=size
    scene.render.filepath=str(folder/(name+".png"))
    print("Rendering",name,flush=True)
    bpy.ops.render.render(write_still=True)

main=["body","left","right","mask","face"]
choose(main)
scene.render.resolution_x=scene.render.resolution_y=720
scene.render.filepath="//preview.png"
scene.render.use_persistent_data=False
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(work/"Alvis.blend"),compress=True)
scene.render.use_persistent_data=True
render("preview",main,620,work)
render("body",["body"],704)
for layer in ("mask","phones","glasses","star"):
    render(layer,[layer],544)
scene.cycles.samples=10
for i in range(9):
    scene.frame_set(i+1)
    render("arm"+str(i),["right"],416)
