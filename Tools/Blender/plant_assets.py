"""Builds the planet's plants with Blender, and the textures of their bark and leaves.

Run it from the project folder; it overwrites three files in Assets/Resources/Surface:

    blender --background --factory-startup --python Tools/Blender/plant_assets.py -- Assets/Resources/Surface

Add "textures" or "models" at the end to build only that part. The two can run at the same time.

Plants.fbx        Tree0-2 and Shrub0-2, standing on the origin. Every leaf is real geometry.
                  Vertex colour: R = 1 for leaves, 0 for bark, G = a random number per leaf, B = how far the wind moves it,
                  A = ambient occlusion. UV = position on the leaf, or metres around and along a branch.
PlantAlbedo.png   RGB = colour around mid grey (the game tints it), A = height
PlantDetail.png   RG = normal, B = ambient occlusion, A = roughness

Both images hold two layers from top to bottom: bark, leaf. Everything is seeded.
"""
import math
import os
import sys
import tempfile
import traceback

import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import surface_assets as art

UP = Vector((0, 0, 1))


class Plant:
    def __init__(self, name, seed):
        self.name, self.rng = name, np.random.default_rng(seed)
        self.verts, self.normals, self.colours, self.uvs, self.faces = [], [], [], [], []

    def vertex(self, p, normal, colour, uv):
        self.verts.append(Vector(p))
        self.normals.append(Vector(normal).normalized())
        self.colours.append(colour)
        self.uvs.append(uv)
        return len(self.verts) - 1

    def random_direction(self):
        return Vector(self.rng.standard_normal(3)).normalized()

    def branch(self, points, r0, r1, sides, sway0, sway1):
        """Bark around a line of points."""
        rings, along = [], 0.0
        side = (points[1] - points[0]).orthogonal().normalized()
        for i, p in enumerate(points):
            way = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
            side = (side - way * side.dot(way)).normalized()
            other = way.cross(side)
            t = i / (len(points) - 1)
            if i:
                along += (p - points[i - 1]).length
            r = r0 + (r1 - r0) * t
            ring = []
            for k in range(sides + 1):
                a = 2 * math.pi * k / sides
                out = side * math.cos(a) + other * math.sin(a)
                ring.append(self.vertex(p + out * r, out, (0, 0.5, sway0 + (sway1 - sway0) * t, 0.45 + 0.55 * min(1, max(0.0, p.z) / 0.5)), (k / sides, along)))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for k in range(sides):
                self.faces.append((a[k], a[k + 1], b[k + 1], b[k]))

    def wander(self, start, way, length, steps, wobble, lift):
        points, way = [start], way.normalized()
        for _ in range(steps):
            way = (way + self.random_direction() * wobble + UP * lift).normalized()
            points.append(points[-1] + way * (length / steps))
        return points, way

    def leaf(self, base, way, face, length, width, sway, shade, centre):
        """A folded, drooping leaf of eight triangles. Its normals lean away from the centre, which makes a crown look full."""
        way = way.normalized()
        face = (face - way * face.dot(way)).normalized()
        across = way.cross(face)
        number = self.rng.random()
        middle = base + way * (length * 0.45)
        out = (middle - centre).normalized() if centre else UP

        def put(t, side, lift, n):
            p = base + way * (length * t) + across * (width * side) + face * (length * lift) - UP * (length * 0.18 * t * t)
            return self.vertex(p, n * 0.5 + out * 0.8, (1, number, sway, shade), (0.5 + side, t))
        b, tip = put(0, 0, 0, face), put(1, 0, 0, face)
        rows = [[put(t, side * w, 0.05 if side else 0.05 - 0.12 * w, face + across * (side * 0.7)) for side in (-0.5, 0, 0.5)]
                for t, w in ((0.28, 0.95), (0.66, 0.78))]
        (l0, m0, r0), (l1, m1, r1) = rows
        self.faces += [(b, r0, m0), (b, m0, l0), (m0, r0, r1, m1), (l0, m0, m1, l1), (m1, r1, tip), (m1, tip, l1)]

    def spray(self, centre, radius, count, size, crown, crown_radius, sway):
        """Leaves around the end of a twig."""
        for _ in range(count):
            d = self.random_direction()
            d.z = d.z * 0.7 + 0.12
            base = centre + d * (radius * self.rng.random() ** 0.5)
            out = (base - crown).normalized()
            way = d * 0.7 + out * 0.6 + self.random_direction() * 0.45 - UP * 0.1
            length = size * self.rng.uniform(0.7, 1.25)
            deep = min(1.0, (base - crown).length / crown_radius)
            shade = max(0.22, 0.25 + 0.75 * deep ** 1.5) * (0.78 + 0.22 * min(1, max(0, out.z + 0.5)))
            self.leaf(base, way, UP + out * 0.5 + self.random_direction() * 0.5, length, length * self.rng.uniform(0.42, 0.56), sway, min(1, shade), crown)

    def blade(self, heading, length, width, rise, shade):
        """A long leaf that arches outwards from the middle of the plant."""
        out = Vector((math.cos(heading), math.sin(heading), 0))
        across, number, steps = Vector((-out.y, out.x, 0)), self.rng.random(), 6
        rows = []
        for i in range(steps + 1):
            t = i / steps
            p = out * (0.04 + length * t * (0.55 + 0.3 * t)) + UP * (rise * (1.9 * t - 1.35 * t * t))
            w = width * (math.sin(math.pi * min(1, 0.18 + t * 0.82)) ** 0.7) / 2
            n = (UP + out * (t - 0.4)).normalized()
            dark = shade * (0.35 + 0.65 * min(1, t * 1.8))
            rows.append([self.vertex(p + across * (w * s) + UP * (w * 0.45 * abs(s)), n - across * (0.5 * s), (1, number, t * t * 0.7, dark), (0.5 + 0.5 * s, t)) for s in (-1, 0, 1)])
        for a, b in zip(rows, rows[1:]):
            for k in range(2):
                self.faces.append((a[k], a[k + 1], b[k + 1], b[k]))

    def frond(self, heading, length, rise):
        """A fern: a stalk with pairs of leaflets."""
        out = Vector((math.cos(heading), math.sin(heading), 0))
        across = Vector((-out.y, out.x, 0))
        points = [out * (0.03 + length * t) + UP * (rise * (2.1 * t - 1.5 * t * t)) for t in np.linspace(0, 1, 7)]
        self.branch(points, 0.016, 0.004, 4, 0, 0.6)
        pairs = 13
        for i in range(pairs):
            t = 0.14 + 0.86 * i / (pairs - 1)
            at = out * (0.03 + length * t) + UP * (rise * (2.1 * t - 1.5 * t * t))
            size = length * 0.36 * math.sin(math.pi * (0.16 + 0.78 * t)) ** 0.8
            for s in (-1, 1):
                self.leaf(at, across * s + out * 0.55 + UP * 0.12, UP + out * 0.2, size, size * 0.34, t * 0.6, 0.45 + 0.55 * t, None)

    def build(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.verts, [], self.faces)
        mesh.shade_smooth()
        # One layer at a time: adding a layer can move the others in memory, and writing to an old reference corrupts them.
        corners = [loop.vertex_index for loop in mesh.loops]
        mesh.uv_layers.new(name="UV").data.foreach_set("uv", [x for i in corners for x in self.uvs[i]])
        mesh.color_attributes.new("Col", "FLOAT_COLOR", "CORNER").data.foreach_set("color", [x for i in corners for x in self.colours[i]])
        mesh.normals_split_custom_set_from_vertices(self.normals)
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        print(self.name, sum(len(f) - 2 for f in self.faces), "triangles")


def tree(name, seed, height, spread, limbs, twigs, leaves, size):
    """A leaning trunk that forks into limbs and twigs; the crown is wider than it is high."""
    p = Plant(name, seed)
    lean = Vector((p.rng.uniform(-0.2, 0.2), p.rng.uniform(-0.2, 0.2), 1))
    trunk, way = p.wander(Vector((0, 0, -0.25)), lean, height * 0.55 + 0.25, 7, 0.13, 0.05)
    p.branch(trunk, 0.17, 0.095, 10, 0, 0.12)
    for k in range(5):  # roots
        a = 2 * math.pi * (k + p.rng.uniform(-0.25, 0.25)) / 5
        out = Vector((math.cos(a), math.sin(a), 0))
        p.branch([UP * 0.28 + out * 0.07, UP * 0.10 + out * 0.2, UP * -0.08 + out * 0.42], 0.075, 0.03, 6, 0, 0)
    crown, ends = trunk[-1] + UP * (height * 0.16), []
    for i in range(limbs):
        a = 2 * math.pi * (i + p.rng.uniform(-0.2, 0.2)) / limbs
        start = trunk[-1 - i % 3]
        limb, lway = p.wander(start, Vector((math.cos(a), math.sin(a), 0.55)), spread * p.rng.uniform(0.55, 0.8), 4, 0.16, 0.08)
        p.branch(limb, 0.07, 0.035, 6, 0.1, 0.35)
        for k in range(twigs):
            side = (lway + p.random_direction() * 0.8 + UP * 0.35)
            twig, _ = p.wander(limb[-1 - k % 2], side, spread * p.rng.uniform(0.3, 0.48), 3, 0.2, 0.05)
            p.branch(twig, 0.032, 0.012, 4, 0.35, 0.6)
            ends.append(twig[-1])
    top, _ = p.wander(trunk[-1], way + UP * 0.5, height * 0.3, 3, 0.15, 0.1)
    p.branch(top, 0.08, 0.02, 6, 0.1, 0.5)
    ends += [top[-1], top[-2]]
    for end in ends:
        p.spray(end, spread * 0.30, leaves, size, crown, spread * 1.05, 0.7)
    p.build()


def bush(name, seed):
    p = Plant(name, seed)
    centre = Vector((0, 0, 0.12))
    for i in range(9):
        a = 2.4 * i
        out = Vector((math.cos(a), math.sin(a), 0.5 + 0.9 * (i % 3) / 2))
        stem, _ = p.wander(Vector((0, 0, -0.05)), out, 0.34 + 0.2 * p.rng.random(), 3, 0.2, 0.1)
        p.branch(stem, 0.026, 0.010, 5, 0, 0.4)
        p.spray(stem[-1], 0.20, 28, 0.16, centre, 0.62, 0.5)
    p.build()


def rosette(name, seed):
    p = Plant(name, seed)
    for i in range(30):
        t = i / 29
        p.blade(i * 2.39996, 0.82 - 0.42 * t + p.rng.uniform(-0.06, 0.06), 0.15 - 0.04 * t, 0.16 + 0.62 * t, 0.6 + 0.4 * t)
    p.build()


def fern(name, seed):
    p = Plant(name, seed)
    for i in range(13):
        p.frond(i * 2.39996, p.rng.uniform(0.6, 0.85), p.rng.uniform(0.4, 0.85))
    p.build()


def export_models(path):
    art.clear()
    tree("Tree0", 3, 3.3, 1.35, 6, 3, 40, 0.29)
    tree("Tree1", 8, 3.7, 1.15, 5, 3, 42, 0.27)
    tree("Tree2", 21, 2.8, 1.5, 7, 3, 38, 0.29)
    bush("Shrub0", 5)
    rosette("Shrub1", 6)
    fern("Shrub2", 7)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="OFF",
                             colors_type="LINEAR", add_leaf_bones=False, bake_anim=False)


# ---- Textures -------------------------------------------------------------------------------------------

def bark():
    n = art.SIZE
    art.TILE = 1.0
    # Noise stretched along the branch gives long ridges.
    white = np.fft.fft2(np.random.default_rng(71).standard_normal((n, n)))
    f = np.fft.fftfreq(n) * n
    stretched = np.sqrt((f[None, :]) ** 2 + (f[:, None] * 5) ** 2)
    ridges = np.real(np.fft.ifft2(white * np.where((stretched > 5) & (stretched < 200), np.maximum(stretched, 1) ** -1.3, 0)))
    ridges = np.clip(np.abs(ridges / ridges.std()), 0, 2) / 2
    fine = art.fbm(72, 1.1, 30, 400)
    return art.surface_layer(ridges * 0.016 + fine * 0.0006, np.dstack([0.72 + ridges * 0.55 + fine * 0.05] * 3), 0.85 - ridges * 0.12, 0.6)


def leaf():
    n = art.SIZE
    art.TILE = 0.25
    v, u = np.mgrid[0:n, 0:n].astype(float) / n
    side = np.abs(u - 0.5) * 2
    rib = np.exp(-(side / 0.045) ** 2)
    slant = (v - side * 0.28) * 9
    veins = np.exp(-((slant - np.round(slant)) / 0.07) ** 2) * np.clip(1 - side, 0, 1) ** 0.5
    web = np.clip(1 - np.abs(art.fbm(81, 1.2, 14, 90)) * 2.2, 0, 1)
    spots = art.fbm(82, 1.7, 2, 40)
    height = rib * 0.0022 + veins * 0.0010 + web * 0.00022 - side ** 2 * 0.002
    value = 1 + rib * 0.55 + veins * 0.28 + spots * 0.09 + web * 0.05 - side ** 4 * 0.25
    return art.surface_layer(height, np.dstack([value] * 3), 0.50 + spots * 0.05 + veins * 0.08, 0.3)


def export_textures(out):
    layers = [bark(), leaf()]
    art.write_png(os.path.join(out, "PlantAlbedo.png"), np.concatenate([a for a, _ in reversed(layers)]))
    art.write_png(os.path.join(out, "PlantDetail.png"), np.concatenate([d for _, d in reversed(layers)]))


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:]
    out, parts = os.path.abspath(arguments[0]), arguments[1:] or ["textures", "models"]
    if "textures" in parts:
        export_textures(out)
    if "models" in parts:
        export_models(os.path.join(out, "Plants.fbx"))


if __name__ == "__main__":
    try:
        main()
    except BaseException:
        with open(os.path.join(tempfile.gettempdir(), "plant_assets_error.txt"), "w") as f:
            traceback.print_exc(file=f)
        traceback.print_exc()
        sys.exit(1)
