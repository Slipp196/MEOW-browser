"""Build Windows, macOS and PNG icons from assets/brand/{dark,purple,glass}.png."""
from __future__ import annotations

import argparse
import io
import json
import struct
from pathlib import Path

from PIL import Image, ImageOps

ROOT = Path(__file__).resolve().parents[1]
PNG_SIZES = (16, 24, 32, 48, 64, 96, 128, 256, 512, 1024)
ICO_SIZES = (16, 24, 32, 48, 64, 128, 256)
ICNS_SIZES = (16, 32, 64, 128, 256, 512, 1024)
BODY_FRACTION = 0.86


def normalized(source: Image.Image) -> Image.Image:
    # Align the visible icon bodies, ignoring faint outer shadows and reflections.
    alpha = source.getchannel("A")
    box = alpha.point(lambda value: 255 if value >= 128 else 0).getbbox()
    if box is None:
        raise ValueError("Icon has no visible body")
    left, top, right, bottom = box
    side = round(max(right - left, bottom - top) / BODY_FRACTION)
    cx, cy = (left + right) / 2, (top + bottom) / 2
    x, y = round(cx - side / 2), round(cy - side / 2)
    return source.crop((x, y, x + side, y + side))


def resized(source: Image.Image, size: int) -> Image.Image:
    # Resize premultiplied alpha to avoid dark fringes around transparent edges.
    return source.convert("RGBa").resize((size, size), Image.Resampling.LANCZOS).convert("RGBA")


def png_bytes(image: Image.Image) -> bytes:
    output = io.BytesIO()
    image.save(output, "PNG", optimize=True)
    return output.getvalue()


def write_ico(path: Path, images: dict[int, Image.Image]) -> None:
    frames = [png_bytes(images[size]) for size in ICO_SIZES]
    offset = 6 + 16 * len(frames)
    with path.open("wb") as output:
        output.write(struct.pack("<HHH", 0, 1, len(frames)))
        for size, frame in zip(ICO_SIZES, frames):
            dimension = 0 if size == 256 else size
            output.write(struct.pack("<BBBBHHII", dimension, dimension, 0, 0, 1, 32, len(frame), offset))
            offset += len(frame)
        for frame in frames:
            output.write(frame)


def generate(source_dir: Path, output_dir: Path) -> None:
    config = json.loads((source_dir / "skins.json").read_text(encoding="utf-8"))
    for skin in config["skins"]:
        name = skin["id"]
        if not name.isalnum():
            raise ValueError(f"Invalid skin ID: {name}")
        with Image.open(source_dir / f"{name}.png") as original:
            image = ImageOps.exif_transpose(original).convert("RGBA")
        square = normalized(image)
        sizes = sorted(set(PNG_SIZES + ICO_SIZES + ICNS_SIZES))
        images = {size: resized(square, size) for size in sizes}
        folder = output_dir / name
        png_dir = folder / "png"
        png_dir.mkdir(parents=True, exist_ok=True)
        for size in PNG_SIZES:
            images[size].save(png_dir / f"hype-{size}.png", "PNG", optimize=True)
        write_ico(folder / "hype.ico", images)
        images[1024].save(folder / "hype.icns", "ICNS",
                          append_images=[images[size] for size in ICNS_SIZES if size != 1024])
        print(f"{name}: {folder}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-dir", type=Path, default=ROOT / "assets" / "brand")
    parser.add_argument("--output-dir", type=Path, default=ROOT / "assets" / "brand" / "generated")
    args = parser.parse_args()
    generate(args.source_dir, args.output_dir)
