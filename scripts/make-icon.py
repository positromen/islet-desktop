"""Draws Islet's app and tray icon (an original mark) into src/Islet.App/Assets/islet.ico.

A true-black pill with a light rim, so it reads on light and dark taskbars, holding a status line and a lagoon dot.
Run: python scripts/make-icon.py   (needs Pillow)
"""
from pathlib import Path

from PIL import Image, ImageDraw

SURFACE = (0, 0, 0, 255)          # island.surface
RIM = (141, 149, 163, 255)        # text.secondary
LAGOON = (47, 211, 192, 255)      # accent.default
TEXT = (243, 245, 247, 255)       # text.primary
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
SUPERSAMPLE = 4


def draw(size: int) -> Image.Image:
    s = size * SUPERSAMPLE
    image = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(image)
    w, h = s * 0.92, s * 0.50
    left, top = (s - w) / 2, (s - h) / 2
    rim = max(SUPERSAMPLE, s * 0.045)
    d.rounded_rectangle([left, top, left + w, top + h], radius=h / 2, fill=SURFACE, outline=RIM, width=round(rim))
    r = h * 0.17
    cx, cy = left + w - h * 0.42, s / 2
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=LAGOON)
    t = h * 0.17
    x0, x1 = left + h * 0.36, cx - r * 2.4
    d.rounded_rectangle([x0, cy - t / 2, x1, cy + t / 2], radius=t / 2, fill=TEXT)
    return image.resize((size, size), Image.LANCZOS)


def main() -> None:
    out = Path(__file__).resolve().parent.parent / "src" / "Islet.App" / "Assets" / "islet.ico"
    out.parent.mkdir(parents=True, exist_ok=True)
    images = [draw(n) for n in SIZES]
    images[-1].save(out, format="ICO", sizes=[(n, n) for n in SIZES], append_images=images[:-1])
    images[-1].save(out.with_suffix(".png"))
    print(f"Wrote {out}")


if __name__ == "__main__":
    main()
