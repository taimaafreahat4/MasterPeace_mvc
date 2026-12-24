"""Generate the animated StockMind workflow diagram used by README.md."""

from math import cos, pi, sin
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


HERE = Path(__file__).resolve().parent
OUTPUT = HERE / "stockmind_decision_loop.gif"
FONT = Path("C:/Windows/Fonts/segoeui.ttf")
BOLD = Path("C:/Windows/Fonts/segoeuib.ttf")

W, H = 1100, 500
SCALE = 2
BG = "#FAF8FF"
NAVY = "#0B1B3B"
PURPLE = "#6932D7"
MUTED = "#52617F"
LINE = "#B7A4E8"

steps = [
    (1, "Discover", "Browse offers", 175, 255),
    (2, "Analyze", "Costs and demand", 355, 135),
    (3, "Decide", "Explained advice", 745, 135),
    (4, "Act", "Buy, list or bundle", 925, 255),
    (5, "Learn", "Sales and forecast", 550, 365),
]


def font(path, size):
    return ImageFont.truetype(str(path), size * SCALE)


def centered(draw, text, y, face, color, center_x=W // 2):
    bbox = draw.textbbox((0, 0), text, font=face)
    draw.text((center_x * SCALE - (bbox[2] - bbox[0]) / 2, y * SCALE), text, fill=color, font=face)


def frame(progress):
    image = Image.new("RGB", (W * SCALE, H * SCALE), BG)
    draw = ImageDraw.Draw(image)
    title = font(BOLD, 25)
    body = font(FONT, 14)
    small = font(FONT, 13)
    number = font(BOLD, 15)

    centered(draw, "THE STOCKMIND LOOP", 26, title, NAVY)
    centered(draw, "A clear path from product information to a merchant decision", 65, body, MUTED)

    cx, cy, rx, ry = 550, 255, 400, 118
    for i in range(110):
        a0 = 2 * pi * i / 110
        a1 = a0 + 2 * pi * 0.55 / 110
        draw.line(
            [
                (int((cx + rx * cos(a0)) * SCALE), int((cy + ry * sin(a0)) * SCALE)),
                (int((cx + rx * cos(a1)) * SCALE), int((cy + ry * sin(a1)) * SCALE)),
            ],
            fill=LINE,
            width=3 * SCALE,
        )

    centered(draw, "FROM EVIDENCE TO ACTION", 235, font(BOLD, 14), PURPLE)
    centered(draw, "The seller reviews the inputs and the reason behind the result", 261, small, MUTED)

    for index, label, description, x, y in steps:
        x0, y0, x1, y1 = x - 95, y - 49, x + 95, y + 49
        draw.rounded_rectangle(
            (x0 * SCALE, y0 * SCALE, x1 * SCALE, y1 * SCALE),
            radius=19 * SCALE,
            fill="#FFFFFF",
            outline=PURPLE,
            width=2 * SCALE,
        )
        draw.rounded_rectangle(
            ((x0 + 13) * SCALE, (y0 + 15) * SCALE, (x0 + 42) * SCALE, (y0 + 44) * SCALE),
            radius=9 * SCALE,
            fill="#EEE8FF",
        )
        draw.text(((x0 + 22) * SCALE, (y0 + 19) * SCALE), str(index), fill=PURPLE, font=number)
        draw.text(((x0 + 51) * SCALE, (y0 + 14) * SCALE), label, fill=NAVY, font=font(BOLD, 19))
        draw.text(((x0 + 15) * SCALE, (y0 + 58) * SCALE), description, fill=MUTED, font=small)

    angle = 2 * pi * progress - pi
    px = (cx + rx * cos(angle)) * SCALE
    py = (cy + ry * sin(angle)) * SCALE
    draw.ellipse((px - 12 * SCALE, py - 12 * SCALE, px + 12 * SCALE, py + 12 * SCALE), fill="#DFCFFF")
    draw.ellipse((px - 7 * SCALE, py - 7 * SCALE, px + 7 * SCALE, py + 7 * SCALE), fill=PURPLE)

    centered(draw, "Purchase advice uses the proposed product's details, not existing store stock.", 461, body, MUTED)
    return image.resize((W, H), Image.Resampling.LANCZOS)


frames = [frame(i / 24) for i in range(24)]
frames[0].save(
    OUTPUT,
    save_all=True,
    append_images=frames[1:],
    duration=110,
    loop=0,
    optimize=True,
    disposal=2,
)
print(OUTPUT)
