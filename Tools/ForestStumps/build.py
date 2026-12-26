"""Run in Blender background mode to rebuild the pine stump collection."""
import bpy
from math import sin, cos, tau
from mathutils import Vector
from pathlib import Path
from random import Random

root = Path(__file__).resolve().parents[2]
bpy.ops.wm.read_factory_settings(use_empty=True)
up = Vector((0, 0, 1))


def linear(code):
    return Vector([((v / 255 + 0.055) / 1.055) ** 2.4 for v in bytes.fromhex(code)])


def radial(a):
    return Vector((cos(a), sin(a), 0))


bark, wood, moss = map(linear, ("584033", "af7950", "636532"))


def stump(kind, radius, height, split, hollow, mossiness):
    rng = Random(kind)
    n = 24
    verts, faces, paint = [], [], []
    angles = [(i + rng.uniform(-0.15, 0.15)) * tau/n for i in range(n)]
    bulge = [rng.uniform(0.96, 1.08) - (0.085 if i % 3 == 1 else 0) for i in range(n)]
    grain = [rng.uniform(0.78, 1.25) * (0.58 if i % 3 == 1 else 1) for i in range(n)]
    lichen = [sin(a*2 + 0.8) + 0.45*cos(a*5) + mossiness for a in angles]
    crest = [height + radius * (0.13*sin(a) + split * rng.uniform(-0.35, 0.55)) for a in angles]
    if split > 0.5:
        for i in (2, 9, 14):
            crest[i] += split * radius * rng.uniform(0.38, 0.75)

    def face(points, colors):
        start = len(verts)
        verts.extend(points)
        faces.append(tuple(range(start, len(verts))))
        paint.extend(colors)

    def join(outer, inner, colors, brightness=1):
        for i in range(n):
            j = (i+1) % n
            c = colors[i]
            face([outer[i], outer[j], inner[j], inner[i]], [c, c, c*brightness, c*brightness])

    def ring(scale, heights, twist=0, flare=0):
        return [radial(a + twist) * radius * (scale * bulge[i] + flare * (i % 4 == 0))
                + up * heights[i] for i, a in enumerate(angles)]

    # Bark grooves run the whole length of the trunk and widen into buttresses.
    foot = ring(1.27, [-0.16]*n, -0.05, 0.48)
    waist = ring(1.06, [height*0.30]*n, 0.035, 0.18)
    rim = ring(1, crest)
    join(foot, waist, [bark * v * 0.43 for v in grain], 2.05)
    join(waist, rim, [bark * v * 0.88 for v in grain], 1.32)
    inner = ring(0.85, [z + 0.014 for z in crest])
    join(rim, inner, [(moss if lichen[i] > 0.55 else bark) * grain[i] for i in range(n)], 1.24)
    top = ring(0.78, [z - 0.016 for z in crest])
    join(inner, top, [wood * 0.8]*n)
    # Uneven concentric growth rings descend into a dark heart on rotted stumps.
    for scale, tone in ((0.69, 0.92), (0.65, 0.56), (0.48, 0.85), (0.44, 0.52),
                        (0.27, 0.76), (0.23, 0.46), (0.09, 0.68)):
        depth = hollow * min(1, (0.78-scale)*4)
        levels = [height - 0.022 + (z-height)*(scale/0.78)**2 - depth*height for z in crest]
        next_ring = ring(scale, levels)
        join(top, next_ring, [wood * tone * (1 - depth)**2 * (0.31 if i in (4, 15) and scale > 0.4 else 1)
                              for i in range(n)])
        top = next_ring
    face(top, [wood * 0.42 * (1-hollow)**2]*n)
    face(foot[::-1], [bark * 0.3]*n)

    for i in range(0, n, 4):
        out = radial(angles[i])
        side = up.cross(out)
        bend = rng.uniform(-0.45, 0.45)
        end = rng.uniform(2.05, 2.86)
        previous = None
        for t, extent, w, h in ((0, 0.74, 0.42, height*0.69), (0.37, 1.32, 0.32, height*0.34),
                                (0.73, end*0.81, 0.2, 0.09), (1, end, 0.06, -0.055)):
            center = radius * (out*extent + side*bend*sin(t*3.7))
            section = [center + side*radius*w*x + up*z for x, z in
                       ((-1, -0.15), (-0.65, h*0.79), (0, h), (0.68, h*0.74), (1, -0.15))]
            if previous:
                for j in range(4):
                    c = moss if j in (1, 2) and lichen[i] > 0.2 and t < 1 else bark
                    c = c * (1.16 if j in (1, 2) else 0.71)
                    face([previous[j], section[j], section[j+1], previous[j+1]], [c, c*0.77, c*0.8, c])
            previous = section

    name = "Stump_" + kind
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    attr = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
    for item, rgb in zip(attr.data, paint):
        item.color = (*rgb, 1)
    obj = bpy.data.objects.new(name, mesh)
    obj.location.x = len(bpy.context.collection.objects) * 2.7
    bpy.context.collection.objects.link(obj)


stump("Cut", 0.32, 0.44, 0.04, 0, -0.45)
stump("Hollow", 0.49, 0.68, 0.66, 0.69, 0.38)
stump("Snag", 0.31, 1.04, 1.22, 0.22, -0.55)
stump("Mossy", 0.43, 0.48, 0.34, 0.18, 0.85)
stump("Broken", 0.38, 0.73, 0.94, 0.12, -0.14)

bpy.ops.wm.save_as_mainfile(filepath=str(root / "Tools/ForestStumps/ForestStumps.blend"))
bpy.ops.export_scene.fbx(filepath=str(root / "Assets/Models/Forest/ForestStumps.fbx"), object_types={'MESH'},
                         bake_anim=False, bake_space_transform=True, axis_forward='-Z',
                         axis_up='Y', colors_type='LINEAR', apply_scale_options='FBX_SCALE_ALL')
