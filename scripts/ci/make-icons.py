#!/usr/bin/env python3
"""Generates the notification-area icons from the brand artwork in artwork/Branding.

    python3 scripts/ci/make-icons.py            # needs rsvg-convert on PATH (librsvg); takes about a minute

Writes src/TimeTug.App/Assets/Tray/tray-{light,dark,color,attention}.ico. Each file holds the puppy at 16, 20, 24 and 32 px,
the notification area's icon sizes at 100, 125, 150 and 200 percent display scaling, so Windows picks the entry that matches
without resampling.

  light      quiet puppy for a light taskbar (dark ink)        from timetug-menubar-puppy-light.svg
  dark       quiet puppy for a dark taskbar (light ink)        from timetug-menubar-puppy-dark.svg
  color      full-colour puppy, a meeting is near              from timetug-menubar-color-master.png
  attention  the colour puppy with a badge, the person is needed

The Mac menu-bar icons use the same artwork. The output is committed; run this only when the artwork changes. The icons are
brand artwork, covered by artwork/LICENSE.md.
"""
import math
import shutil
import struct
import subprocess
import sys
import zlib
from operator import mul
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BRANDING = ROOT / "artwork" / "Branding"
OUT = ROOT / "src" / "TimeTug.App" / "Assets" / "Tray"
SIZES = (16, 20, 24, 32)
MASTER = 1024  # every variant is drawn this large and reduced once, so all sizes come from the same picture
BADGE = (229, 72, 77, 255)
BADGE_RING = (255, 255, 255, 255)
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"

# An image here is a square of RGBA bytes; its side follows from its length.


def side_of(pixels: bytearray) -> int:
    return math.isqrt(len(pixels) // 4)


def decode_png(data: bytes) -> bytearray:
    width, height, depth, colour, _, _, interlace = struct.unpack(">IIBBBBB", data[16:29])
    if data[:8] != PNG_SIGNATURE or (depth, colour, interlace) != (8, 6, 0) or width != height:
        sys.exit("expected a square, non-interlaced 8-bit RGBA PNG")
    compressed, position = b"", 8
    while position < len(data):
        length = struct.unpack(">I", data[position : position + 4])[0]
        if data[position + 4 : position + 8] == b"IDAT":
            compressed += data[position + 8 : position + 8 + length]
        position += 12 + length
    raw, stride = zlib.decompress(compressed), width * 4
    pixels, above = bytearray(), bytearray(stride)
    for y in range(height):
        start = y * (stride + 1)
        kind, row = raw[start], bytearray(raw[start + 1 : start + 1 + stride])
        for i in range(stride):  # undo the row's PNG filter
            left = row[i - 4] if i >= 4 else 0
            up = above[i]
            corner = above[i - 4] if i >= 4 else 0
            if kind == 1:
                row[i] = (row[i] + left) & 255
            elif kind == 2:
                row[i] = (row[i] + up) & 255
            elif kind == 3:
                row[i] = (row[i] + (left + up) // 2) & 255
            elif kind == 4:  # Paeth: whichever neighbour is closest to left + up - corner
                guess = left + up - corner
                row[i] = (row[i] + min((left, up, corner), key=lambda n: abs(guess - n))) & 255
        pixels += row
        above = row
    return pixels


def encode_png(pixels: bytearray) -> bytes:
    side = side_of(pixels)
    rows = b"".join(b"\0" + pixels[y * side * 4 : (y + 1) * side * 4] for y in range(side))

    def chunk(kind: bytes, body: bytes) -> bytes:
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))

    header = struct.pack(">IIBBBBB", side, side, 8, 6, 0, 0, 0)
    return PNG_SIGNATURE + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")


def lanczos(x: float) -> float:
    if x == 0:
        return 1.0
    if abs(x) >= 3:
        return 0.0
    angle = math.pi * x
    return 3 * math.sin(angle) * math.sin(angle / 3) / (angle * angle)


def weights(source: int, target: int) -> list:
    """For each target pixel: the first and last source pixel that feed it, and how much each one counts."""
    scale = source / target
    stretch = max(scale, 1.0)
    result = []
    for i in range(target):
        centre = (i + 0.5) * scale
        first = max(0, int(centre - 3 * stretch + 0.5))
        last = min(source, int(centre + 3 * stretch + 0.5))
        raw = [lanczos((x + 0.5 - centre) / stretch) for x in range(first, last)]
        total = sum(raw)
        result.append((first, last, [w / total for w in raw]))
    return result


def clamp(value: float) -> int:
    return 0 if value < 0 else 255 if value > 255 else int(value + 0.5)


def resize(pixels: bytearray, size: int) -> bytearray:
    """Lanczos resampling, rows then columns, with the colours premultiplied so clear pixels do not bleed into the edges."""
    side = side_of(pixels)
    table = weights(side, size)
    alpha = pixels[3::4]
    planes = [bytes((c * a + 127) // 255 for c, a in zip(pixels[channel::4], alpha)) for channel in range(3)] + [alpha]
    resized = []
    for plane in planes:
        rows = bytearray()
        for y in range(side):
            row = plane[y * side : (y + 1) * side]
            rows += bytes(clamp(sum(map(mul, row[first:last], w))) for first, last, w in table)
        out = bytearray(size * size)
        for x in range(size):
            column = rows[x::size]
            out[x::size] = bytes(clamp(sum(map(mul, column[first:last], w))) for first, last, w in table)
        resized.append(out)
    result = bytearray(size * size * 4)
    for channel in range(3):
        result[channel::4] = bytes(min(255, c * 255 // a) if a else 0 for c, a in zip(resized[channel], resized[3]))
    result[3::4] = resized[3]
    return result


def render_svg(name: str) -> bytearray:
    exe = shutil.which("rsvg-convert")
    if exe is None:
        sys.exit("rsvg-convert (librsvg) is required to render the SVG artwork")
    data = subprocess.run([exe, "-w", str(MASTER), "-h", str(MASTER), str(BRANDING / name)], check=True, capture_output=True).stdout
    return decode_png(data)


def remove_halo(pixels: bytearray) -> bytearray:
    """The colour master carries a translucent whitish halo around the puppy; it shows as a box on a dark taskbar. Drop it."""
    cleaned = bytearray(pixels)
    for i in range(0, len(cleaned), 4):
        if cleaned[i + 3] < 250 and min(cleaned[i : i + 3]) > 200:
            cleaned[i : i + 4] = bytes(4)
    return cleaned


def fill_canvas(pixels: bytearray) -> bytearray:
    """Crops to the drawn pixels and centres them on a square, so every variant fills its icon the same way."""
    side = side_of(pixels)
    alpha = pixels[3::4]
    rows = [y for y in range(side) if any(alpha[y * side : (y + 1) * side])]
    columns = [x for x in range(side) if any(alpha[x::side])]
    if not rows:
        sys.exit("empty artwork")
    left, top = columns[0], rows[0]
    width, height = columns[-1] + 1 - left, rows[-1] + 1 - top
    square = max(width, height)
    canvas = bytearray(square * square * 4)
    for y in range(height):
        start = ((top + y) * side + left) * 4
        target = ((y + (square - height) // 2) * square + (square - width) // 2) * 4
        canvas[target : target + width * 4] = pixels[start : start + width * 4]
    return resize(canvas, MASTER)


def fill_disc(pixels: bytearray, cx: int, cy: int, radius: int, colour: tuple) -> None:
    side = side_of(pixels)
    for y in range(max(0, cy - radius), min(side, cy + radius + 1)):
        half = math.isqrt(radius * radius - (y - cy) ** 2)
        first, last = max(0, cx - half), min(side, cx + half + 1)
        pixels[(y * side + first) * 4 : (y * side + last) * 4] = bytes(colour) * (last - first)


def with_badge(pixels: bytearray) -> bytearray:
    """A red dot with a white ring at the lower right, large enough to read at 16 px."""
    canvas = bytearray(pixels)
    radius = int(MASTER * 0.17)
    centre = MASTER - radius - int(MASTER * 0.01)
    ring = int(MASTER * 0.04)
    fill_disc(canvas, centre, centre, radius + ring, BADGE_RING)
    fill_disc(canvas, centre, centre, radius, BADGE)
    return canvas


def write_ico(path: Path, master: bytearray) -> None:
    pngs = [(size, encode_png(resize(master, size))) for size in SIZES]
    header = struct.pack("<HHH", 0, 1, len(pngs))
    offset = len(header) + 16 * len(pngs)
    entries = b""
    for size, data in pngs:
        entries += struct.pack("<BBBBHHII", size, size, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    path.write_bytes(header + entries + b"".join(data for _, data in pngs))


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    color = fill_canvas(remove_halo(decode_png((BRANDING / "timetug-menubar-color-master.png").read_bytes())))
    variants = {
        "light": fill_canvas(render_svg("timetug-menubar-puppy-light.svg")),
        "dark": fill_canvas(render_svg("timetug-menubar-puppy-dark.svg")),
        "color": color,
        "attention": with_badge(color),
    }
    for name, master in variants.items():
        write_ico(OUT / f"tray-{name}.ico", master)
        print(f"wrote {OUT / f'tray-{name}.ico'}")


if __name__ == "__main__":
    main()
