"""Renders catalog/previews/previews.html to PNGs and the hub icon. Needs: pip install playwright pillow"""
import pathlib
from PIL import Image
from playwright.sync_api import sync_playwright
root = pathlib.Path(__file__).resolve().parent.parent
src = root / "catalog/previews"
with sync_playwright() as p:
    b = p.chromium.launch()
    pg = b.new_page(device_scale_factor=3, viewport={"width": 900, "height": 900})
    pg.goto((src / "previews.html").as_uri())
    for el in pg.query_selector_all(".scene"):
        out = src / (el.get_attribute("id") + ".png")
        el.screenshot(path=str(out))
        Image.open(out).convert("RGB").quantize(128, dither=Image.Dither.NONE).save(out, optimize=True)
    pg.evaluate("document.body.style.background='transparent'")
    pg.query_selector("#icon").screenshot(path=str(src / "icon.png"), omit_background=True)
    b.close()
im = Image.open(src / "icon.png").convert("RGBA").resize((1024, 1024), Image.LANCZOS)
im.save(root / "hub/app.ico", sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 256)])
(src / "icon.png").unlink()
