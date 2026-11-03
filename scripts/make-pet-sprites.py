"""Builds the sprite pet's frames from the owner's source art.

Usage: python scripts/make-pet-sprites.py <source folder> <output folder>

- Strips with real transparency are split into frames at the empty columns between them.
- The pose sheet has a checkerboard painted in (no alpha): the background is flood-filled away
  from the edges (the black outline stops the fill), then each pose is a connected component.
- Every clip is scaled to the same character height and aligned on the feet (bottom centre), so
  switching clips never makes the character jump.
- Writes <clip>_<n>.png plus pet.json (clips, frame counts, fps, loop) to the output folder.
"""
import json
import sys
from collections import deque
from pathlib import Path

from PIL import Image

HEIGHT = 220  # character height in pixels in the output frames (200% at 125% DPI is ~200 px)
PAD = 8

# Source strip -> (clip name, frames in the strip, frames kept, fps, loop). The hand-to-mouth strip
# (gen-16349e4e) isn't used: its frames are drawn over each other and can't be cut apart.
STRIPS = {
    "gen-dce97807": ("walk", 6, 6, 8, True),
    "gen-2443fa1d": ("idle", 6, 6, 4, True),
    "gen-450e9f29": ("talk", 8, 6, 8, True),
}
# Single clean poses (real transparency): file prefix -> clip name. They're drawn at two sizes, so
# each is scaled by the same factor as the standing reference "stand", times its own hint
# (the 768x768 webp poses come out a little big at the same factor).
SINGLES = {
    "gen-ccb59c61": ("stand", 1.0),
    "gen-b3fef3c4": ("alert", 1.0),
    "6e21af31de79": ("held", 0.97),
    "1d86d1aaf116": ("action", 0.97),
    "e954b0d84bd7": ("squat", 0.97),
}
# Clips built from single poses: clip -> (poses, fps, loop).
COMBOS = {"dance": (["action", "held"], 2, True)}
# Not used: the two 6x6 sleep/yawn sheets (watermarked) and images.jpeg (official logo on white).
# Poses in the painted sheet, left to right.
# Painted pose sheets: file -> pose names left to right (None skips one). The first pose of each
# sheet is a standing one and sets that sheet's scale. Text labels, "z"s and sparkles are dropped
# because only blobs at least half as tall as the tallest count as poses.
POSE_SHEETS = {
    "Gemini_Generated_Image_3056ly3056ly3056.png": ["proud", "lookback", "flowers", "surprised", "wiggle"],
    "Gemini_Generated_Image_gge3z9gge3z9gge3.png": ["walkpose", "sit", "nap", "drowsy", "sleep"],
}
SKIP = {"walkpose"}  # only sets the scale; the walk strip is the real walk


def find(src: Path, prefix: str) -> Path:
    matches = sorted(src.glob(prefix + "*"))
    if not matches:
        raise SystemExit(f"missing source: {prefix}")
    return matches[0]


def split_strip(im: Image.Image, expected: int) -> list[Image.Image]:
    alpha = im.getchannel("A")
    w, h = im.size
    px = alpha.load()
    filled = [any(px[x, y] > 20 for y in range(h)) for x in range(w)]
    runs, start = [], None
    for x, f in enumerate(filled + [False]):
        if f and start is None:
            start = x
        elif not f and start is not None:
            if x - start > 10:
                runs.append((start, x))
            start = None
    if len(runs) == expected:
        return [im.crop((a, 0, b, h)) for a, b in runs]

    # Touching frames: cut at the emptiest column near each even boundary, then keep only the
    # biggest blob in each cell so a neighbour's hand or shoe doesn't come along.
    coverage = [sum(1 for y in range(h) if px[x, y] > 20) for x in range(w)]
    step = w / expected
    cuts = [0]
    for i in range(1, expected):
        lo, hi = int((i - 0.3) * step), int((i + 0.3) * step)
        cuts.append(min(range(lo, hi), key=lambda x: (coverage[x], abs(x - i * step))))
    cuts.append(w)
    return [largest_blob(im.crop((cuts[i], 0, cuts[i + 1], h))) for i in range(expected)]


def largest_blob(im: Image.Image) -> Image.Image:
    """Clears everything but the largest opaque connected region (8-connected)."""
    w, h = im.size
    alpha = im.getchannel("A").load()
    label = [0] * (w * h)
    best, best_size, current = 0, 0, 0
    for sy in range(h):
        for sx in range(w):
            if label[sy * w + sx] or alpha[sx, sy] <= 20:
                continue
            current += 1
            size = 0
            queue = deque([(sx, sy)])
            label[sy * w + sx] = current
            while queue:
                x, y = queue.popleft()
                size += 1
                for dx in (-1, 0, 1):
                    for dy in (-1, 0, 1):
                        nx, ny = x + dx, y + dy
                        if 0 <= nx < w and 0 <= ny < h and not label[ny * w + nx] and alpha[nx, ny] > 20:
                            label[ny * w + nx] = current
                            queue.append((nx, ny))
            if size > best_size:
                best, best_size = current, size
    out = im.copy()
    px = out.load()
    for y in range(h):
        for x in range(w):
            if label[y * w + x] != best and alpha[x, y] > 0:
                px[x, y] = (0, 0, 0, 0)
    return out


def remove_painted_background(im: Image.Image) -> Image.Image:
    """Flood-fills light, unsaturated pixels from the borders (checkerboard and white) to transparent."""
    im = im.convert("RGBA")
    w, h = im.size
    px = im.load()

    def background(p):
        r, g, b, _ = p
        # Light and mid-grey checks (no colour); the black outline stops the fill.
        return min(r, g, b) >= 90 and max(r, g, b) - min(r, g, b) <= 20

    seen = bytearray(w * h)
    queue = deque()
    for x in range(w):
        queue.append((x, 0))
        queue.append((x, h - 1))
    for y in range(h):
        queue.append((0, y))
        queue.append((w - 1, y))
    while queue:
        x, y = queue.popleft()
        i = y * w + x
        if seen[i]:
            continue
        seen[i] = 1
        if not background(px[x, y]):
            continue
        px[x, y] = (0, 0, 0, 0)
        if x > 0:
            queue.append((x - 1, y))
        if x < w - 1:
            queue.append((x + 1, y))
        if y > 0:
            queue.append((x, y - 1))
        if y < h - 1:
            queue.append((x, y + 1))
    return im


def components(im: Image.Image, min_pixels: int) -> list[tuple[int, int, int, int]]:
    """Bounding boxes of opaque blobs (on a 4x downsample for speed), left to right."""
    small = im.getchannel("A").resize((im.width // 4, im.height // 4))
    w, h = small.size
    px = small.load()
    seen = bytearray(w * h)
    boxes = []
    for sy in range(h):
        for sx in range(w):
            if seen[sy * w + sx] or px[sx, sy] < 40:
                continue
            queue = deque([(sx, sy)])
            seen[sy * w + sx] = 1
            x0 = x1 = sx
            y0 = y1 = sy
            count = 0
            while queue:
                x, y = queue.popleft()
                count += 1
                x0, x1, y0, y1 = min(x0, x), max(x1, x), min(y0, y), max(y1, y)
                for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                    if 0 <= nx < w and 0 <= ny < h and not seen[ny * w + nx] and px[nx, ny] >= 40:
                        seen[ny * w + nx] = 1
                        queue.append((nx, ny))
            if count * 16 >= min_pixels:
                boxes.append((x0 * 4, y0 * 4, (x1 + 1) * 4, (y1 + 1) * 4))
    return sorted(boxes, key=lambda b: b[0])


def trim(im: Image.Image) -> Image.Image:
    box = im.getchannel("A").point(lambda v: 255 if v > 20 else 0).getbbox()
    return im.crop(box) if box else im


def place(frames: list[Image.Image], factor: float) -> list[Image.Image]:
    """Scales frames by factor and puts them on one canvas, feet at the bottom, centred."""
    scaled = [f.resize((max(1, round(f.width * factor)), max(1, round(f.height * factor))), Image.LANCZOS) for f in frames]
    cw = max(f.width for f in scaled) + 2 * PAD
    ch = max(f.height for f in scaled) + 2 * PAD
    out = []
    for f in scaled:
        canvas = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
        canvas.paste(f, ((cw - f.width) // 2, ch - PAD - f.height), f)
        out.append(canvas)
    return out


def main() -> None:
    src, dst = Path(sys.argv[1]), Path(sys.argv[2])
    dst.mkdir(parents=True, exist_ok=True)
    for old in dst.glob("*.png"):
        old.unlink()
    manifest = {"height": HEIGHT, "pad": PAD, "clips": {}}

    for prefix, (clip, expected, keep, fps, loop) in STRIPS.items():
        frames = [trim(f) for f in split_strip(Image.open(find(src, prefix)).convert("RGBA"), expected)][:keep]
        factor = HEIGHT / max(f.height for f in frames)
        save(dst, manifest, clip, place(frames, factor), fps, loop)

    for file, names in POSE_SHEETS.items():
        sheet = remove_painted_background(Image.open(src / file))
        boxes = components(sheet, min_pixels=20000)
        tallest = max(b[3] - b[1] for b in boxes)
        boxes = [b for b in boxes if b[3] - b[1] >= tallest * 0.45]
        if len(boxes) != len(names):
            raise SystemExit(f"{file}: expected {len(names)} poses, found {len(boxes)}")
        poses = [trim(sheet.crop(b)) for b in boxes]
        factor = HEIGHT / poses[0].height
        for name, pose in zip(names, poses):
            if name not in SKIP:
                save(dst, manifest, name, place([pose], factor), 1, False)

    singles = {name: (trim(Image.open(find(src, prefix)).convert("RGBA")), hint) for prefix, (name, hint) in SINGLES.items()}
    base = HEIGHT / singles["stand"][0].height
    placed = {}
    for name, (pose, hint) in singles.items():
        placed[name] = pose
        save(dst, manifest, name, place([pose], base * hint), 1, False)
    for clip, (names, fps, loop) in COMBOS.items():
        # Frames of one clip share a canvas so the feet line up between them.
        hints = [singles[n][1] for n in names]
        frames = [placed[n].resize((round(placed[n].width * h / hints[0]), round(placed[n].height * h / hints[0])), Image.LANCZOS) for n, h in zip(names, hints)]
        save(dst, manifest, clip, place(frames, base * hints[0]), fps, loop)

    (dst / "pet.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: (v["frames"], v["width"], v["height"]) for k, v in manifest["clips"].items()}))


def save(dst: Path, manifest: dict, clip: str, frames: list[Image.Image], fps: int, loop: bool) -> None:
    for i, f in enumerate(frames):
        f.save(dst / f"{clip}_{i}.png", optimize=True)
    manifest["clips"][clip] = {"frames": len(frames), "fps": fps, "loop": loop, "width": frames[0].width, "height": frames[0].height}


if __name__ == "__main__":
    main()
