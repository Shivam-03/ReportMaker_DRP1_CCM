"""Builds PelletTester/Resources/app.ico from the designer's sheet docs/branding/"Windows app icon sizes.png".

The sheet shows each icon size drawn at 2x on a beige background (256, 128, 64, 48 px = full mark,
32 and 16 px = simplified mark). Each drawing is cut out, the beige outside the rounded corners is made
transparent (un-blended against the dark icon colour so the edges stay smooth), and halved to its final size.

Usage:  python tools/make_icon_from_sheet.py [sheet.png] [out.ico] [preview.png]
"""
import sys
from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SHEET = ROOT / "docs" / "branding" / "Windows app icon sizes.png"
OUT = ROOT / "PelletTester" / "Resources" / "app.ico"


def find_icons(a: np.ndarray, bg: np.ndarray) -> list[tuple[int, int, int, int]]:
    """Bounding boxes (x0, y0, x1, y1) of the icon drawings, left to right (largest first)."""
    diff = np.abs(a[:, :, :3] - bg).sum(axis=2)
    top, bottom = int(a.shape[0] * 0.25), int(a.shape[0] * 0.75)  # icon row, above the "256 px" labels
    band = diff[top:bottom]
    cols = np.where(band.max(axis=0) > 60)[0]
    groups, start, prev = [], cols[0], cols[0]
    for c in cols[1:]:
        if c - prev > 5:
            groups.append((start, prev))
            start = c
        prev = c
    groups.append((start, prev))
    boxes = []
    for x0, x1 in groups:
        rows = np.where(diff[top:bottom, x0:x1 + 1].max(axis=1) > 60)[0]
        boxes.append((int(x0), int(rows[0] + top), int(x1) + 1, int(rows[-1] + top) + 1))
    return boxes


def cut_out(a: np.ndarray, box, bg: np.ndarray) -> Image.Image:
    x0, y0, x1, y1 = box
    crop = a[y0:y1, x0:x1].astype(float)
    h, w = crop.shape[:2]
    dark = crop[h // 2, 1, :3]                         # icon background colour at the left edge, middle
    rgb = crop[:, :, :3]
    d = bg - dark
    # t = how much of the dark icon colour a pixel contains (0 = pure beige, 1 = pure icon colour)
    t = np.clip(((bg - rgb) * d).sum(axis=2) / (d * d).sum(), 0.0, 1.0)
    # only the rounded-corner zones and a 2 px border can contain background
    r = int(round(w * 0.20)) + 2
    zone = np.zeros((h, w), bool)
    zone[:r, :r] = zone[:r, -r:] = zone[-r:, :r] = zone[-r:, -r:] = True
    zone[:2, :] = zone[-2:, :] = zone[:, :2] = zone[:, -2:] = True
    alpha = np.where(zone, t, 1.0)
    out = rgb.copy()
    edge = zone & (alpha > 0) & (alpha < 1)
    out[edge] = dark                                    # un-blended edge pixel = icon colour, partly transparent
    rgba = np.dstack([out, alpha * 255]).round().clip(0, 255).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA")


def main() -> None:
    sheet = Path(sys.argv[1]) if len(sys.argv) > 1 else SHEET
    out = Path(sys.argv[2]) if len(sys.argv) > 2 else OUT
    a = np.asarray(Image.open(sheet).convert("RGBA")).astype(int)
    bg = a[5, 5, :3].astype(float)
    boxes = find_icons(a, bg)
    if len(boxes) != 6:
        sys.exit(f"Expected 6 icon drawings in the sheet, found {len(boxes)}")
    designed = [256, 128, 64, 48, 32, 16]
    drawings = {size: cut_out(a, box, bg) for size, box in zip(designed, boxes)}

    # final size -> drawing to use (full mark >= 40 px, simplified mark below)
    plan = {256: 256, 128: 128, 96: 128, 64: 64, 48: 48, 40: 48, 32: 32, 24: 32, 20: 16, 16: 16}
    images = {s: drawings[src].resize((s, s), Image.LANCZOS) for s, src in plan.items()}

    out.parent.mkdir(parents=True, exist_ok=True)
    big = images[256]
    big.save(out, format="ICO", sizes=[(s, s) for s in sorted(images)],
             append_images=[images[s] for s in sorted(images) if s != 256])
    print(f"Wrote {out} with sizes {sorted(images)}")

    if len(sys.argv) > 3:  # preview on light and dark backgrounds
        sizes = sorted(images, reverse=True)
        W = sum(s + 20 for s in sizes) + 20
        prev = Image.new("RGBA", (W, 2 * 290), (255, 255, 255, 255))
        prev.paste(Image.new("RGBA", (W, 290), (40, 40, 40, 255)), (0, 290))
        x = 20
        for s in sizes:
            for y in (20, 310):
                prev.alpha_composite(images[s], (x, y))
            x += s + 20
        prev.save(sys.argv[3])


if __name__ == "__main__":
    main()
