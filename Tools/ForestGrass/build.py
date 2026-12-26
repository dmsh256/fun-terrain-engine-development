"""Run with Blender in background mode from the project root."""
import math
import random
from pathlib import Path
import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[2]
bpy.ops.wm.read_factory_settings(use_empty=True)
palette = {
    "Olive": ("342f20", "656333", "a29b52"),
    "Ochre": ("432c1e", "97622f", "daaa56"),
    "Copper": ("3b211c", "93412a", "d67843"),
}


def linear(hex_color):
    return Vector([((v / 255 + 0.055) / 1.055) ** 2.4 for v in bytes.fromhex(hex_color)])


def tuft(kind, index, color, height, radius, blades, bend):
    rng = random.Random(kind + str(index))
    name = f"{kind}_{index:02d}_{color}"
    vertices, faces, colors = [], [], []
    base, mid, tip = map(linear, palette[color])
    # Offset rosettes break up the outline when the patch is seen from above.
    for group in range(3):
        angle = group * 2.4 + rng.uniform(-0.55, 0.55)
        center = Vector((math.cos(angle), math.sin(angle), 0)) * (radius * group * 0.52)
        count = (blades, blades // 2, blades // 3)[group]
        for i in range(count):
            a = angle + i * 2.4 + rng.uniform(-0.4, 0.4)
            outward = Vector((math.cos(a), math.sin(a), 0))
            side = Vector((-outward.y, outward.x, 0))
            fan = rng.uniform(0.15, 1)
            origin = center + outward * (fan * radius * 0.48)
            h = height * (1 - group * 0.14) * (1 - fan * 0.33) * rng.uniform(0.83, 1.1)
            width = rng.uniform(0.009, 0.018) * (0.77 if kind == "Dry" else 1)
            reach = outward * (height * bend * fan) + Vector((height * index * 0.045, 0, 0))
            edge = (side + outward * rng.uniform(-0.65, 0.65)).normalized() * width
            knee = origin + reach * 0.28 + Vector((0, 0, h * 0.63))
            end = origin + reach + side * rng.uniform(-0.024, 0.024) + Vector((0, 0, h))
            foot = origin - Vector((0, 0, 0.035))
            j = len(vertices)
            vertices.extend([foot - edge, foot + edge, knee - edge * 0.68, knee + edge * 0.68, end])
            faces.extend([(j, j+1, j+2), (j+2, j+1, j+3), (j+2, j+3, j+4)])
            tint = rng.uniform(0.66, 1.12)
            colors.extend([c * tint for c in (base, base, mid, mid * 0.87, tip)])
    add_mesh(name, kind, index, vertices, faces, colors)


def add_mesh(name, kind, index, vertices, faces, colors):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    attr = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
    for item, rgb in zip(attr.data, colors):
        item.color = (*rgb, 1)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = ((index - 1) * 0.85, ("Short", "Wild", "Dry").index(kind) * 0.8, 0)


def patch(kind, index, color, height, width, spread, arch, sweep, clusters, blades, seeds=0):
    """Build asymmetric fans with a second bend for drooping or swept tips."""
    name = f"{kind}_{index:02d}_{color}"
    rng = random.Random(name)
    base, mid, tip = map(linear, palette[color])
    vertices, faces, colors = [], [], []
    up = Vector((0, 0, 1))

    def ribbon(points, widths, edge, shades):
        start = len(vertices)
        for k, (point, half_width, shade) in enumerate(zip(points, widths, shades)):
            j = start + 2 * k
            if half_width:
                vertices.extend((point - edge * half_width, point + edge * half_width))
                colors.extend((shade, shade * 0.89))
                if k:
                    faces.extend(((j-2, j-1, j), (j, j-1, j+1)))
            else:
                vertices.append(point)
                colors.append(shade)
                faces.append((j-2, j-1, j))

    for x, y, size in clusters:
        center = Vector((x, y, 0))
        for i in range(round(blades * size)):
            angle = 2.4 * i + rng.uniform(-0.42, 0.42)
            radial = Vector((math.cos(angle), math.sin(angle), 0))
            edge = Vector((-radial.y, radial.x, 0))
            fan = rng.uniform(0.18, 1)
            foot = center + radial * (0.045 * fan)
            run = (radial * (spread * fan) + Vector((sweep, 0, 0))) * size
            h = size * height * rng.uniform(0.72, 1.04) * (1 - fan * 0.19)
            w = width * rng.uniform(0.6, 1.15)
            tint = rng.uniform(0.68, 1.12)
            ribbon([foot - up * 0.032, foot + run * 0.16 + up * h * 0.55,
                    foot + run * 0.56 + up * h * 0.88,
                    foot + run + up * h * (1 - arch * fan)],
                   [w * 0.65, w, w * 0.56, 0], edge,
                   [base, mid * tint, mid.lerp(tip, 0.38) * tint, tip * tint])

    # The ripe heads sit on thin stalks above the leaves. Cross the husks for side views.
    for i in range(seeds):
        angle = i * 2.4
        axis = Vector((math.cos(angle), math.sin(angle), 0))
        edge = Vector((-axis.y, axis.x, 0))
        foot = axis * 0.035
        neck = foot + axis * rng.uniform(0.04, 0.11) + up * height * rng.uniform(1.02, 1.22)
        head = up * 0.049 + axis * 0.022
        ribbon([foot - up * 0.025, neck, neck + head], [0.004, 0.003, 0], edge, [base, mid, tip])
        for side in (edge, axis):
            ribbon([neck, neck + head * 0.42, neck + head], [0.004, 0.009, 0], side,
                   [mid, tip * 0.83, tip.lerp(Vector((0.9, 0.66, 0.32)), 0.3)])
    add_mesh(name, kind, index, vertices, faces, colors)


for i, h in enumerate((0.11, 0.135, 0.15, 0.16), 1):
    tuft("Short", i, "Olive", h, 0.105, 18 + i, 0.94)
for i, h in enumerate((0.23, 0.30, 0.21, 0.28), 1):
    tuft("Wild", i, "Olive" if i <= 2 else "Ochre", h, 0.135, 16 + i, 0.8)
for i, h in enumerate((0.34, 0.24, 0.31), 1):
    tuft("Dry", i, "Ochre" if i == 1 else "Copper", h, 0.115, 15 + i, 0.56 + i * 0.1)

single = [(0, 0, 1)]
pair = single + [(-0.12, 0.065, 0.72)]
mat = pair + [(0.13, 0.02, 0.78), (0.05, -0.10, 0.6)]
# Height, blade half-width, spread, tip droop, sideways sweep, roots, blades, seed heads.
patch("Short", 5, "Olive", 0.11, 0.016, 0.115, 0.57, 0, mat, 8)
patch("Short", 6, "Olive", 0.16, 0.022, 0.145, 0.32, 0.025, single, 16)
patch("Short", 7, "Olive", 0.14, 0.011, 0.072, 0.18, 0.098, pair, 15)
patch("Wild", 5, "Olive", 0.29, 0.018, 0.265, 0.62, 0.02, single, 24)
patch("Wild", 6, "Olive", 0.225, 0.011, 0.132, 0.21, 0.04, pair, 11, 3)
patch("Wild", 7, "Ochre", 0.26, 0.015, 0.14, 0.43, 0.165, pair, 14)
patch("Dry", 4, "Ochre", 0.25, 0.009, 0.106, 0.20, 0.018, single, 17, 5)
patch("Dry", 5, "Ochre", 0.175, 0.012, 0.18, 0.72, 0.045, mat, 7)
patch("Dry", 6, "Copper", 0.218, 0.014, 0.155, 0.42, 0.02, pair, 11, 2)

bpy.ops.wm.save_as_mainfile(filepath=str(root / "Tools/ForestGrass/ForestGrass.blend"))
bpy.ops.export_scene.fbx(filepath=str(root / "Assets/Models/Forest/ForestGrass.fbx"), object_types={'MESH'},
                         bake_anim=False, bake_space_transform=True, axis_forward='-Z',
                         axis_up='Y', colors_type='LINEAR', apply_scale_options='FBX_SCALE_ALL')
