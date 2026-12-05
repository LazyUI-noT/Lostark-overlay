"""The Store package's logos (user-trust.plan.md), drawn like the tray icon (App/UI/Tray.cs, Draw): a dark plate with the
green, red and blue bars of a skill row, without the profile number. Run: python -I tools/msix/make-logos.py"""
from pathlib import Path
from PIL import Image, ImageDraw

HERE = Path(__file__).resolve().parent
PLATE = (12, 13, 16, 235)
BARS = [  # x, y, w, h on the tray icon's 16-unit grid, colour
    (1, 3, 3, 10, (164, 216, 43)),
    (5, 3, 3, 4.5, (255, 107, 112)),
    (9, 3, 3, 4.5, (255, 107, 112)),
    (5, 8.5, 3, 4.5, (255, 107, 112)),
    (9, 8.5, 3, 4.5, (110, 40, 44)),
    (13, 3, 2, 10, (128, 152, 255)),
]


def draw(n: int, pad: float = 0.0) -> Image.Image:
    """The mark on an n×n transparent square; pad is the margin as a share of n (tiles leave room round the mark)."""
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    big = 8  # drawn 8× larger, then scaled down, for smooth edges
    m = Image.new("RGBA", (n * big, n * big), (0, 0, 0, 0))
    g = ImageDraw.Draw(m)
    inner = n * big * (1 - 2 * pad)
    off = n * big * pad
    u = inner / 16
    g.rounded_rectangle([off, off + 2 * u, off + 16 * u, off + 14 * u], radius=u, fill=PLATE)
    for x, y, w, h, c in BARS:
        g.rectangle([off + x * u, off + y * u, off + (x + w) * u, off + (y + h) * u], fill=c)
    img.alpha_composite(m.resize((n, n), Image.LANCZOS))
    return img


def main() -> None:
    assets = HERE / "Assets"
    assets.mkdir(exist_ok=True)
    draw(44).save(assets / "Square44x44Logo.png")
    draw(150, pad=0.18).save(assets / "Square150x150Logo.png")
    draw(50).save(assets / "StoreLogo.png")
    listing = HERE / "listing"
    listing.mkdir(exist_ok=True)
    draw(300, pad=0.1).save(listing / "logo-300.png")  # Partner Center's 1:1 Store logo


if __name__ == "__main__":
    main()
