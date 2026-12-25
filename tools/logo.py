"""Logoyu tek tanımdan üretir: assets/logo.svg ve çok boyutlu bytropolis.ico."""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
# Sekiz blok, bir baytın sekiz biti: 0 1 0 1 1 0 0 1
BLOCKS = [(6, 38, 18, 0), (13, 26, 30, 1), (20, 32, 24, 0), (27, 10, 46, 1), (34, 20, 36, 1), (41, 34, 22, 0), (48, 24, 32, 0), (55, 42, 14, 1)]
BACK, ON, OFF = "#17323a", "#f2b134", "#6ba6a5"

rects = "".join(f'<rect x="{x - 2.5}" y="{y}" width="5.6" height="{h}" rx="0.8" fill="{ON if on else OFF}"/>' for x, y, h, on in BLOCKS)
(ROOT / "assets/logo.svg").write_text(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" role="img" aria-label="Bytropolis"><rect width="64" height="64" rx="13" fill="{BACK}"/>{rects}</svg>\n', encoding="utf-8")

def draw(size):
    s = 1024
    im = Image.new("RGBA", (s, s))
    d = ImageDraw.Draw(im)
    k = s / 64
    d.rounded_rectangle((0, 0, s - 1, s - 1), 13 * k, fill=BACK)
    for x, y, h, on in BLOCKS:
        d.rounded_rectangle(((x - 2.5) * k, y * k, (x + 3.1) * k, (y + h) * k), 0.8 * k, fill=ON if on else OFF)
    return im.resize((size, size), Image.LANCZOS)

sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
images = [draw(n) for n in sizes]
images[-1].save(ROOT / "src/Bytropolis.App/Assets/bytropolis.ico", format="ICO", sizes=[(n, n) for n in sizes], append_images=images[:-1])
images[-1].save(ROOT / "assets/logo.png")
