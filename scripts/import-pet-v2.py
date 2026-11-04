"""Imports the prototype's Shin-chan poses (assets/pet) as Islet's sprite character.

The prototype resized every pose to 300 px tall on its own, so Shin-chan's size changes between
poses (lying down he'd be drawn about 1.9x too big). This script gives each pose its own scale so his head is
the same size everywhere:
  - measured: the face is the largest skin-coloured area; its size against the idle pose's
  - reviewed: where that can't work (back views, the blue face, headphones splitting the face)
    the scale comes from the table below, checked by eye on the contact sheet this script writes.

Output: <dest>/<clip>_<frame>.png and pet.json in the format SpriteVisual reads.
Usage: python scripts/import-pet-v2.py <prototype assets/pet folder> src/Islet.App/Assets/Pets/shinchan [sheet.png]
"""
import json
import sys
from collections import deque
from pathlib import Path

from PIL import Image

# Every frame is stored at this fraction of the prototype's pixels, so the largest scaled pose
# (about 1.25) still comes out at or under its source resolution.
STORE = 0.8
SOURCE_HEIGHT = 300

# Reviewed scales where the face measurement fails, with why.
OVERRIDES = {
    "climb": 1.15,   # back view on a ladder: the face is hidden
    "wiggle": 1.0,   # back view: the face is hidden
    "shiver": 1.0,   # face painted blue: not skin-coloured
    "music": 1.08,   # headphones split the face; standing, slightly smaller than idle in frame
    "d0": 1.08, "d1": 1.08, "d2": 1.08, "d3": 1.08, "d4": 1.08, "d5": 1.08,
    # Open mouths, teeth, heart eyes and hands on cheeks hide skin, so the area alone reads too
    # big a scale. These are the area and face-height measures averaged, then checked by eye.
    "charger": 1.0, "laugh": 0.97, "kamen": 1.0, "victory": 1.02, "love": 1.0, "yawn": 1.0,
    "excited": 0.95, "joy": 1.04, "scared": 1.0, "sweat": 1.04, "jump": 1.1, "dizzy": 1.1,
    "tantrum": 0.88, # lying back, mouth wide open
    "sorry": 0.68,   # bowed to the floor: the face is seen from above
}

# Clips made of several poses, in order, and their frame rate (the prototype steps every 200 ms).
MULTI = {"dance": (["d0", "d1", "d2", "d3", "d4", "d5"], 5), "walk": (["walk", "walk2"], 5)}
LOOPING = {"dance", "walk"}


def skin(r, g, b, a):
    return a > 200 and r > 200 and 160 < g < 235 and 120 < b < 210 and r - b > 30


def face_area(img):
    """Pixels in the largest skin-coloured blob (the face)."""
    w, h = img.size
    px = img.load()
    seen = bytearray(w * h)
    best = 0
    for y in range(h):
        for x in range(w):
            if seen[y * w + x] or not skin(*px[x, y]):
                continue
            q = deque([(x, y)])
            seen[y * w + x] = 1
            n = 0
            while q:
                cx, cy = q.popleft()
                n += 1
                for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                    if 0 <= nx < w and 0 <= ny < h and not seen[ny * w + nx] and skin(*px[nx, ny]):
                        seen[ny * w + nx] = 1
                        q.append((nx, ny))
            best = max(best, n)
    return best


def main():
    src, dest = Path(sys.argv[1]), Path(sys.argv[2])
    sheet_path = Path(sys.argv[3]) if len(sys.argv) > 3 else None
    poses = {p.stem: Image.open(p).convert("RGBA") for p in sorted(src.glob("*.png"))}
    if "idle" not in poses:
        sys.exit("No idle.png: the idle pose is the scale reference.")

    reference = face_area(poses["idle"]) ** 0.5
    scale = {}
    for name, img in poses.items():
        if name in OVERRIDES:
            scale[name] = OVERRIDES[name]
        else:
            area = face_area(img)
            scale[name] = reference / area ** 0.5 if area else 1.0

    dest.mkdir(parents=True, exist_ok=True)
    for old in dest.glob("*.png"):
        old.unlink()

    in_multi = {p for frames, _ in MULTI.values() for p in frames}
    clips = {}

    def write(clip, frames, fps):
        sized = []
        for i, pose in enumerate(frames):
            img = poses[pose]
            s = scale[pose] * STORE
            w, h = max(1, round(img.width * s)), max(1, round(img.height * s))
            out = img.resize((w, h), Image.LANCZOS)
            out.save(dest / f"{clip}_{i}.png", optimize=True)
            sized.append((w, h))
        clips[clip] = {
            "frames": len(frames),
            "fps": fps,
            "loop": clip in LOOPING,
            # One box for every frame of a clip: the widest and tallest, frames centred on the feet.
            "width": max(w for w, _ in sized),
            "height": max(h for _, h in sized),
            "scale": round(scale[frames[0]], 3),
        }

    for clip, (frames, fps) in MULTI.items():
        write(clip, frames, fps)
    for name in poses:
        if name not in in_multi:
            write(name, [name], 1)

    manifest = {"height": round(SOURCE_HEIGHT * STORE), "pad": 0, "source": "Dynamic island interactive prototype (assets/pet)", "clips": clips}
    (dest / "pet.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"{len(clips)} clips, {sum(c['frames'] for c in clips.values())} frames -> {dest}")
    for clip, c in sorted(clips.items()):
        print(f"  {clip:10} {c['frames']} frame(s)  {c['width']:>3}x{c['height']:<3}  scale {c['scale']}")

    if sheet_path:
        contact_sheet(dest, clips, sheet_path)


def contact_sheet(dest, clips, path):
    """Every clip's first frame at its stored size on one baseline: heads should all match."""
    names = sorted(clips)
    cols = 11
    cell_w, cell_h = 260, 290
    rows = (len(names) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * cell_w, rows * cell_h), (44, 48, 56, 255))
    for i, name in enumerate(names):
        img = Image.open(dest / f"{name}_0.png")
        x = (i % cols) * cell_w + (cell_w - img.width) // 2
        base = (i // cols) * cell_h + cell_h - 30
        sheet.alpha_composite(img, (x, base - img.height))
        for bx in range((i % cols) * cell_w, (i % cols + 1) * cell_w):
            sheet.putpixel((bx, base), (255, 80, 80, 255))
    sheet.save(path)
    print(f"Contact sheet: {path}")


if __name__ == "__main__":
    main()
