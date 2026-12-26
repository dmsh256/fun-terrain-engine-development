"""Build the A1 and B1–3 taiga stumps in Blender. One draw material per stump."""
from math import sin, cos, tau, pi, sqrt
from pathlib import Path
from random import Random

import bpy
import bmesh
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree

root = Path(__file__).resolve().parents[2]

up = V((0, 0, 1))
white = V((1, 1, 1))
bark = V((0.78, 0.83, 0.92))
wood = V((0.086, 0.126, 0.245))
heart = V((0.016, 0.028, 0.079))
moss = V((0.098, 0.109, 0.032))


def ray(a):
    return V((cos(a), sin(a), 0))


class Model:
    def __init__(self, name):
        self.name = name
        self.points, self.faces, self.colors, self.uv = [], [], [], []

    def face(self, points, color, material=1, uv=None):
        start = len(self.points)
        self.faces.append(tuple(range(start, start+len(points))))
        self.points.extend(points)
        self.colors.extend([(*color, material)] * len(points))
        self.uv.extend(uv if uv else [(p.x, p.z) for p in points])

    def band(self, a, b, color, material=0, repeats=1, v=None):
        n = len(a)
        for i in range(n):
            j = (i+1) % n
            pts = [a[i], a[j], b[j], b[i]]
            uv = [(repeats * k/n, p.z * 0.95 if v is None else v[t])
                  for k, t, p in zip((i, i+1, i+1, i), (0, 0, 1, 1), pts)]
            self.face(pts, color, material, uv)

    def stem(self, path, radii, sides=9, color=bark):
        # Round the bends without moving the buried tips or branch attachments.
        if len(path) > 2:
            samples = [(i, t) for i in range(len(path)-1) for t in (0.22, 0.78)]
            path = [path[0]] + [path[i].lerp(path[i+1], t) for i,t in samples] + [path[-1]]
            radii = [radii[0]] + [radii[i]*(1-t)+radii[i+1]*t for i,t in samples] + [radii[-1]]
        # Transport the cross section around bends to keep bark aligned with each root.
        axis = (path[1]-path[0]).normalized()
        side = axis.orthogonal().normalized()
        length = 0
        for i, (p, r) in enumerate(zip(path, radii)):
            axis = (path[min(i+1, len(path)-1)] - path[max(i-1, 0)]).normalized()
            side = (side - axis*axis.dot(side)).normalized()
            across = axis.cross(side)
            section = [p + (side*cos(a) + across*sin(a)) * r * (1 + 0.07*sin(3*a+i*0.2))
                       for a in [tau*k/sides for k in range(sides)]]
            if i:
                end = length + (p-path[i-1]).length
                self.band(prev, section, color, 0, 0.48, (length, end))
                length = end
            prev = section
        self.face(section, wood, 0.5)

    def mound(self, center, extent, color, angle, sides=9):
        # Small asymmetric domes for raised moss, slate and fungus shelves.
        x, y, h = extent
        rings = []
        for z, scale in ((-0.74, 0.55), (-0.12, 1), (0.54, 0.86), (0.96, 0.46)):
            ring = []
            for i in range(sides):
                a = i*tau/sides
                f = scale * (1 + 0.13*sin(3*a+angle) + 0.06*cos(5*a))
                ring.append(center + ray(angle)*x*f*cos(a) + ray(angle+pi/2)*y*f*sin(a)
                            + up*h*(z + 0.13*sin(a*2)))
            if rings:
                self.band(rings[-1], ring, color * (0.86+0.24*z), 1)
            rings.append(ring)
        self.face(rings[0][::-1], color*0.56)
        self.face(rings[-1], color*1.1)

    def carpet(self, grid, detailed=False):
        # Use distances around the rim and down the bark as moss texture coordinates.
        def distances(points):
            result = [0]
            for a,b in zip(points, points[1:]):
                result.append(result[-1]+(b-a).length)
            return result
        u = distances([row[len(row)//2] for row in grid])
        v = distances(grid[len(grid)//2])
        for i,(a,b) in enumerate(zip(grid, grid[1:])):
            for j in range(len(a)-1):
                c = moss * (0.80 + 0.25*sin(j*2.1+a[j].x*5))
                uv = [(u[i],v[j]),(u[i+1],v[j]),(u[i+1],v[j+1]),(u[i],v[j+1])]
                self.face([a[j],b[j],b[j+1],a[j+1]], c, .875 if detailed else 1, uv)

    def finish(self, index):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.points, [], self.faces)
        mesh.update()
        # Short-range ambient occlusion catches the hollow, bark overlaps and roots.
        tree = BVHTree.FromPolygons(self.points, self.faces)
        normals = {}
        for poly in mesh.polygons:
            for i in poly.vertices:
                normals.setdefault(tuple(self.points[i]), V((0,0,0)))
                normals[tuple(self.points[i])] += poly.normal * poly.area
        rays = []
        for k in range(40):
            z = (k+0.5)/20 - 1
            rays.append(ray(k*2.399963)*sqrt(1-z*z) + up*z)
        exposure = {}
        for key, n in normals.items():
            n.normalize()
            p = V(key) + n*0.004
            light = sum(n.dot(d) for d in rays if n.dot(d)>0 and p.z+d.z*0.22>0
                        and tree.ray_cast(p, d, 0.45)[0] is None)
            exposure[key] = 0.30 + 0.70*min(1, light/10)
        attr = mesh.color_attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
        for i, c in enumerate(self.colors):
            f = exposure[tuple(self.points[i])]
            attr.data[i].color = (c[0]*f, c[1]*f, c[2]*f, c[3])
        tex = mesh.uv_layers.new(name="Grain")
        for loop in mesh.loops:
            tex.data[loop.index].uv = self.uv[loop.vertex_index]
        # Explicit diagonals for twisted bark quads and non-planar rim caps.
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.triangulate(bm, faces=list(bm.faces), quad_method='BEAUTY', ngon_method='EAR_CLIP')
        bm.to_mesh(mesh)
        bm.free()
        # UV and colour splits must not split lighting across worn wood.
        mesh.update()
        shading = []
        for poly in mesh.polygons:
            poly.use_smooth = True
            for i in poly.vertices:
                face = poly.normal
                shared = normals[tuple(mesh.vertices[i].co)]
                strength = 0.88 if self.colors[i][3] < 0.75 else 0.25
                shading.append(face.lerp(shared, strength).normalized() if face.dot(shared)>0 else face.copy())
        mesh.normals_split_custom_set(shading)
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.location.x = index*3.6
        print(self.name, sum(len(f)-2 for f in self.faces), "triangles")


def build(index, name, radius, height):
    m = Model("Stump_" + name)
    rng = Random(name)
    n = 48
    angles = [(i+rng.uniform(-0.18, 0.18))*tau/n for i in range(n)]
    bulges = [1 + 0.06*sin(3*a) + 0.05*cos(7*a) + rng.uniform(-0.038, 0.038) for a in angles]
    slopes = [-0.27, -0.14, 0.32, 0.08]
    tops = []
    for i, a in enumerate(angles):
        z = height + slopes[index]*cos(a) + 0.08*sin(3*a) + rng.uniform(-0.055,0.055)
        if index == 1:
            z += 0.14*sin(a) + 0.14*max(0, cos(a*4))**5
        if index == 2:
            z += 0.18 * sin(a) + 0.15 * cos(2*a)
        if index == 3:
            z += 0.24*cos(2*a)
        tops.append(z)

    # Preserve the broad directional break, erode the sharp peaks and notches.
    for _ in range(3):
        tops = [(tops[i-1] + 2*tops[i] + tops[(i+1)%n])/4 for i in range(n)]
        bulges = [(bulges[i-1] + 2*bulges[i] + bulges[(i+1)%n])/4 for i in range(n)]

    def center(z):
        return V((slopes[index]*z*z*0.34, 0.075*sin(3*z), z))

    def wall(i, t, lift=0):
        z = -0.18 + (tops[i]+0.18)*t
        a = angles[i] + 0.22*t + 0.065*sin(5*t + angles[i])
        flare = max(0, 1-z/0.59)**2
        r = radius*(bulges[i] + flare*(0.19+0.27*cos(3*a)**4) - 0.07*t)
        return center(z) + ray(a)*(r+lift)

    rings = [[wall(i, t) for i in range(n)] for t in (0,0.19,0.32,0.49,0.7,0.89)]
    crest = [wall(i, 1) for i in range(n)]
    rings.append([p-up*min(0.052, (p.z-q.z)*0.72) for p,q in zip(crest,rings[-1])])
    for a, b in zip(rings, rings[1:]):
        m.band(a, b, bark*0.83, 0, 2)
    m.face(rings[0][::-1], bark*0.3, 0)

    # Low-relief weathered plates taper back into the trunk at both ends.
    for row in range(3):
        for k in range(16):
            i = (3*k+row) % n
            t = 0.16 + 0.22*row + rng.uniform(-0.045,0.065)
            h = min(0.99, t+rng.uniform(0.28,0.43))
            left, right = (i-2)%n, (i+2)%n
            low = wall(i, t, -0.004)
            mid = wall(i, t+0.14, rng.uniform(0.016,0.036))
            high = wall(i, h, -0.012)
            for sign, j in ((-1,left), (1,right)):
                side = wall(j, t+0.115, -0.009)
                corner = wall(j, h-0.05, -0.018)
                u = k/8
                for pts in ([low,side,mid], [mid,side,corner,high]):
                    pts = pts if sign == 1 else pts[::-1]
                    m.face(pts, bark, 0, [(u + (sign*0.075 if p in (side,corner) else 0),p.z) for p in pts])

    # Roll the outer wall over into the core through a rounded shoulder.
    outer = rings[-1]
    for scale,drop in ((0.982,0.023),(0.94,0.006),(0.88,0.004),(0.83,0.017),(0.79,0.046)):
        lip = []
        for p,a in zip(crest,angles):
            wear = 1 + 0.23*sin(5*a+index) + 0.14*cos(8*a)
            lip.append(p - (p-center(p.z))*((1-scale)*wear) - up*drop*wear)
        m.band(outer, lip, bark*0.95, 0, 2)
        outer = lip
    rim = crest
    end_grain = index in (0, 2)
    core_tag = 0.65 if end_grain else 0.5

    def core_uv(p):
        if not end_grain:
            return (p.y+0.5, p.x+p.z*0.36)
        # Project relative to the moving trunk axis, so the rings follow the
        # cross-section even where the broken surface slopes steeply.
        delta = (p-center(p.z)) / radius
        turn = 0.42 if index == 0 else 2.18
        return (0.5+0.54*delta.dot(ray(turn)), 0.5+0.54*delta.dot(ray(turn+pi/2)))

    def core_color(tint):
        return (tint.x*1.38, tint.y*1.62, tint.z*1.72) if end_grain else tint

    prev = lip
    outer_radius = 1.0
    for step, f in enumerate((0.92, 0.74, 0.45, 0.18)):
        ring = []
        for i, p in enumerate(lip):
            if index == 1:
                z = (0.21 + (p.z-0.21)*[0.86,0.22,0.06,0][step])
            else:
                z = height - (0.18 if index != 3 else 0.16) + (p.z-height+0.18)*f*f
            ring.append(center(z)+(p-center(p.z))*f)
        for i in range(n):
            j = (i+1)%n
            pts = [prev[i], prev[j], ring[j], ring[i]]
            if index == 1:
                m.face(pts, bark*[0.84,0.38,0.15,0.08][step], 0,
                       [(u*2/n, p.z) for u,p in zip((i,i+1,i+1,i),pts)])
            else:
                # The damp heart darkens gradually towards the pith.
                m.face(pts, wood, core_tag, [core_uv(p) for p in pts])
                for k, distance in enumerate((outer_radius, outer_radius, f, f)):
                    a = angles[i if k in (0,3) else j]
                    decay = 0.78 + 0.16*cos(3*a+index) + 0.06*sin(7*a)
                    m.colors[-4+k] = (*core_color(heart.lerp(wood, decay * distance**3)), core_tag)
        prev = ring
        outer_radius = f
    m.face(prev, core_color(heart*(0.4 if index==1 else 1)), core_tag, [core_uv(p) for p in prev])

    for k in range(7):
        a = k*tau/7+rng.uniform(-0.22,0.22)
        out, side = ray(a), ray(a+pi/2)
        reach = radius*rng.uniform(2.12,3.18)
        bend = rng.choice((-1,1))*rng.uniform(0.12,0.32)
        rise = 0.79 + 0.23*sin(2.7*k)
        path = [out*(radius*0.51)+up*min(height*0.68,0.55)*rise,
                out*radius+up*0.32*rise, out*radius*1.37+side*bend*0.36+up*0.15*rise,
                out*reach*0.71+side*bend+up*0.049, out*reach*0.9+side*bend*0.7+up*0.018,
                out*reach+side*bend*0.84-up*0.085]
        m.stem(path, [0.19,0.186,0.139,0.097,0.052,0.018], 11, bark*0.76)
        m.stem([path[2], path[3]-side*bend*0.89, path[4]-side*bend*1.65-up*0.032,
                path[5]-side*bend*1.72], [0.084,0.067,0.035,0.008], 7)
        if k%3 == index%3:
            grid = []
            for j in range(10):
                t = j/9
                row = []
                for col in range(9):
                    s = (col-4)/4
                    u = 0.6+t*(2.4+0.35*sin(col*4+k))
                    q = int(u)
                    p = path[q].lerp(path[q+1],u-q)
                    r = 0.22-0.036*u
                    z = r*(1.16-0.71*s*s) - (0.085 if j in (0,9) else 0)
                    row.append(p+side*r*s*0.88+up*(z+rng.uniform(-0.012,0.012)))
                grid.append(row)
            m.carpet(grid, detailed=True)

    for start in ((4,21,32) if index in (1,3) else (6,28)):
        grid = []
        count = 9 if index in (1,3) else 6
        for col in range(count):
            i = (start+col)%n
            lift = 0.019 if col not in (0,count-1) else -0.018
            length = rng.uniform(0.10,0.30)
            grid.append([wall(i,1-length,-0.009),wall(i,1-length*0.43,lift),
                         wall(i,0.99,lift)+up*lift, rim[i].lerp(lip[i],0.55)+up*lift,
                         lip[i]-up*0.02])
        m.carpet(grid, detailed=True)

    if index == 2:
        m.stem([V((-0.09,0,0.58)),V((-0.52,0,0.78)),V((-0.72,0.04,1.05))],
               [0.136,0.095,0.058])
        m.stem([V((-0.55,0,0.82)),V((-0.81,-0.04,0.87))],[0.066,0.025])
        for a,z,r in ((-0.48,0.89,0.235),(-0.93,0.68,0.185),(-0.62,0.49,0.14)):
            p = center(z)+ray(a)*(radius+0.072)
            m.mound(p,(r,r*1.02,r*0.32),linear("c7a779"),a,12)
            m.mound(p+up*r*0.14,(r*0.96,r*0.98,r*0.27),linear("934b2c"),a,12)
    if index == 3:
        start = len(m.points)
        m.mound(V((0,0,0.46)),(0.43,0.41,0.15),moss,0)
        for j in range(start,len(m.points)):
            m.colors[j] = (*m.colors[j][:3],.875)
            m.uv[j] = (m.points[j].x,m.points[j].y)
        m.mound(V((0.31,-0.4,0.26)),(0.29,0.22,0.35),linear("565660"),0.6,7)
        m.stem([up*0.45,up*1.34],[0.044,0.011])
        for layer in range(5):
            z = 0.83+layer*0.132
            for k in range(7):
                a = k*tau/7+layer*1.37
                length = (0.33-0.052*layer)*rng.uniform(0.82,1.1)
                tip = up*(z-0.095)+ray(a)*length
                ridge = up*(z+0.045)+ray(a)*length*0.5
                for sign in (-1,1):
                    wing = up*(z-0.062)+ray(a+sign*0.65)*length*0.78
                    pts = [up*(z+0.108),ridge,tip,wing]
                    m.face(pts if sign==1 else pts[::-1],linear("59612f")*(0.7+0.14*layer))
    m.finish(index)


def linear(code):
    return V([((v/255+0.055)/1.055)**2.4 for v in bytes.fromhex(code)])


def save_collection(blend_path, fbx_path):
    # Mirror the Unity material in Blender's material preview.
    material = bpy.data.materials.new("Taiga Wood")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    link = material.node_tree.links.new
    color = nodes.new("ShaderNodeVertexColor")
    color.layer_name = "Color"
    color.location = (-1000, 400)
    mix = nodes.new("ShaderNodeMixRGB")
    mix.location = (-480, 0)
    for i, filename in enumerate(("Spruce Bark.png", "Split Wood.png")):
        tex = nodes.new("ShaderNodeTexImage")
        tex.location = (-1000, -320*i)
        tex.image = bpy.data.images.load(str(root/"Assets/Textures/Forest"/filename))
        tex.image.pack()
        link(tex.outputs["Color"], mix.inputs[i+1])
        threshold = nodes.new("ShaderNodeMath")
        threshold.location = (-740+320*i, 440)
        threshold.operation = "GREATER_THAN"
        threshold.inputs[1].default_value = 0.25 + i*0.5
        link(color.outputs["Alpha"], threshold.inputs[0])
        if i == 0:
            link(threshold.outputs[0], mix.inputs[0])
    end_tex = nodes.new("ShaderNodeTexImage")
    end_tex.location = (-740, -630)
    end_tex.image = bpy.data.images.load(str(root/"Assets/Textures/Forest/End Grain.png"))
    end_tex.image.pack()
    is_end = nodes.new("ShaderNodeMath")
    is_end.location = (-740, -180)
    is_end.operation = "GREATER_THAN"
    is_end.inputs[1].default_value = 0.575
    link(color.outputs["Alpha"], is_end.inputs[0])
    grain = nodes.new("ShaderNodeMixRGB")
    grain.location = (-430, -260)
    link(is_end.outputs[0], grain.inputs[0])
    link(mix.outputs[0], grain.inputs[1])
    link(end_tex.outputs[0], grain.inputs[2])
    multiply = nodes.new("ShaderNodeMixRGB")
    multiply.location = (-200, 120)
    multiply.blend_type = "MULTIPLY"
    multiply.inputs[0].default_value = 1
    link(color.outputs["Color"], multiply.inputs[1])
    link(grain.outputs[0], multiply.inputs[2])
    finish = nodes.new("ShaderNodeMixRGB")
    finish.location = (20, 220)
    link(threshold.outputs[0], finish.inputs[0])
    link(multiply.outputs[0], finish.inputs[1])
    link(color.outputs["Color"], finish.inputs[2])
    shader = nodes.get("Principled BSDF")
    shader.location = (240, 220)
    shader.inputs["Roughness"].default_value = 0.88
    link(finish.outputs[0], shader.inputs["Base Color"])
    nodes.get("Material Output").location = (560, 220)
    for obj in bpy.context.scene.objects:
        obj.data.materials.append(material)
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_path))
    for obj in bpy.context.scene.objects:
        obj.data.materials.clear()
    bpy.ops.export_scene.fbx(filepath=str(fbx_path), object_types={'MESH'},
                             bake_anim=False, bake_space_transform=True, axis_forward='-Z',
                             axis_up='Y', colors_type='LINEAR', apply_scale_options='FBX_SCALE_ALL')

if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    build(0,"A1_Windfall",0.44,0.86)
    build(1,"B1_Hollow",0.56,0.72)
    build(2,"B2_Shelves",0.40,0.99)
    build(3,"B3_Nurse",0.51,0.61)

    save_collection(root/"Tools/ForestStumps/Taiga.blend", root/"Assets/Models/Forest/TaigaStumps.fbx")
