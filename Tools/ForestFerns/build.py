"""Rebuild the editable fern collection and its Unity mesh library with Blender."""
import math
from pathlib import Path
from random import Random

import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[2]
bpy.ops.wm.read_factory_settings(use_empty=True)
up = Vector((0, 0, 1))
palette = {
    "Olive": ("392f20", "556526", "9baf46"),
    "Ochre": ("452d1d", "996632", "dbaa60"),
    "Copper": ("43231e", "9c462d", "df8151"),
}


def linear(code):
    return Vector([((v / 255 + 0.055) / 1.055) ** 2.4 for v in bytes.fromhex(code)])


def fern(index, color, height, radius, count, pairs, droop):
    name = f"Fern_{index:02d}_{color}"
    rng = Random(name)
    base, mid, gold = map(linear, palette[color])
    vertices, faces, colors, uvs = [], [], [], []

    def leaf(start, run, side, width, shade):
        # Narrow blades with a broad shoulder and a softly tapered end.
        j = len(vertices)
        front = start + run * .28
        back = start + run * .79 - up * width * .22
        vertices.extend((start, front-side*width, front+side*width,
                         back-side*width*.65, back+side*width*.72,
                         start+run-up*width*.56))
        faces.extend(((j,j+1,j+2), (j+1,j+3,j+2), (j+2,j+3,j+4), (j+3,j+5,j+4)))
        colors.extend(shade*f for f in (.46,.79,1.04,1.09,1.23,1.42))
        uvs.extend(((0,.5),(.28,0),(.28,1),(.79,.16),(.79,.86),(1,.5)))

    phase = rng.uniform(0,math.tau)
    for i in range(count):
        angle = phase + i*math.tau/count + rng.uniform(-.15,.15)
        out = Vector((math.cos(angle),math.sin(angle),0))
        side = Vector((-out.y,out.x,0))
        outer = rng.uniform(.52,.98) if i%2 else rng.uniform(.04,.49)
        reach = radius*(.74+.29*outer)*rng.uniform(.94,1.08)
        h = height*(1-.35*outer)
        twist = rng.uniform(-.18,.18)
        tint = rng.uniform(.78,1.06)*(1-outer*.17)

        def spine(t):
            rise = h*(1-(1-t)**2-droop*outer*t**3)
            return out*(.008+reach*t) + side*(reach*twist*t*t) + up*rise

        step = .84/pairs
        for k in range(pairs+2):
            t = 0 if k == 0 else .16+(k-1)*step
            pos = spine(t) if k else spine(0)-up*.035
            shade = base.lerp(mid,min(1,2*t)).lerp(gold,t*t*.38)*tint
            j = len(vertices)
            edge = side*(.0048-t*.0036)
            vertices.extend((pos-edge,pos+edge))
            colors.extend((shade,shade*1.12))
            uvs.extend(((0,0),(0,0)))
            if k:
                faces.extend(((j-2,j-1,j),(j,j-1,j+1)))

        for k in range(pairs):
            for sign in (-1,1):
                # Stagger the two rows slightly, tapering all the way to the point.
                t = .16+(k+(.22 if sign>0 else 0))*step
                along = (spine(t+.02)-spine(t-.02)).normalized()
                length = reach*.208*(1-t**2.35)*min(1,.68+k*.16)
                sweep = .23+.43*t
                run = (side*sign + along*sweep + up*(.14-.22*t))
                run *= length*rng.uniform(.92,1.06)
                width = min(length*.27,reach*step*.56*(1-.23*t))
                shade = mid.lerp(gold,.08+.49*t*t)*tint*rng.uniform(.87,1.1)
                leaf(spine(t),run,along-side*sign*sweep,width,shade)
        leaf(spine(.97),spine(1.035)-spine(.97),side,reach*.014,mid.lerp(gold,.72)*tint)

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    uv = mesh.uv_layers.new(name="Leaflet")
    for loop in mesh.loops:
        uv.data[loop.index].uv = uvs[loop.vertex_index]
    attr = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
    for item, rgb in zip(attr.data, colors):
        item.color = (*rgb, 1)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = ((index - 1) % 3 * 1.3, (index - 1) // 3 * 1.3, 0)


# Height, crown radius, fronds, leaflet pairs, outer frond droop.
fern(1, "Olive", 0.34, 0.39, 6, 14, 0.65)
fern(2, "Ochre", 0.43, 0.34, 6, 13, 0.49)
fern(3, "Copper", 0.29, 0.36, 5, 13, 0.63)
fern(4, "Olive", 0.48, 0.32, 6, 13, 0.40)
fern(5, "Ochre", 0.31, 0.45, 7, 15, 0.70)
fern(6, "Copper", 0.40, 0.40, 6, 14, 0.58)

bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(root / "Tools/ForestFerns/ForestFerns.blend"))
bpy.ops.export_scene.fbx(filepath=str(root / "Assets/Models/Forest/ForestFerns.fbx"), object_types={'MESH'},
                         bake_anim=False, bake_space_transform=True, axis_forward='-Z',
                         axis_up='Y', colors_type='LINEAR', apply_scale_options='FBX_SCALE_ALL')

