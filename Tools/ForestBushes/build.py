"""Run in Blender background mode to rebuild the forest shrub meshes."""
from math import cos, sin, tau
from pathlib import Path
from random import Random

import bpy
from mathutils import Vector

root = Path(__file__).resolve().parents[2]
bpy.ops.wm.read_factory_settings(use_empty=True)
up = Vector((0, 0, 1))
palette = {
    "Olive": ("323a25", "626b36", "a3a554"),
    "Ochre": ("50371c", "986129", "d8a952"),
    "Copper": ("45241e", "98402b", "d77842"),
}


def linear(code):
    return Vector([((c / 255 + 0.055) / 1.055) ** 2.4 for c in bytes.fromhex(code)])


def radial(angle):
    return Vector((cos(angle), sin(angle), 0))


def bush(index, color, height, radius, stems, leaf_size, tilt):
    name = f"Bush_{index:02d}_{color}"
    rng = Random(name)
    shade, mid, light = map(linear, palette[color])
    bark = linear("503726")
    verts, faces, colors, uvs = [], [], [], []

    def branch(path, radii, sides):
        # Transport the cross section along the bend so the grain follows the stem.
        axis = (path[1] - path[0]).normalized()
        u = axis.orthogonal().normalized()
        phase = (len(verts)*.618034)%1
        distance = phase
        for k, (p, r) in enumerate(zip(path,radii)):
            if k:
                distance += (p-path[k-1]).length * 3.4
            axis = (path[min(k+1,len(path)-1)]-path[max(0,k-1)]).normalized()
            u = (u-axis*u.dot(axis)).normalized()
            v = axis.cross(u)
            j = len(verts)
            for i in range(sides):
                a = tau*i/sides
                ridge = sin(3*a+phase*tau+distance*.8)
                verts.append(p + (u*cos(a)+v*sin(a))*r*(1+.06*ridge))
                colors.append(bark*(.68+.55*p.z/height+.1*ridge))
                uvs.append((-3+phase+i/sides,distance))
            if k:
                for i in range(sides):
                    a,b = j+i,j+(i+1)%sides
                    faces.extend(((a-sides,b-sides,a),(a,b-sides,b)))

    def spray(point, angle, size):
        # Alternate mature leaves and small upright new growth along a twig.
        twig = (radial(angle)*.58 + up*.82)*size*.54
        root = point - twig*.24
        branch([root,root+twig], [.006,.002], 4)
        for k in range(8):
            age = k/7
            a = angle + k * 2.4 + rng.uniform(-0.32, 0.32)
            direction = radial(a)
            side = up.cross(direction)
            length = size * rng.uniform(.82,1.13) * (1-.38*age**3)
            pitch = tilt + age*.99 + rng.uniform(-.19,.19)
            run = (direction * cos(pitch) + up * sin(pitch)) * length
            width = length * rng.uniform(.235,.335)
            roll = rng.uniform(-.32,.32)
            origin = root + twig*age
            normal = direction*(-sin(pitch)) + up*cos(pitch)
            value = min(1, max(0, (point.z / height - 0.3) * 0.94 + k * 0.035 + rng.uniform(-0.14, 0.14)))
            tint = shade.lerp(mid, min(1, value*2)).lerp(light, max(0, 2*value-1))
            # Two folded cross sections give each leaf a curved midrib and rolled edges.
            j = len(verts)
            verts.append(origin)
            uvs.append((0,.5))
            colors.append(tint*.42)
            for t,w in ((.32,1),(.71,.72)):
                ridge = origin + run*t + normal*length*(.13 if t<.5 else .105)
                wing = (side + normal*roll)*width*w
                fold = normal*width*.31*w
                verts.extend((ridge-wing-fold,ridge,ridge+wing-fold))
                uvs.extend(((t,.5-.5*w),(t,.5),(t,.5+.5*w)))
                colors.extend(tint*(.68+.51*t)*v for v in (.97,.86,1.13))
            verts.append(origin+run+side*roll*width*.67)
            uvs.append((1,.5))
            colors.append(tint*1.32)
            for a,b,c in ((0,1,2),(0,2,3),(1,4,2),(2,4,5),
                          (2,5,3),(3,5,6),(4,7,5),(5,7,6)):
                faces.append((j+a,j+b,j+c))

    for i in range(stems):
        a = i * 2.4 + rng.uniform(-0.25, 0.25)
        outward = radial(a)
        extent = ((i + 0.5) / stems) ** 0.62
        h = height * (1 - 0.45 * extent**2) * rng.uniform(0.86, 1.04)
        base = outward * extent * 0.08 - up * 0.07
        elbow = outward * radius * extent * 0.53 + up * h * 0.42
        tip = outward * radius * extent + up * h
        # Keep the leaf anchors fixed and bend the stem through each fork.
        bend = up.cross(outward)*(.025*sin(a*3.7))
        collar = base.lerp(elbow,.07/(elbow.z-base.z))
        lower = elbow.lerp(tip,.11)
        upper = elbow.lerp(tip,.47)
        branch([base, collar, collar.lerp(elbow,.45)+bend,
                elbow, lower, upper, upper.lerp(tip,.55)-bend*.55, tip],
               [.043,.034,.022,.017,.018,.014,.009,.005], 9)
        spray(tip, a, leaf_size)
        for sign in (-1, 1):
            start = elbow.lerp(tip, 0.29 + 0.18 * sign)
            end = start + radial(a + sign * 1.22) * radius * 0.39 + up * h * rng.uniform(0.06, 0.19)
            delta = end-start
            branch([start,start+delta*.14+up*.012,
                    start+delta*.54+outward*.018,end],
                   [.014,.010,.007,.004], 6)
            spray(end, a + sign, leaf_size * 0.94)

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    uv = mesh.uv_layers.new(name="Leaf")
    # Split only the UVs at the back of each tube, keeping normals smooth.
    for face in mesh.polygons:
        face.use_smooth = uvs[face.vertices[0]][0] < 0
        highest = max(uvs[i][0] for i in face.vertices)
        for loop in face.loop_indices:
            u,v = uvs[mesh.loops[loop].vertex_index]
            if face.use_smooth and highest-u > .5:
                u += 1
            uv.data[loop].uv = (u,v)
    attr = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
    for item, rgb in zip(attr.data, colors):
        item.color = (*rgb, 1)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = ((index-1) % 3 * 1.9, (index-1) // 3 * 1.9, 0)


# Broad low thickets and more upright, open crowns.
bush(1, "Olive", 0.62, 0.49, 9, 0.19, -0.46)
bush(2, "Ochre", 0.72, 0.46, 8, 0.18, -0.32)
bush(3, "Copper", 0.53, 0.42, 8, 0.16, -0.38)
bush(4, "Olive", 1.02, 0.46, 9, 0.20, -0.20)
bush(5, "Ochre", 0.91, 0.52, 9, 0.21, -0.29)
bush(6, "Copper", 0.86, 0.41, 7, 0.18, -0.10)

bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(root / "Tools/ForestBushes/ForestBushes.blend"))
bpy.ops.export_scene.fbx(filepath=str(root / "Assets/Models/Forest/ForestBushes.fbx"), object_types={'MESH'},
                         bake_anim=False, bake_space_transform=True, axis_forward='-Z',
                         axis_up='Y', colors_type='LINEAR', apply_scale_options='FBX_SCALE_ALL')
