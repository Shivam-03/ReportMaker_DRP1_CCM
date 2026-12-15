"""Makes PelletTester/Resources/app.ico from a logo image (PNG/JPG), all Windows icon sizes.

Usage:  python tools/make_icon.py path/to/logo.png
The logo is centred on a square transparent canvas (no stretching).
"""
import sys
from pathlib import Path
from PIL import Image

SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]

def main(src: str) -> None:
    img = Image.open(src).convert("RGBA")
    # trim fully transparent border, then pad to a square
    bbox = img.getbbox()
    if bbox:
        img = img.crop(bbox)
    side = max(img.size)
    square = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    square.paste(img, ((side - img.width) // 2, (side - img.height) // 2), img)
    out = Path(__file__).resolve().parent.parent / "PelletTester" / "Resources" / "app.ico"
    square.resize((256, 256), Image.LANCZOS).save(out, format="ICO", sizes=[(s, s) for s in SIZES])
    print(f"Wrote {out}")

if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("usage: python tools/make_icon.py logo.png")
    main(sys.argv[1])
