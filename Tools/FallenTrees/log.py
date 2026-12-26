"""Single weathered spruce log, in metres. Run with Blender --background --python Tools/FallenTrees/log.py."""
import sys
from pathlib import Path
from math import pi, tau, sin, cos
from random import Random
import bpy
from mathutils.bvhtree import BVHTree
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"ForestStumps"))
from taiga import Model, V, root, bark, moss, white, save_collection

bpy.ops.wm.read_factory_settings(use_empty=True)
m = Model("MossyLog")
rng = Random(79)


def axis(x):
    return V((x, .055*sin(x*1.4), .46-.034*x))


def surface(x, a, extra=0):
    r = axis(x).z + .022*sin(5*a+x*.7) + .013*cos(9*a-x) + extra
    return axis(x) + V((0, cos(a), sin(a)))*r


# Rounded bark lip around recessed, dark end grain. Carry the UVs across the bevel.
angles = [i*tau/32 for i in range(32)]
for i in range(41):
    x = -3.2 + .16*i
    ring = [surface(x+.095*sin(3*a+x)+.04*cos(7*a), a) for a in angles]
    if i:
        m.band(prev, ring, bark, 0, 2, ((x-.16)*.74,x*.74))
    prev = ring
    if i not in (0,40):
        continue
    end = 1 if i else -1
    center = axis(x-end*.09)
    lip = [p.lerp(axis(x+end*.19),.09) for p in ring]
    m.band(ring if i else lip, lip if i else ring, bark, 0, 2, (0,.04))
    outer = lip
    for f,g in [(1,.86),(.86,.54),(.54,0)]:
        inner = [center.lerp(p,g) for p in lip]
        for j,a in enumerate(angles):
            k = (j+1)%len(angles)
            ids = [(outer,j,f),(outer,k,f),(inner,k,g)]
            if g:
                ids.append((inner,j,g))
            if not i:
                ids.reverse()
            m.face([r[n] for r,n,t in ids],white*(.53+.32*f),.65,
                   [(.5+.48*t*cos(angles[n]),.5+.48*t*sin(angles[n])) for r,n,t in ids])
        outer = inner

trunk = BVHTree.FromPolygons(m.points, m.faces)

# Broken limb collars with short, softened tips.
for x,a,length,lean in [(-2.3,2.66,.87,-.3),(-1.36,1.08,.98,.46),
                        (.45,2.3,.76,.23),(1.86,.28,.94,.4),(2.56,1.87,.58,.29)]:
    p = axis(x)
    d = V((0,cos(a),sin(a)))*length
    v = V((lean,0,.09))
    m.stem([p,p+d*.53,p+d*.78+v*.22,p+d+v,p+d+v*1.08],
           [.235,.16,.108,.067,.053],12)

# Project onto the actual bark facets so that a thin layer follows the ridges.
def bed(x,t):
    width = 1.14+.29*sin(3*x+t)+.13*cos(7*x-2*t)+.085*sin(16*x)
    a = pi/2 + t*width + .23*sin(1.5*x)
    radial = V((0,cos(a),sin(a)))
    p = trunk.ray_cast(axis(x),radial)[0]
    patch = .5+.24*sin(4*x+4*t)+.16*cos(11*x-6*t)+.1*sin(23*x+9*t)
    margin = min(1-abs(t), (3.01-abs(x))*1.6)
    height = .011+.012*patch+.003*sin(41*x-17*t)
    height *= min(1,margin*6)
    if margin < .025 or patch < .085:
        height = -.012
    return p+radial*height, radial, patch, height


def tint(patch):
    return V((.054,.071,.022)).lerp(V((.164,.178,.046)),patch)


# Stagger the edges and shade the recessed patches a cooler olive.
rows = []
for k in range(-10,11):
    row = []
    for i in range(121):
        x = -3+i*.05 + rng.uniform(-.013,.013)
        t = k/10 + rng.uniform(-.033,.033)
        if abs(k)==10:
            t = k/10
        if i in (0,120):
            x = -3+i*.05
        row.append(bed(x,t))
    rows.append(row)
for k,(a,b) in enumerate(zip(rows,rows[1:])):
    for j in range(len(a)-1):
        quad = [a[j],b[j],b[j+1],a[j+1]]
        # Unroll bark distance for the shader's fine moss pattern.
        uv = [(q[0].x, (k+offset)*.05) for q,offset in zip(quad,[0,1,1,0])]
        m.face([q[0] for q in quad],moss,.875,uv)
        m.colors[-4:] = [(*tint(q[2])*rng.uniform(.88,1.12),.875) for q in quad]

# Short sprays of tapered leaves, with darker bases and lighter tips.
along = V((1,0,0))
for _ in range(410):
    x,t = rng.uniform(-2.9,2.9),rng.uniform(-.96,.96)
    p,n,patch,h = bed(x,t)
    if h < .009 or patch < .23:
        continue
    across = n.cross(along)
    base = p-n*.008
    for j in range(3):
        a = j*tau/3 + rng.uniform(-.6,.6)
        d = along*cos(a)+across*sin(a)
        wing = n.cross(d)*rng.uniform(.005,.011)
        tip = p + d*rng.uniform(.012,.032) + n*rng.uniform(.008,.024)
        mid = base.lerp(tip,.48)
        shade = tint(patch)*rng.uniform(1.05,1.48)
        leaf = [base,mid-wing,tip,mid+wing]
        m.face(leaf,shade)
        m.colors[-4] = (*shade*.55,1)
        m.colors[-2] = (*shade*1.32,1)

bpy.context.preferences.filepaths.save_version = 0
m.finish(0)
save_collection(root/"Tools/FallenTrees/MossyLog.blend", root/"Assets/Models/Forest/MossyLog.fbx")

