"""Builds the planet surface's art with Blender: rock and cliff meshes, and tiling PBR textures.

Run it from the project folder; it overwrites the three files in Assets/Resources/Surface:

    blender --background --factory-startup --python Tools/Blender/surface_assets.py -- Assets/Resources/Surface

Add "textures" or "rocks" at the end to build only that part. The two can run at the same time.

Rocks.fbx           Boulder0-3, Pebble0-1 and Cliff0-3. Vertex alpha holds baked ambient occlusion.
SurfaceAlbedo.png   RGB = colour around mid grey (the game tints it), A = height
SurfaceDetail.png   RG = normal, B = ambient occlusion, A = roughness

Both images hold three square layers from top to bottom: dust, gravel, rock. Unity imports them as texture arrays
(see Assets/Editor/SurfaceImporter.cs). Everything is seeded, so the same script gives the same surface.
"""
import math
import os
import struct
import sys
import tempfile
import zlib

import bpy
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree

SIZE = 1024
TILE = 8.0  # metres covered by one texture tile; PlanetXSurface.cginc uses the same number


# ---- Tiling image maths ---------------------------------------------------------------------------------

def frequencies():
    f = np.fft.fftfreq(SIZE) * SIZE
    return np.sqrt(f[None, :] ** 2 + f[:, None] ** 2)


FREQ = frequencies()


def fbm(seed, slope, low=1.0, high=SIZE / 2):
    """Tiling fractal noise between two frequencies (cycles per tile), with mean 0 and deviation 1."""
    white = np.fft.fft2(np.random.default_rng(seed).standard_normal((SIZE, SIZE)))
    gain = np.where((FREQ >= low) & (FREQ <= high), np.maximum(FREQ, 1.0) ** -slope, 0.0)
    n = np.real(np.fft.ifft2(white * gain))
    return (n - n.mean()) / n.std()


def blur(image, pixels):
    return np.real(np.fft.ifft2(np.fft.fft2(image) * np.exp(-2.0 * (math.pi * FREQ / SIZE * pixels) ** 2)))


def unit(image):
    lo, hi = np.percentile(image, [0.2, 99.8])
    return np.clip((image - lo) / (hi - lo), 0, 1)


def cells(seed, count, warp):
    """Tiling Voronoi pattern: distance to the nearest edge in pixels, and a random number per cell."""
    rng = np.random.default_rng(seed)
    points = rng.random((count, 2)) * SIZE
    value = rng.random(count)
    y, x = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32)
    x, y = x + warp * fbm(seed + 1, 1.6, 2, 64), y + warp * fbm(seed + 2, 1.6, 2, 64)
    first, second = np.full((SIZE, SIZE), 1e9), np.full((SIZE, SIZE), 1e9)
    nearest = np.zeros((SIZE, SIZE), int)
    for i, (px, py) in enumerate(points):
        dx = np.abs((x - px + SIZE / 2) % SIZE - SIZE / 2)
        dy = np.abs((y - py + SIZE / 2) % SIZE - SIZE / 2)
        d = np.hypot(dx, dy)
        closer = d < first
        second = np.where(closer, first, np.minimum(second, d))
        nearest[closer] = i
        first = np.where(closer, d, first)
    return second - first, value[nearest]


def surface_layer(height, colour, roughness, cavity):
    """Packs one layer. Height is in metres."""
    metres = TILE / SIZE
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / (2 * metres)
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) / (2 * metres)
    length = np.sqrt(dx * dx + dy * dy + 1)
    occlusion = np.ones_like(height)
    for radius in (4, 12, 36):
        occlusion -= np.clip((blur(height, radius) - height) / (radius * metres) * cavity, 0, 0.45)
    colour = colour * (0.5 / colour.mean())
    albedo = np.dstack([np.clip(colour, 0, 1) ** (1 / 2.2), unit(height)])
    detail = np.dstack([-dx / length * 0.5 + 0.5, -dy / length * 0.5 + 0.5, np.clip(occlusion, 0.15, 1), np.clip(roughness, 0.05, 1)])
    return albedo, detail


def write_png(path, image):
    """Rows arrive bottom first, as everywhere in this file. PNG wants them top first."""
    data = (np.clip(image[::-1], 0, 1) * 255 + 0.5).astype(np.uint8)
    h, w, _ = data.shape
    # The "up" filter compresses smooth images far better than none.
    filtered = data.copy()
    filtered[1:] = data[1:] - data[:-1]
    rows = np.concatenate([np.full((h, 1), 2, np.uint8), filtered.reshape(h, w * 4)], 1).tobytes()

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


# ---- Modelling ------------------------------------------------------------------------------------------

def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def chisel(points, seed, cuts, depth_low, depth_high):
    """Cuts flat faces into a cloud of points, as if the rock had split along them."""
    rng = np.random.default_rng(seed)
    for _ in range(cuts):
        n = rng.standard_normal(3)
        n /= np.linalg.norm(n)
        reach = points @ n
        over = reach - reach.max() * rng.uniform(depth_low, depth_high)
        points = points - np.outer(np.clip(over, 0, None) * 0.94, n)
    return points


def roughen(points, seed, amount, scale):
    offset = Vector((seed * 7.3, seed * 3.1, seed * 5.7))
    out = points.copy()
    for i, p in enumerate(points):
        v = Vector(p)
        bump = noise.fractal(v * scale + offset, 0.9, 2.1, 5)
        out[i] += np.array(v.normalized()) * bump * amount
    return out


def finish(obj, faces):
    """Reduces the sculpted shape to game resolution and bakes ambient occlusion into vertex alpha."""
    bpy.context.view_layer.objects.active = obj
    decimate = obj.modifiers.new("Reduce", "DECIMATE")
    decimate.ratio = min(1.0, faces / len(obj.data.polygons))
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    mesh = obj.data
    mesh.shade_smooth()
    mesh.set_sharp_from_angle(angle=math.radians(38))  # split faces keep crisp edges

    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], [p.vertices for p in mesh.polygons])
    rng = np.random.default_rng(5)
    rays = [Vector(r).normalized() for r in rng.standard_normal((48, 3))]
    colours = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    shade = []
    for v in mesh.vertices:
        open_sky = total = 0.0
        for r in rays:
            facing = r.dot(v.normal)
            if facing <= 0.05:
                continue
            total += facing
            if tree.ray_cast(v.co + v.normal * 0.01, r, 1.2)[0] is None:
                open_sky += facing
        # The underside touches the ground, where little light gets in.
        ground = min(1.0, max(0.0, (v.co.z + 0.55) / 0.7))
        shade.append(max(0.25, open_sky / max(total, 1e-5)) * (0.55 + 0.45 * ground))
    for loop in mesh.loops:
        colours.data[loop.index].color = (1, 1, 1, shade[loop.vertex_index])
    return obj


def sculpt(name, points_of, faces, detail=5):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=detail, radius=1)
    obj = bpy.context.object
    obj.name = obj.data.name = name
    points = points_of(np.array([v.co[:] for v in obj.data.vertices]))
    obj.data.vertices.foreach_set("co", points.ravel())
    obj.data.update()
    return finish(obj, faces) if faces else obj


def boulder(seed, squash, rough=0.06):
    def shape(p):
        p = chisel(p * np.array([1.0, 0.86, squash]), seed, 18, 0.56, 0.86)
        p = roughen(p, seed, rough, 1.9)
        return p / np.abs(p[:, :2]).max()
    return shape


def cliff(seed):
    """A block of layered rock, about 1 x 1 x 1. Its weathered face looks along -Y, which is +Z in Unity."""
    def shape(p):
        # Push the sphere outwards into a rounded box.
        p = p / (np.abs(p) ** 9).sum(1, keepdims=True) ** (1 / 9)
        p = chisel(p, seed, 14, 0.60, 0.88)
        p = p / np.abs(p).max(0)
        rng = np.random.default_rng(seed + 50)
        edges = np.sort(rng.uniform(-0.95, 0.95, 7))
        out = p.copy()
        for i, (x, y, z) in enumerate(p):
            wobble = 0.10 * noise.noise(Vector((x * 1.3, y * 1.3, seed * 2.0)))
            layer = int(np.searchsorted(edges, z + wobble))
            # Hard layers stick out, soft ones are worn back, and cracks split them sideways.
            ledge = (noise.noise(Vector((layer * 5.1, seed * 1.7, x * 0.7))) * 0.42)
            crack = max(0.0, 0.10 - abs(noise.noise(Vector((x * 2.2, layer * 3.3, seed * 4.0))))) * 1.6
            grow = 1 + ledge - crack
            out[i, 0] *= 1 + (grow - 1) * 0.35
            out[i, 1] *= grow
        out = roughen(out, seed, 0.045, 2.6)
        return out * 0.5
    return shape


def export_rocks(path):
    clear()
    for i, squash in enumerate((0.82, 0.68, 0.95, 0.60)):
        sculpt(f"Boulder{i}", boulder(11 + i * 9, squash), 420)
    for i, squash in enumerate((0.7, 0.55)):
        sculpt(f"Pebble{i}", boulder(61 + i * 5, squash, 0.05), 64, 3)
    for i in range(4):
        sculpt(f"Cliff{i}", cliff(101 + i * 13), 760)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", bake_space_transform=True, mesh_smooth_type="OFF",
                             colors_type="LINEAR", add_leaf_bones=False, bake_anim=False)


# ---- Stones modelled in Blender, seen from straight above -----------------------------------------------

def stone_map(seed, sizes, sink):
    """Scatters modelled stones over one tile and renders their height, a random value per stone, and a stone mask."""
    clear()
    scene = bpy.context.scene
    material = bpy.data.materials.new("Height")
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    nodes.clear()
    geometry, info = nodes.new("ShaderNodeNewGeometry"), nodes.new("ShaderNodeObjectInfo")
    split, join = nodes.new("ShaderNodeSeparateXYZ"), nodes.new("ShaderNodeCombineXYZ")
    glow, output = nodes.new("ShaderNodeEmission"), nodes.new("ShaderNodeOutputMaterial")
    links.new(geometry.outputs["Position"], split.inputs[0])
    links.new(split.outputs["Z"], join.inputs["X"])
    links.new(info.outputs["Color"], join.inputs["Y"])
    join.inputs["Z"].default_value = 1
    links.new(join.outputs[0], glow.inputs["Color"])
    links.new(glow.outputs[0], output.inputs["Surface"])

    shapes = []
    for i in range(5):
        shape = sculpt(f"Stone{i}", boulder(seed + i, 0.72, 0.05), None, 3)
        shape.data.materials.append(material)
        shape.data.shade_smooth()
        shape.hide_render = True  # only the scattered copies are wanted
        shapes.append(shape.data)

    rng = np.random.default_rng(seed)
    for count, low, high in sizes:
        for _ in range(count):
            x, y = rng.random(2) * TILE
            radius, turn, tone = rng.uniform(low, high), rng.random() * 6.28, rng.random()
            mesh = shapes[rng.integers(len(shapes))]
            # Stones that cross the border are repeated on the other side, so the tile has no seam.
            for ox in (-TILE, 0, TILE):
                for oy in (-TILE, 0, TILE):
                    px, py = x + ox, y + oy
                    if not (-radius < px < TILE + radius and -radius < py < TILE + radius):
                        continue
                    o = bpy.data.objects.new("Stone", mesh)
                    o.location, o.scale, o.rotation_euler = (px, py, radius * (0.72 - sink)), (radius,) * 3, (0, 0, turn)
                    o.color = (tone, tone, tone, 1)
                    scene.collection.objects.link(o)

    camera = bpy.data.objects.new("Above", bpy.data.cameras.new("Above"))
    camera.data.type, camera.data.ortho_scale = "ORTHO", TILE
    camera.location = (TILE / 2, TILE / 2, 10)
    scene.collection.objects.link(camera)
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 8
    scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 0
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = SIZE
    scene.render.image_settings.file_format = "OPEN_EXR"
    scene.render.image_settings.color_depth = "32"
    path = os.path.join(tempfile.mkdtemp(), "stones.exr")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    image = bpy.data.images.load(path)
    image.colorspace_settings.name = "Non-Color"
    pixels = np.empty(SIZE * SIZE * 4, np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(SIZE, SIZE, 4).astype(float)
    mask = np.clip(pixels[..., 3], 0, 1)
    return np.maximum(pixels[..., 0], 0), pixels[..., 1], mask


def dust():
    stones, tone, mask = stone_map(300, [(700, 0.012, 0.03), (190, 0.03, 0.06), (26, 0.06, 0.11)], 0.35)
    drift = fbm(1, 1.9, 1, 40) * 0.035 + fbm(2, 1.1, 24, 400) * 0.0035
    height = drift + stones
    # Dust gathers against the stones.
    height = np.maximum(height, blur(height, 5) * 0.55 + height * 0.45)
    grain = 1 + fbm(3, 0.35, 60, 512) * 0.07 + fbm(4, 1.7, 1, 24) * 0.10
    stone = 0.75 + 0.7 * tone
    value = grain * (1 - mask) + grain * stone * mask
    warm = fbm(5, 1.8, 1, 20) * 0.035
    colour = np.dstack([value * (1 + warm), value, value * (1 - warm)])
    return surface_layer(height, colour, 0.90 - 0.14 * mask + fbm(6, 1.2, 4, 200) * 0.03, 0.55)


def gravel():
    stones, tone, mask = stone_map(400, [(5200, 0.025, 0.05), (1500, 0.05, 0.085), (160, 0.085, 0.14)], 0.25)
    height = stones + fbm(11, 1.4, 4, 300) * 0.006
    grain = 1 + fbm(12, 0.4, 60, 512) * 0.06
    value = grain * (0.55 * (1 - mask) + (0.62 + 0.8 * tone) * mask)
    warm = (tone - 0.5) * 0.10 * mask
    colour = np.dstack([value * (1 + warm), value, value * (1 - warm)])
    return surface_layer(height, colour, 0.80 - 0.12 * tone * mask, 0.5)


def rock():
    edge, value = cells(21, 46, 26)
    fine_edge, fine_value = cells(22, 260, 12)
    cracks = np.exp(-edge / 5.0) * 0.085 + np.exp(-fine_edge / 2.5) * 0.022
    # Layers of uneven thickness, bent a little. One column of tiling noise decides how hard each layer is.
    column = fbm(29, 1.0, 2, 26)[:, 0]
    rows = (np.arange(SIZE)[:, None] + fbm(23, 1.9, 1, 16) * 22).astype(int) % SIZE
    bands = blur(np.tanh(column[rows] / column.std() * 2.2), 2)
    strata = bands * 0.035
    body = fbm(24, 1.75, 1, 300)
    height = body * 0.06 + value * 0.10 + fine_value * 0.022 + strata - cracks + fbm(25, 1.0, 40, 500) * 0.004
    grain = 1 + fbm(26, 0.5, 40, 512) * 0.09 + body * 0.07 + bands * 0.07 + (value - 0.5) * 0.22 + (fine_value - 0.5) * 0.10
    tone = grain * (1 - np.clip(cracks * 6, 0, 0.55))
    warm = fbm(27, 1.8, 1, 20) * 0.04 + bands * 0.02
    colour = np.dstack([tone * (1 + warm), tone, tone * (1 - warm)])
    return surface_layer(height, colour, 0.72 + fbm(28, 1.3, 3, 200) * 0.06, 0.5)


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:]
    out, parts = os.path.abspath(arguments[0]), arguments[1:] or ["textures", "rocks"]
    os.makedirs(out, exist_ok=True)
    if "textures" in parts:
        layers = [dust(), gravel(), rock()]
        # Rows are bottom first and the first layer belongs at the top.
        write_png(os.path.join(out, "SurfaceAlbedo.png"), np.concatenate([a for a, _ in reversed(layers)]))
        write_png(os.path.join(out, "SurfaceDetail.png"), np.concatenate([d for _, d in reversed(layers)]))
    if "rocks" in parts:
        export_rocks(os.path.join(out, "Rocks.fbx"))


if __name__ == "__main__":
    # Blender exits with 0 even when a script fails, so say it loudly.
    try:
        main()
    except BaseException:
        import traceback
        with open(os.path.join(tempfile.gettempdir(), "surface_assets_error.txt"), "w") as f:
            traceback.print_exc(file=f)
        traceback.print_exc()
        sys.exit(1)
