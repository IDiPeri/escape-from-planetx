"""Builds the ship, rover, generator, battery and pilot with Blender, and the textures of their materials.

Run it from the project folder; it overwrites three files in Assets/Resources/Surface:

    blender --background --factory-startup --python Tools/Blender/machine_assets.py -- Assets/Resources/Surface

Add "textures" or "models" at the end to build only that part. The two can run at the same time.

Machines.fbx         Ship, Rover, Generator, Turbine, Battery, Pickaxe and the parts of the pilot (Pilot...). Vertex colour: R = material number / 15,
                     G = how exposed an edge is (paint wears off there), A = baked ambient occlusion.
MachineAlbedo.png    RGB = colour around mid grey, A = scratches
MachineDetail.png    RG = normal, B = ambient occlusion, A = roughness

Both images hold four layers from top to bottom: painted panels, bare metal, rubber, fabric. Sizes and positions below are in
Unity's axes (Y up, units face +Z) and must fit the slots in Models.cs. MachineArt.cs gives the numbers their look.
"""
import math
import os
import sys
import tempfile
import traceback

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import surface_assets as art

# The order of MachineArt.Looks.
HULL, DARK, TRIM, TYRE, STEEL, COPPER, WINDOW, LAMP, BEACON, NOZZLE, SUIT, VISOR, WOOD = range(13)
TILE = 2.0  # metres; PlanetXMachine.shader uses the same number


# ---- Modelling ------------------------------------------------------------------------------------------

def to_blender(p):
    return Vector((-p[0], -p[2], p[1]))


class Model:
    """Collects parts in Unity's axes."""

    def __init__(self, name):
        self.name, self.parts, self.turn = name, [], 0.0

    def _add(self, bm, material, bevel, segments=2):
        if bevel > 0:
            edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 0.6]
            bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segments, profile=0.6, affect="EDGES", clamp_overlap=True)
        if bevel >= 0.02:
            # A rim inside each face keeps worn paint near the edges.
            faces = [f for f in bm.faces if min(e.calc_length() for e in f.edges) > 0.08]
            bmesh.ops.inset_individual(bm, faces=faces, thickness=0.02, depth=0)
        a = math.radians(self.turn)
        for v in bm.verts:
            x, y, z = v.co
            v.co = to_blender((x * math.cos(a) + z * math.sin(a), y, -x * math.sin(a) + z * math.cos(a)))
        # Going from Unity's axes to Blender's mirrors the shape, so turn the faces outwards again.
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if bm.calc_volume(signed=True) < 0:  # happens to thin plates
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new("part")
        bm.to_mesh(mesh)
        bm.free()
        self.parts.append((mesh, material))

    def box(self, centre, size, material, bevel=0.03, top=(1, 1), tilt=None):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1)
        for v in bm.verts:
            x, y, z = v.co
            sx, sz = top if y > 0 else (1, 1)
            v.co = (x * size[0] * sx, y * size[1], z * size[2] * sz)
        if tilt:
            bmesh.ops.rotate(bm, verts=bm.verts, matrix=Matrix.Rotation(math.radians(tilt[1]), 3, tilt[0]))
        bmesh.ops.translate(bm, verts=bm.verts, vec=centre)
        self._add(bm, material, min(bevel, min(size) * 0.45))

    def lathe(self, profile, material, sides=40, centre=(0, 0, 0), axis=(0, 1, 0), bevel=0.0):
        """Turns a list of (radius, height) around an axis."""
        bm = bmesh.new()
        rings = []
        for r, h in profile:
            if r < 1e-4:
                rings.append([bm.verts.new((0, h, 0))])
            else:
                rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / sides), h, r * math.sin(2 * math.pi * i / sides))) for i in range(sides)])
        for a, b in zip(rings, rings[1:]):
            for i in range(sides):
                j = (i + 1) % sides
                loop = [a[i % len(a)], a[j % len(a)], b[j % len(b)], b[i % len(b)]]
                unique = list(dict.fromkeys(loop))
                if len(unique) > 2:
                    bm.faces.new(unique)
        for ring in (rings[0], rings[-1]):
            if len(ring) > 2:
                bm.faces.new(ring)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        turn = Vector((0, 1, 0)).rotation_difference(Vector(axis)).to_matrix()
        bmesh.ops.rotate(bm, verts=bm.verts, matrix=turn)
        bmesh.ops.translate(bm, verts=bm.verts, vec=centre)
        self._add(bm, material, bevel)

    def tube(self, start, end, r0, r1, material, sides=16, bevel=0.0):
        axis = Vector(end) - Vector(start)
        self.lathe([(r0, 0), (r1, axis.length)], material, sides, start, axis.normalized(), bevel)

    def ball(self, centre, radii, material):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=18, v_segments=10, radius=1)
        for v in bm.verts:
            v.co = (v.co.x * radii[0] + centre[0], v.co.z * radii[1] + centre[1], v.co.y * radii[2] + centre[2])
        self._add(bm, material, 0)

    def ring(self, centre, axis, radius, thick, material, sides=24):
        loop = [(radius + thick * math.cos(a), thick * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 9)]
        self.lathe(loop, material, sides, centre, axis)

    def loft(self, rings, material, sides=24):
        """Joins ellipses (height, half width, half depth, shift in depth) into one skin, closed at both ends."""
        bm = bmesh.new()
        loops = [[bm.verts.new((rx * math.cos(2 * math.pi * i / sides), y, rz * math.sin(2 * math.pi * i / sides) + cz)) for i in range(sides)]
                 for y, rx, rz, cz in rings]
        for a, b in zip(loops, loops[1:]):
            for i in range(sides):
                j = (i + 1) % sides
                bm.faces.new((a[i], a[j], b[j], b[i]))
        bm.faces.new(loops[0])
        bm.faces.new(loops[-1])
        self._add(bm, material, 0)

    def sleeve(self, top, bottom, r0, r1, material=SUIT, folds=4, depth=0.007):
        """A tube of cloth that bunches up at both ends."""
        rings, steps = [], folds * 8
        for i in range(steps + 1):
            t = i / steps
            bunch = depth * abs(2 * t - 1) ** 1.5 * math.cos(t * folds * 2 * math.pi)
            r = r0 + (r1 - r0) * t + 0.10 * r0 * math.sin(math.pi * t) + bunch
            rings.append((top + (bottom - top) * t, r, r, 0))
        self.loft(rings, material, 20)

    def hose(self, points, radius, material):
        for a, b in zip(points, points[1:]):
            self.tube(a, b, radius, radius, material, 10)
            self.ball(b, (radius, radius, radius), material)

    def build(self):
        whole = bmesh.new()
        number = whole.faces.layers.int.new("number")
        for mesh, material in self.parts:
            first = len(whole.faces)
            whole.from_mesh(mesh)
            whole.faces.ensure_lookup_table()
            for f in whole.faces[first:]:
                f[number] = material
        # Ambient occlusion is stored per vertex, so large plain faces need some.
        for _ in range(3):
            long_edges = [e for e in whole.edges if e.calc_length() > 0.55]
            if not long_edges:
                break
            bmesh.ops.subdivide_edges(whole, edges=long_edges, cuts=1)
        bmesh.ops.triangulate(whole, faces=whole.faces)
        whole.normal_update()
        mesh = bpy.data.meshes.new(self.name)
        whole.to_mesh(mesh)
        whole.free()
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        mesh.shade_smooth()
        mesh.set_sharp_from_angle(angle=math.radians(50))
        self._paint(mesh)
        return obj

    @staticmethod
    def _paint(mesh):
        tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], [p.vertices for p in mesh.polygons])
        rays = [Vector(r).normalized() for r in np.random.default_rng(5).standard_normal((40, 3))]
        bend, count = np.zeros(len(mesh.vertices)), np.zeros(len(mesh.vertices))
        for e in mesh.edges:
            a, b = (mesh.vertices[i] for i in e.vertices)
            way = (b.co - a.co).normalized()
            bend[a.index] -= way.dot(a.normal)
            bend[b.index] += way.dot(b.normal)
            count[a.index] += 1
            count[b.index] += 1
        edge = np.clip((bend / np.maximum(count, 1) - 0.08) * 4, 0, 1)
        shade = []
        for v in mesh.vertices:
            clear = total = 0.0
            for r in rays:
                facing = r.dot(v.normal)
                if facing <= 0.05:
                    continue
                total += facing
                if tree.ray_cast(v.co + v.normal * 0.015, r, 1.0)[0] is None:
                    clear += facing
            shade.append(max(0.2, clear / max(total, 1e-5)))
        numbers = mesh.attributes["number"].data
        colours = mesh.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
        for p in mesh.polygons:
            for loop in p.loop_indices:
                v = mesh.loops[loop].vertex_index
                colours.data[loop].color = (numbers[p.index].value / 15, edge[v], 0, shade[v])
        mesh.attributes.remove(mesh.attributes["number"])


def ship():
    m = Model("Ship")
    # Engine bell, open below.
    m.lathe([(1.5, 0.3), (1.38, 0.62), (1.18, 0.95), (0.95, 1.3), (0.85, 1.3), (1.08, 0.95), (1.28, 0.62), (1.42, 0.3), (1.5, 0.3)], NOZZLE, 40)
    for h, r in ((0.55, 1.42), (0.85, 1.26), (1.12, 1.09)):
        m.ring((0, h, 0), (0, 1, 0), r, 0.035, STEEL, 40)
    m.lathe([(0, 1.28), (1.5, 1.28), (1.72, 1.36), (2.2, 2.55), (2.2, 2.62), (0, 2.62)], DARK, 48)
    m.lathe([(2.16, 2.58), (2.24, 2.62), (2.24, 2.74), (2.16, 2.78)], STEEL, 48)
    m.lathe([(2.18, 2.7), (2.2, 3.4), (2.17, 4.5), (2.1, 5.3), (2.0, 5.92)], HULL, 48)
    m.lathe([(1.98, 5.86), (2.08, 5.9), (2.06, 6.18), (1.94, 6.24)], TRIM, 48)
    m.lathe([(1.94, 6.2), (1.84, 6.8), (1.62, 7.5), (1.34, 8.1), (1.04, 8.52)], HULL, 48)
    m.lathe([(1.04, 8.46), (1.09, 8.5), (1.06, 8.6), (0.98, 8.62)], STEEL, 48)
    m.lathe([(1.01, 8.56), (0.78, 8.98), (0.5, 9.42), (0.2, 9.8), (0, 9.9)], TRIM, 48)
    m.tube((0, 9.8, 0), (0, 10.25, 0), 0.035, 0.015, STEEL, 8)
    for i in range(4):
        m.turn = 45 + i * 90
        m.box((0, 1.9, 2.7), (0.26, 3.2, 1.9), TRIM, 0.07, (0.8, 0.35))
        m.box((0, 2.0, 2.45), (0.34, 2.4, 0.5), DARK, 0.05)
        m.tube((0, 0.35, 3.5), (0, 1.7, 3.28), 0.15, 0.19, STEEL, 18, 0.02)
        m.lathe([(0, 0), (0.55, 0), (0.55, 0.12), (0.34, 0.4), (0.2, 0.5), (0, 0.5)], DARK, 20, (0, 0, 3.5))
        # Small steering jets.
        m.box((0, 5.45, 2.1), (0.34, 0.3, 0.2), DARK, 0.04)
        for side in (-1, 1):
            m.tube((0.17 * side, 5.45, 2.14), (0.33 * side, 5.45, 2.16), 0.05, 0.09, NOZZLE, 12)
        m.turn = i * 90
        m.ball((0, 7.1, 1.66), (0.34, 0.34, 0.14), WINDOW)
        m.ring((0, 7.1, 1.7), (0, 0.33, 0.94), 0.37, 0.07, STEEL, 28)
    m.turn = 0
    m.box((0, 3.6, 2.1), (1.34, 1.94, 0.24), STEEL, 0.06)
    m.box((0, 3.6, 2.16), (1.1, 1.7, 0.24), DARK, 0.05)
    m.box((0, 4.02, 2.27), (0.5, 0.3, 0.06), WINDOW, 0.025)
    m.tube((0.4, 3.35, 2.32), (0.4, 3.75, 2.32), 0.03, 0.03, STEEL, 10)
    for k in range(6):
        m.tube((-0.32, 0.55 + k * 0.38, 2.62 - k * 0.07), (0.32, 0.55 + k * 0.38, 2.62 - k * 0.07), 0.03, 0.03, STEEL, 8)
    for side in (-1, 1):
        m.tube((0.34 * side, 0.3, 2.66), (0.34 * side, 2.75, 2.22), 0.035, 0.035, STEEL, 8)
    m.box((0, 4.68, 2.2), (1.06, 0.14, 0.34), DARK, 0.04)
    m.box((0, 4.6, 2.24), (0.9, 0.07, 0.22), LAMP, 0.02)
    return m.build()


def rover():
    m = Model("Rover")
    for side in (-1, 1):
        for z in (-1.55, 0, 1.55):
            out = (side, 0, 0)
            at = lambda x: (x * side, 0.5, z)
            m.lathe([(0, 0), (0.4, 0), (0.455, 0.05), (0.47, 0.12), (0.47, 0.33), (0.455, 0.40), (0.4, 0.45), (0.3, 0.45), (0.28, 0.38), (0, 0.38)], TYRE, 32, at(1.05), out)
            # Chunky tread.
            for k in range(16):
                a = 2 * math.pi * k / 16
                for half, shift in ((0.12, 0), (0.33, math.pi / 16)):
                    y, w = math.cos(a + shift), math.sin(a + shift)
                    m.box(((1.05 + half) * side, 0.5 + y * 0.475, z + w * 0.475), (0.18, 0.055, 0.10), TYRE, 0.012, tilt=("X", math.degrees(a + shift)))
            m.lathe([(0, 0), (0.28, 0), (0.28, 0.03), (0.2, 0.07), (0.12, 0.10), (0.1, 0.15), (0, 0.16)], STEEL, 24, at(1.42), out)
            for k in range(5):
                a = 2 * math.pi * k / 5
                m.tube((1.45 * side, 0.5 + math.cos(a) * 0.2, z + math.sin(a) * 0.2), (1.5 * side, 0.5 + math.cos(a) * 0.2, z + math.sin(a) * 0.2), 0.03, 0.03, DARK, 6)
            m.tube((0.5 * side, 0.62, z), (1.1 * side, 0.5, z), 0.08, 0.08, STEEL, 12)
            m.tube((0.9 * side, 0.9, z + 0.14), (1.0 * side, 0.52, z + 0.14), 0.05, 0.05, COPPER, 10)
    m.box((0, 0.74, 0), (1.9, 0.32, 4.1), DARK, 0.07)
    m.box((0, 0.92, -1.0), (1.96, 0.08, 2.1), DARK, 0.02)
    m.box((0, 0.955, -1.0), (1.84, 0.03, 1.96), TYRE, 0.01)
    for side in (-1, 1):
        m.box((side, 1.12, -1.0), (0.1, 0.4, 2.1), HULL, 0.03)
        m.tube((side, 1.35, -2.0), (side, 1.35, 0), 0.035, 0.035, STEEL, 10)
        for z in (-1.75, -1.0, -0.25):
            m.box((1.06 * side, 1.12, z), (0.05, 0.42, 0.1), DARK, 0.015)
        # Mudguards.
        for z in (-1.55, 0, 1.55):
            m.box((1.24 * side, 1.07, z), (0.44, 0.05, 0.9), DARK, 0.02, (1, 0.8))
    m.box((0, 1.12, -2.05), (2.1, 0.4, 0.1), TRIM, 0.03)
    # Cab: a painted shell with separate panes.
    m.box((0, 1.4, 1.0), (1.9, 0.95, 1.6), HULL, 0.09, (0.8, 0.7))
    m.box((0, 1.5, 1.66), (1.42, 0.56, 0.06), WINDOW, 0.025, (0.9, 1), tilt=("X", -14.2))
    for side in (-1, 1):
        m.box((0.86 * side, 1.5, 1.0), (0.05, 0.5, 0.95), WINDOW, 0.02, (1, 0.84), tilt=("Z", 11.3 * side))
        m.box((0.7 * side, 0.85, 2.05), (0.46, 0.3, 0.14), DARK, 0.05)
        m.box((0.7 * side, 0.85, 2.12), (0.35, 0.2, 0.08), LAMP, 0.03)
        m.box((0.82 * side, 0.82, -2.08), (0.22, 0.12, 0.06), BEACON, 0.02)
    m.box((0, 0.62, 2.14), (1.7, 0.14, 0.14), STEEL, 0.045)
    m.box((0, 1.91, 0.95), (1.1, 0.09, 0.8), TRIM, 0.03)
    for x in (-0.3, 0, 0.3):
        m.box((x, 1.98, 1.28), (0.2, 0.1, 0.1), DARK, 0.025)
    m.lathe([(0.1, 0), (0.1, 0.05), (0.04, 0.1), (0, 0.1)], DARK, 12, (-0.7, 1.72, 0.4))
    m.tube((-0.7, 1.75, 0.4), (-0.7, 3.0, 0.3), 0.022, 0.012, STEEL, 8)
    m.ball((-0.7, 3.0, 0.3), (0.07, 0.07, 0.07), BEACON)
    return m.build()


def slot(n):
    """Models.GeneratorSlot without the height."""
    a = math.pi * 2 * n / 3 - math.pi / 2
    return math.cos(a) * 1.75, math.sin(a) * 1.75


def generator():
    m = Model("Generator")
    m.lathe([(0, 0.02), (1.3, 0.02), (1.3, 0.14), (1.16, 0.2), (1.1, 0.42), (1.0, 0.46), (0, 0.46)], DARK, 40)
    for k in range(12):
        a = math.pi * 2 * k / 12
        m.tube((math.cos(a) * 1.22, 0.1, math.sin(a) * 1.22), (math.cos(a) * 1.22, 0.2, math.sin(a) * 1.22), 0.045, 0.045, STEEL, 6)
    m.lathe([(0.9, 0.44), (0.86, 0.5), (0.76, 1.1), (0.72, 1.16)], HULL, 40)
    for h, r in ((0.58, 0.86), (0.7, 0.84), (0.82, 0.82)):
        m.ring((0, h, 0), (0, 1, 0), r, 0.028, STEEL, 40)
    m.lathe([(0, 1.14), (0.75, 1.14), (0.79, 1.17), (0.79, 1.27), (0.75, 1.3), (0, 1.3)], TRIM, 40)
    m.lathe([(0.3, 1.28), (0.3, 1.34), (0.2, 1.4), (0, 1.4)], STEEL, 24)
    for n in range(3):
        x, z = slot(n)
        mid = (x * 0.72, 0.38, z * 0.72)
        m.tube((x * 0.42, 0.62, z * 0.42), mid, 0.085, 0.085, TYRE, 14)
        m.ball(mid, (0.085, 0.085, 0.085), TYRE)
        m.tube(mid, (x * 0.92, 0.12, z * 0.92), 0.085, 0.085, TYRE, 14)
        m.ring((x * 0.45, 0.61, z * 0.45), (x, -0.45, z), 0.1, 0.035, COPPER, 16)
        m.lathe([(0, 0), (0.6, 0), (0.6, 0.05), (0.54, 0.1), (0, 0.1)], DARK, 28, (x, 0, z))
        m.ring((x, 0.09, z), (0, 1, 0), 0.5, 0.025, STEEL, 28)
    # A gauge on the side.
    m.turn = 180
    m.tube((0, 0.95, 0.74), (0, 0.95, 0.86), 0.16, 0.16, STEEL, 20)
    m.tube((0, 0.95, 0.85), (0, 0.95, 0.875), 0.125, 0.125, WINDOW, 20)
    return m.build()


def turbine():
    m = Model("Turbine")
    m.tube((0, 1.3, 0), (0, 1.82, 0), 0.09, 0.09, STEEL, 16)
    m.lathe([(0.15, 1.46), (0.17, 1.5), (0.17, 1.78), (0.1, 1.88), (0, 1.9)], DARK, 20)
    for i in range(6):
        m.turn = i * 60
        m.box((0.42, 1.65, 0), (0.56, 0.3, 0.035), STEEL, 0.012, tilt=("X", 24))
    return m.build()


def battery():
    """The charge bars of Models.BatteryBar sit on the front (+Z) and on the lid."""
    m = Model("Battery")
    m.box((0, 0.42, 0), (0.54, 0.76, 0.48), DARK, 0.035)
    m.box((0, 0.05, 0), (0.58, 0.07, 0.52), TYRE, 0.02)
    m.box((0, 0.84, 0), (0.6, 0.08, 0.54), TRIM, 0.022)
    m.box((0, 0.885, 0.12), (0.56, 0.02, 0.26), TYRE, 0.008)
    for side in (-1, 1):
        for z in (-0.15, 0, 0.15):
            m.box((0.275 * side, 0.43, z), (0.03, 0.58, 0.06), DARK, 0.01)
        m.box((0.235 * side, 0.43, 0.245), (0.03, 0.72, 0.03), STEEL, 0.008)
        m.tube((0.16 * side, 0.86, -0.14), (0.16 * side, 0.92, -0.14), 0.075, 0.07, TYRE, 16)
        m.tube((0.16 * side, 0.9, -0.14), (0.16 * side, 0.99, -0.14), 0.045, 0.04, COPPER, 16, 0.008)
    m.box((0, 0.5, -0.25), (0.34, 0.24, 0.03), HULL, 0.01)
    return m.build()


# ---- Pilot ----------------------------------------------------------------------------------------------
# Each part has its joint at the origin and hangs down from it. PilotRig.cs puts them together and moves them, so the
# lengths here (thigh 0.44, shin 0.40, ankle 0.14, upper arm 0.34, forearm 0.34) must match the ones there.

def pilot():
    m = Model("PilotHips")
    m.loft([(-0.12, 0.13, 0.12, 0), (-0.06, 0.21, 0.165, 0), (0.04, 0.235, 0.18, 0), (0.12, 0.225, 0.175, 0)], SUIT)
    m.loft([(0.055, 0.243, 0.188, 0), (0.065, 0.25, 0.195, 0), (0.115, 0.25, 0.195, 0), (0.125, 0.243, 0.188, 0)], DARK)
    m.box((0, 0.09, 0.195), (0.1, 0.07, 0.03), STEEL, 0.01)
    for side in (-1, 1):
        m.box((0.235 * side, 0.03, 0.04), (0.07, 0.13, 0.14), DARK, 0.02)
    m.build()

    m = Model("PilotTorso")
    m.loft([(0.0, 0.215, 0.165, 0), (0.07, 0.235, 0.18, 0), (0.1, 0.222, 0.172, 0), (0.14, 0.24, 0.185, 0), (0.17, 0.23, 0.178, 0),
            (0.28, 0.265, 0.2, 0), (0.45, 0.295, 0.21, 0), (0.58, 0.29, 0.195, 0), (0.66, 0.235, 0.17, 0), (0.71, 0.17, 0.15, 0)], SUIT, 32)
    m.lathe([(0.17, 0.66), (0.215, 0.68), (0.215, 0.72), (0.18, 0.745)], STEEL, 32)
    m.box((0, 0.41, 0.205), (0.27, 0.2, 0.07), DARK, 0.025)
    m.box((-0.05, 0.445, 0.245), (0.1, 0.06, 0.015), WINDOW, 0.005)
    m.box((0.07, 0.445, 0.245), (0.04, 0.04, 0.02), BEACON, 0.006)
    for x in (-0.08, -0.03, 0.02, 0.07):
        m.tube((x, 0.365, 0.235), (x, 0.365, 0.258), 0.014, 0.012, STEEL, 10)
    for side in (-1, 1):
        m.box((0.2 * side, 0.45, 0.155), (0.05, 0.36, 0.05), DARK, 0.012, tilt=("Z", 8 * side))
        m.box((0.25 * side, 0.655, -0.01), (0.12, 0.04, 0.17), TRIM, 0.015, tilt=("Z", -24 * side))
        m.hose([(0.1 * side, 0.39, 0.23), (0.2 * side, 0.30, 0.24), (0.29 * side, 0.27, 0.1), (0.29 * side, 0.27, -0.1), (0.2 * side, 0.3, -0.24)], 0.02, TYRE)
    # Life support.
    m.box((0, 0.38, -0.29), (0.46, 0.62, 0.22), TRIM, 0.05)
    m.box((0, 0.36, -0.405), (0.34, 0.42, 0.04), HULL, 0.015)
    m.box((0, 0.10, -0.29), (0.40, 0.08, 0.20), DARK, 0.02)
    for side in (-1, 1):
        m.lathe([(0, 0), (0.05, 0.01), (0.062, 0.04), (0.062, 0.42), (0.05, 0.46), (0.02, 0.47), (0.02, 0.5), (0, 0.5)], STEEL, 18, (0.255 * side, 0.13, -0.3))
    m.box((0, 0.70, -0.33), (0.2, 0.04, 0.1), DARK, 0.012)
    m.box((0.13, 0.63, -0.41), (0.05, 0.03, 0.03), BEACON, 0.008)
    m.build()

    m = Model("PilotHead")
    m.lathe([(0.17, -0.03), (0.19, 0.0), (0.18, 0.04)], DARK, 28)
    m.ball((0, 0.2, -0.01), (0.285, 0.295, 0.295), HULL)
    m.ball((0, 0.205, 0.075), (0.245, 0.205, 0.245), VISOR)
    m.box((0, 0.485, -0.03), (0.07, 0.03, 0.26), TRIM, 0.012)
    for side in (-1, 1):
        m.tube((0.26 * side, 0.2, -0.02), (0.315 * side, 0.2, -0.02), 0.085, 0.07, DARK, 20, 0.008)
        m.box((0.275 * side, 0.36, 0.06), (0.06, 0.06, 0.12), DARK, 0.015)
        m.box((0.275 * side, 0.36, 0.122), (0.045, 0.045, 0.012), LAMP, 0.005)
    m.build()

    m = Model("PilotUpperArm")
    m.ball((0, 0, 0), (0.115, 0.115, 0.115), SUIT)
    m.sleeve(-0.02, -0.33, 0.108, 0.084)
    m.lathe([(0.108, 0), (0.122, 0.01), (0.12, 0.05), (0.108, 0.06)], TRIM, 24, (0, -0.19, 0))
    m.build()

    m = Model("PilotForearm")
    m.ball((0, 0, 0), (0.09, 0.09, 0.09), SUIT)
    m.sleeve(-0.01, -0.24, 0.086, 0.068, folds=3)
    m.lathe([(0.066, 0), (0.08, 0.008), (0.08, 0.035), (0.066, 0.045)], STEEL, 22, (0, -0.265, 0))
    # A closed glove around whatever it holds; fingers run along X.
    m.box((0, -0.33, 0), (0.095, 0.12, 0.10), DARK, 0.032)
    for k in range(4):
        m.box((-0.036 + k * 0.024, -0.365, 0.035), (0.021, 0.055, 0.055), TYRE, 0.009)
    m.build()

    m = Model("PilotThigh")
    m.ball((0, 0, 0), (0.14, 0.13, 0.145), SUIT)
    m.sleeve(0.0, -0.43, 0.142, 0.108, folds=5, depth=0.008)
    m.build()

    m = Model("PilotShin")
    m.ball((0, 0, 0), (0.112, 0.112, 0.112), SUIT)
    m.sleeve(-0.01, -0.36, 0.110, 0.092)
    m.box((0, -0.01, 0.098), (0.13, 0.16, 0.05), DARK, 0.022)
    m.lathe([(0.1, 0), (0.114, 0.01), (0.114, 0.05), (0.1, 0.06)], TRIM, 24, (0, -0.33, 0))
    m.build()

    m = Model("PilotBoot")
    m.lathe([(0.09, -0.06), (0.108, -0.02), (0.108, 0.07), (0.095, 0.09)], DARK, 24)
    m.box((0, -0.055, 0.055), (0.19, 0.12, 0.34), DARK, 0.045, (0.85, 0.72))
    m.box((0, -0.118, 0.06), (0.215, 0.044, 0.39), TYRE, 0.014)
    for k in range(5):
        m.box((0, -0.134, -0.09 + k * 0.075), (0.205, 0.012, 0.035), TYRE, 0)
    m.build()

    # The handle runs along Y with its middle at the origin. The long point looks along +Z.
    m = Model("Pickaxe")
    m.loft([(-0.5, 0.021, 0.026, 0), (-0.47, 0.025, 0.031, 0), (-0.40, 0.018, 0.023, 0), (0.3, 0.017, 0.023, 0), (0.5, 0.021, 0.030, 0)], WOOD, 14)
    m.box((0, 0.455, 0), (0.062, 0.085, 0.095), DARK, 0.014)
    for sign, reach in ((1, 0.38), (-1, 0.27)):
        bend = [(0, 0.46 - 0.55 * z * z, sign * z) for z in np.linspace(0.02, reach, 6)]
        thick = np.linspace(0.030, 0.006 if sign > 0 else 0.020, 6)
        for a, b, r0, r1 in zip(bend, bend[1:], thick, thick[1:]):
            m.tube(a, b, r0, r1, STEEL, 8)
    m.build()


def export_models(path):
    art.clear()
    for build in (ship, rover, generator, turbine, battery, pilot):
        build()
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="OFF",
                             colors_type="LINEAR", add_leaf_bones=False, bake_anim=False)


# ---- Textures -------------------------------------------------------------------------------------------

def scratches(seed, count, longest, sideways=False):
    """Fine straight scratches that wrap around the tile."""
    rng = np.random.default_rng(seed)
    image = np.zeros((art.SIZE, art.SIZE))
    for _ in range(count):
        length = int(rng.uniform(0.1, 1) ** 2 * longest)
        angle = rng.normal(0, 0.12) if sideways else rng.uniform(0, math.pi)
        t = np.arange(length)
        x = (rng.uniform(0, art.SIZE) + t * math.cos(angle)).astype(int) % art.SIZE
        y = (rng.uniform(0, art.SIZE) + t * math.sin(angle)).astype(int) % art.SIZE
        image[y, x] = np.maximum(image[y, x], rng.uniform(0.3, 1) * np.sin(math.pi * (t + 0.5) / max(length, 1)))
    return np.clip(art.blur(image, 0.6) * 1.8, 0, 1)


def pack(height, value, roughness, mask, cavity=0.4):
    albedo, detail = art.surface_layer(height, np.dstack([value] * 3), roughness, cavity)
    albedo[..., 3] = np.clip(mask, 0, 1)
    return albedo, detail


def paint():
    n = art.SIZE
    y, x = np.mgrid[0:n, 0:n].astype(float) / n
    groove, rivets = np.zeros((n, n)), np.zeros((n, n))
    tone = np.zeros((n, n))
    rng = np.random.default_rng(3)
    rows = 3
    for row in range(rows):
        inside = (y * rows).astype(int) == row
        shift = row * 0.21
        column = (x + shift) % 1 * 2
        to_side = np.minimum(column % 1, 1 - column % 1) / 2
        to_edge = np.minimum(y * rows % 1, 1 - y * rows % 1) / rows
        groove = np.where(inside, np.maximum(np.exp(-(to_side * n / 2.2) ** 2), np.exp(-(to_edge * n / 2.2) ** 2)), groove)
        tone = np.where(inside, rng.uniform(-1, 1, 2)[np.minimum(column.astype(int), 1)], tone)
        along = (x * 24) % 1 - 0.5
        for edge in (0.022, 1 / rows - 0.022):
            spot = np.hypot(along / 24, (y * rows % 1) / rows - edge) * n
            rivets = np.where(inside, np.maximum(rivets, np.clip(1 - (spot / 5.0) ** 2, 0, 1)), rivets)
    marks = scratches(31, 260, 150)
    smudge = art.fbm(32, 1.6, 1, 60)
    chips = np.clip(art.fbm(33, 1.0, 12, 300) * 0.5 - 0.95, 0, 1) * 1.4
    height = art.fbm(34, 2.2, 1, 12) * 0.0012 - groove * 0.005 + rivets * 0.0035 - marks * 0.0005
    value = (1 + tone * 0.035 + smudge * 0.035) * (1 - groove * 0.5)
    return pack(height, value, 0.42 + smudge * 0.07 + groove * 0.25, np.maximum(marks * 0.7, chips))


def metal():
    white = np.random.default_rng(41).standard_normal((art.SIZE, art.SIZE))
    brushed = np.real(np.fft.ifft(np.fft.fft(white, axis=1) * np.exp(-np.abs(np.fft.fftfreq(art.SIZE)) * 60), axis=1))
    brushed /= brushed.std()
    marks, smudge = scratches(42, 420, 260, True), art.fbm(43, 1.5, 1, 80)
    value = 1 + brushed * 0.05 + smudge * 0.07 + marks * 0.12
    return pack(brushed * 0.00012 + art.fbm(44, 2.0, 1, 20) * 0.0015 - marks * 0.0004, value, 0.40 + smudge * 0.09 + brushed * 0.035, marks)


def rubber():
    grain = art.fbm(51, 0.7, 50, 400)
    smudge = art.fbm(52, 1.6, 1, 60)
    return pack(grain * 0.0007, 1 + grain * 0.06 + smudge * 0.12, 0.82 + smudge * 0.05, scratches(53, 200, 90) * 0.4)


def fabric():
    """Woven cloth with creases. Seams would show up in random places, so there are none."""
    n = art.SIZE
    y, x = np.mgrid[0:n, 0:n].astype(float) / n
    weave = np.sin(2 * math.pi * x * 200) * np.sin(2 * math.pi * y * 200)
    crease = 1 - np.abs(art.fbm(61, 1.5, 6, 40))
    crease = np.clip(crease, 0, 1) ** 2
    folds, smudge = art.fbm(62, 2.0, 5, 40), art.fbm(63, 1.5, 2, 60)
    height = folds * 0.0035 - crease * 0.0028 + weave * 0.00025
    return pack(height, 1 + smudge * 0.06 - crease * 0.07 + weave * 0.025, 0.72 + smudge * 0.05, np.zeros((n, n)))


def export_textures(out):
    art.TILE = TILE
    layers = [paint(), metal(), rubber(), fabric()]
    art.write_png(os.path.join(out, "MachineAlbedo.png"), np.concatenate([a for a, _ in reversed(layers)]))
    art.write_png(os.path.join(out, "MachineDetail.png"), np.concatenate([d for _, d in reversed(layers)]))


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:]
    out, parts = os.path.abspath(arguments[0]), arguments[1:] or ["textures", "models"]
    if "textures" in parts:
        export_textures(out)
    if "models" in parts:
        export_models(os.path.join(out, "Machines.fbx"))


if __name__ == "__main__":
    try:
        main()
    except BaseException:
        with open(os.path.join(tempfile.gettempdir(), "machine_assets_error.txt"), "w") as f:
            traceback.print_exc(file=f)
        traceback.print_exc()
        sys.exit(1)
