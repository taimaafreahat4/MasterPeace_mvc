from pathlib import Path
from PIL import Image, ImageDraw

paths = sorted(Path("docs/_work/template-render").glob("page-*.png"))
tw, th, cols = 340, 440, 4
rows = (len(paths) + cols - 1) // cols
sheet = Image.new("RGB", (tw * cols, th * rows), "#d8dde5")
draw = ImageDraw.Draw(sheet)
for i, path in enumerate(paths):
    image = Image.open(path).convert("RGB")
    image.thumbnail((tw - 18, th - 24))
    x = (i % cols) * tw + 9
    y = (i // cols) * th + 20
    sheet.paste(image, (x, y))
    draw.text((x, y - 16), f"Page {i + 1}", fill="#142b4a")
sheet.save("docs/_work/template-render/contact.png")
