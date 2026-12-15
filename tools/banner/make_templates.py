"""Builds RpgPug's moving HOME Menu banner templates (src/RpgPug.Core/Build/Banners/*.cgfx + .json).

A template is a CGFX scene: a thin card the size of the old flat banner (256 x 128 on screen), the
banner picture on its front and back, and a looping skeletal animation that moves the card. At build
time RpgPug only swaps the picture inside the template (see BannerTemplate.cs); this script is run
by hand when the model or a motion changes.

Needs pycgfx (MIT, https://github.com/skyfloogle/pycgfx) and its dependencies gltflib + pillow:
    python make_templates.py <path to pycgfx checkout>

Notes on the choices, all aimed at what is known to work on real hardware:
* One rigid bone moves the card; nothing is skinned (soft-skinned banners were reported to freeze the
  HOME Menu on hardware).
* The picture is unlit: texture straight to the screen, so colours match the PNG exactly. pycgfx's
  lighting setup stays in place; only the texture combiners stop using its result.
* The picture is stored as RGB8 (pycgfx defaults to RGBA4, which bands badly on photos).
* Rotations are written as Euler curves here, because pycgfx's glTF path goes through asin() and
  cannot turn a card past 90 degrees.
"""
import json
import math
import os
import struct
import sys
import zlib

# HOME Menu banner camera (pycgfx's banner-camera.gltf): at (0, 1, 44.786), 30 degree vertical field of
# view, 400 x 240. One unit at z = 0 is 10 pixels.
CAM_Y, CAM_Z = 1.0, 44.786
TEX_W, TEX_H = 256, 128
THICK = 0.5          # card thickness: 5 pixels
FPS = 60


def motion_sway():
    """Floats in a slow ellipse: yaw +-15 degrees, pitch +-5, bobbing 2 pixels. 4 s loop."""
    n = 240
    keys = []
    for f in range(0, n + 1, 4):
        a = 2 * math.pi * f / n
        keys.append((f, math.radians(5) * math.cos(a), math.radians(15) * math.sin(a), 0.2 * math.sin(2 * a)))
    return n, keys


def motion_spin():
    """Holds still for 3 s, then turns once around in 1.5 s (eased). 4.5 s loop."""
    hold, spin = 180, 90
    keys = [(0, 0.0, 0.0, 0.0), (hold, 0.0, 0.0, 0.0)]
    for f in range(2, spin + 1, 2):
        t = f / spin
        e = t * t * (3 - 2 * t)                      # smoothstep
        keys.append((hold + f, 0.0, 2 * math.pi * e, 0.0))
    return hold + spin, keys


MOTIONS = {"sway": motion_sway, "spin": motion_spin}


def marker_image(Image):
    """A deterministic noise picture, so the texture bytes can be found in the CGFX afterwards."""
    data = bytearray()
    x = 0x12345678
    for _ in range(TEX_W * TEX_H):
        x = (x * 1103515245 + 12345) & 0x7FFFFFFF
        data += bytes(((x >> 7) & 0xFF, (x >> 15) & 0xFF, (x >> 23) & 0xFF))
    return Image.frombytes("RGB", (TEX_W, TEX_H), bytes(data))


def card_gltf(png_bytes):
    """glTF for the card: front + back faces with the picture, four edges in a flat dark colour."""
    # The front sits THICK/2 nearer the camera than z = 0, so shrink it to cover exactly 256 x 128 pixels.
    k = (CAM_Z - THICK / 2) / CAM_Z
    w, h, d = 12.8 * k, 6.4 * k, THICK / 2

    def quad(p0, p1, p2, p3, normal, uvs):
        return [p0, p1, p2, p3], [normal] * 4, uvs

    front = quad((-w, h, d), (-w, -h, d), (w, -h, d), (w, h, d), (0, 0, 1),
                 [(0, 0), (0, 1), (1, 1), (1, 0)])
    # Seen from behind, left and right swap; flip U so the picture reads the right way round.
    back = quad((w, h, -d), (w, -h, -d), (-w, -h, -d), (-w, h, -d), (0, 0, -1),
                [(0, 0), (0, 1), (1, 1), (1, 0)])
    edges = [
        quad((-w, h, -d), (-w, h, d), (w, h, d), (w, h, -d), (0, 1, 0), [(0, 0)] * 4),      # top
        quad((-w, -h, d), (-w, -h, -d), (w, -h, -d), (w, -h, d), (0, -1, 0), [(0, 0)] * 4),  # bottom
        quad((-w, h, -d), (-w, -h, -d), (-w, -h, d), (-w, h, d), (-1, 0, 0), [(0, 0)] * 4),  # left
        quad((w, h, d), (w, -h, d), (w, -h, -d), (w, h, -d), (1, 0, 0), [(0, 0)] * 4),       # right
    ]

    buf = bytearray()
    views, accessors = [], []

    def add(data, target=None):
        while len(buf) % 4:
            buf.append(0)
        views.append({"buffer": 0, "byteOffset": len(buf), "byteLength": len(data), **({"target": target} if target else {})})
        buf.extend(data)
        return len(views) - 1

    def accessor(values, kind, comp=5126):
        flat = [c for v in values for c in (v if isinstance(v, tuple) else (v,))]
        fmt = {5126: "f", 5123: "H"}[comp]
        view = add(struct.pack("<%d%s" % (len(flat), fmt), *flat), 34963 if comp == 5123 else 34962)
        acc = {"bufferView": view, "componentType": comp, "count": len(values), "type": kind}
        if kind == "VEC3" and comp == 5126:
            acc["min"] = [min(v[i] for v in values) for i in range(3)]
            acc["max"] = [max(v[i] for v in values) for i in range(3)]
        accessors.append(acc)
        return len(accessors) - 1

    def primitive(quads, material):
        pos, nrm, uv, idx = [], [], [], []
        for p, n, t in quads:
            b = len(pos)
            pos += p
            nrm += n
            uv += t
            idx += [b, b + 1, b + 2, b, b + 2, b + 3]
        return {"attributes": {"POSITION": accessor(pos, "VEC3"), "NORMAL": accessor(nrm, "VEC3"),
                               "TEXCOORD_0": accessor(uv, "VEC2")},
                "indices": accessor(idx, "SCALAR", 5123), "material": material}

    picture = primitive([front, back], 0)
    rim = primitive(edges, 1)
    image_view = add(png_bytes)

    return {
        "asset": {"version": "2.0"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"name": "Card", "mesh": 0, "translation": [0, CAM_Y, 0]}],
        "meshes": [{"name": "Card", "primitives": [picture, rim]}],
        "materials": [
            {"name": "Picture", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}},
            {"name": "Rim", "pbrMetallicRoughness": {"baseColorFactor": [0.17, 0.19, 0.23, 1]}},
        ],
        "textures": [{"source": 0, "sampler": 0}],
        "samplers": [{"magFilter": 9729, "minFilter": 9729, "wrapS": 33071, "wrapT": 33071}],
        "images": [{"bufferView": image_view, "mimeType": "image/png"}],
        "buffers": [{"byteLength": len(buf)}],
        "bufferViews": views,
        "accessors": accessors,
    }, bytes(buf)


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    sys.path.insert(0, sys.argv[1])
    import io
    import gltflib
    from PIL import Image
    import main as pycgfx
    from cgfx import swizzler
    from cgfx.txob import TextureFormat
    from cgfx.canm import (CANM, CANMBoneTransform, FloatAnimationCurve, FloatSegment, StepLinear64Key,
                           InterpolationType, QuantizationType)

    # Every texture as RGB8 instead of pycgfx's RGBA4.
    to_txob = swizzler.to_txob
    swizzler.to_txob = lambda im, format=TextureFormat.RGB8, mipmaps=1: to_txob(im, TextureFormat.RGB8, mipmaps)

    out_dir = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "RpgPug.Core", "Build", "Banners")
    os.makedirs(out_dir, exist_ok=True)

    marker = marker_image(Image)
    png = io.BytesIO()
    marker.save(png, "PNG")
    swizzled = swizzler.swizzle(marker.convert("RGBA").transpose(Image.Transpose.FLIP_TOP_BOTTOM), TextureFormat.RGB8)

    for name, motion in MOTIONS.items():
        model, binary = card_gltf(png.getvalue())
        gltf = gltflib.GLTF(model=gltflib.GLTFModel.from_dict(model),
                            resources=[gltflib.GLBResource(binary)])
        cgfx = pycgfx.convert_gltf(gltf)

        # Unlit: the picture goes straight to the screen; the rim is a flat constant colour.
        cmdl = cgfx.data.models["COMMON"]
        for mname in cmdl.materials:
            mtob = cmdl.materials[mname]
            tc = mtob.fragment_shader.texture_combiners
            if mname == "Picture":
                tc[0].src_rgb, tc[0].src_alpha = 0x003, 0x003     # texture 0
            else:
                mtob.material_color.constant[1] = mtob.material_color.diffuse
                tc[0].constant = 1                              # ConstantColorSource.Constant1
                tc[0].src_rgb, tc[0].src_alpha = 0x00E, 0x00E   # constant colour
            tc[0].combine_rgb = tc[0].combine_alpha = 0         # replace
            for i in (1, 2):
                tc[i].src_rgb, tc[i].combine_rgb = 0xFFF, 0     # pass the previous stage on

        frames, keys = motion()
        canm = CANM()
        canm.name = "COMMON"
        canm.target_animation_group_name = "SkeletalAnimation"
        canm.frame_size = frames
        cgfx.data.skeletal_animations.add(canm.name, canm)
        bone = CANMBoneTransform()
        bone.bone_path = "Card"
        canm.member_animations_data.add(bone.bone_path, bone)

        def curve(values):
            c = FloatAnimationCurve()
            seg = FloatSegment()
            c.segments.append(seg)
            c.start_frame = seg.start_frame = 0
            c.end_frame = seg.end_frame = frames
            seg.interpolation = InterpolationType.Linear
            seg.quantization = QuantizationType.StepLinear64
            seg.keys = [StepLinear64Key(f, v) for f, v in values]
            return c

        bone.rot_x = curve([(f, rx) for f, rx, ry, y in keys])
        bone.rot_y = curve([(f, ry) for f, rx, ry, y in keys])
        bone.pos_y = curve([(f, CAM_Y + y) for f, rx, ry, y in keys])

        data = pycgfx.write(cgfx)
        offset = data.find(swizzled)
        if offset < 0 or data.find(swizzled, offset + 1) >= 0:
            sys.exit(f"{name}: picture bytes not found exactly once")
        with open(os.path.join(out_dir, name + ".cgfx"), "wb") as f:
            f.write(data)
        meta = {
            "texture": {"offset": offset, "width": TEX_W, "height": TEX_H, "format": "RGB8",
                        "markerCrc32": zlib.crc32(swizzled)},
            "camera": {"y": CAM_Y, "z": CAM_Z, "verticalFov": 30},
            "card": {"width": 25.6, "height": 12.8, "thickness": THICK},
            "frames": frames,
            "fps": FPS,
            # (frame, pitch, yaw, rise) in radians / units, linearly interpolated: the preview replays these.
            "keys": [[f, round(rx, 6), round(ry, 6), round(y, 6)] for f, rx, ry, y in keys],
        }
        with open(os.path.join(out_dir, name + ".json"), "w") as f:
            json.dump(meta, f, indent=1)
        print(f"{name}: {len(data)} bytes, picture at 0x{offset:X}, {frames} frames")


if __name__ == "__main__":
    main()
