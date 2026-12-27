"""Pictures for H3Lib as the game has its own: ASTC 6x6 with all smaller sizes, in a .ktx, about a ninth of the memory of a PNG.

    python tools/ktx.py color|normal|orm <in.png> <out.ktx>

normal: a normal map with y up, as Blender and glTF have them; orm: red shade, green roughness, blue metal. H3Lib reads the results in a
model's .mtl (map_Kd, norm, and the same file for map_Pr and map_Pm) and with GameTexture. Needs Pillow and astc-encoder-py.
The compression is from CalebGuns' convert.py, by Caleb, with his OK.
"""
import struct
import sys

import astc_encoder as astc
from PIL import Image

START = b"\xabKTX 11\xbb\r\n\x1a\n"


def pack_normal(picture):
    x, y, _ = picture.convert("RGB").split()
    return Image.merge("RGBA", (y, y, y, x))   # what the game's shader reads


def ktx(picture, linear, quality=60):
    """The bytes of a .ktx, the bottom row first as Unity wants it."""
    now = picture.convert("RGBA")
    width, height = now.size
    context = astc.ASTCContext(astc.ASTCConfig(astc.ASTCProfile.LDR, 6, 6, 1, quality))
    swizzle = astc.ASTCSwizzle.from_str("RGBA")
    sizes = []
    while True:
        image = astc.ASTCImage(astc.ASTCType.U8, now.width, now.height, 1, now.transpose(Image.Transpose.FLIP_TOP_BOTTOM).tobytes())
        data = context.compress(image, swizzle)
        assert len(data) == -(-now.width // 6) * -(-now.height // 6) * 16
        sizes.append(struct.pack("<I", len(data)) + data)
        if now.size == (1, 1):
            break
        now = now.resize((max(1, now.width // 2), max(1, now.height // 2)), Image.Resampling.BOX)
    kind = 0x93B4 if linear else 0x93D4   # ASTC 6x6, the second for colours
    return START + struct.pack("<13I", 0x04030201, 0, 1, 0, kind, 0x1908, width, height, 0, 0, 1, len(sizes), 0) + b"".join(sizes)


def convert(kind, source, target):
    picture = Image.open(source)
    if kind == "normal":
        picture = pack_normal(picture)
    with open(target, "wb") as f:
        f.write(ktx(picture, kind != "color"))


if __name__ == "__main__":
    if len(sys.argv) != 4 or sys.argv[1] not in ("color", "normal", "orm"):
        sys.exit(__doc__)
    convert(*sys.argv[1:])
