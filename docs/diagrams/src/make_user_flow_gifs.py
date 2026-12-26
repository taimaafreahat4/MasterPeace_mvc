from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

OUT = Path(__file__).resolve().parents[2] / 'media'
OUT.mkdir(parents=True, exist_ok=True)
W, H = 1200, 660
NAVY = '#091735'
INK = '#17284b'
PURPLE = '#7137e8'
PURPLE_LIGHT = '#eee8ff'
MINT = '#0cab83'
MINT_LIGHT = '#e4f8f1'
AMBER = '#ef9d22'
AMBER_LIGHT = '#fff3dc'
MUTED = '#687b9e'
BG = '#f4f2fb'

regular = ImageFont.truetype(r'C:\Windows\Fonts\segoeui.ttf', 20)
medium = ImageFont.truetype(r'C:\Windows\Fonts\segoeui.ttf', 22)
bold = ImageFont.truetype(r'C:\Windows\Fonts\segoeuib.ttf', 27)
title_font = ImageFont.truetype(r'C:\Windows\Fonts\segoeuib.ttf', 35)
small_bold = ImageFont.truetype(r'C:\Windows\Fonts\segoeuib.ttf', 16)


def arrow(draw, start, end, color, width=5):
    draw.line((start, end), fill=color, width=width)
    x1, y1 = start
    x2, y2 = end
    if abs(x2 - x1) >= abs(y2 - y1):
        direction = 1 if x2 > x1 else -1
        tip = (x2, y2)
        points = [tip, (x2 - 15 * direction, y2 - 10), (x2 - 15 * direction, y2 + 10)]
    else:
        direction = 1 if y2 > y1 else -1
        tip = (x2, y2)
        points = [tip, (x2 - 10, y2 - 15 * direction), (x2 + 10, y2 - 15 * direction)]
    draw.polygon(points, fill=color)


def center_text(draw, box, lines, font, fill):
    x1, y1, x2, y2 = box
    line_heights = [draw.textbbox((0, 0), line, font=font)[3] for line in lines]
    gap = 5
    total = sum(line_heights) + gap * (len(lines) - 1)
    y = (y1 + y2 - total) / 2 - 2
    for line, height in zip(lines, line_heights):
        bounds = draw.textbbox((0, 0), line, font=font)
        x = (x1 + x2 - (bounds[2] - bounds[0])) / 2
        draw.text((x, y), line, font=font, fill=fill)
        y += height + gap


def make_flow(filename, title, subtitle, labels, boxes, note, step_seconds=5):
    n = len(labels)
    centers = [((x1 + x2) // 2, (y1 + y2) // 2) for x1, y1, x2, y2 in boxes]
    edges = []
    for i in range(n - 1):
        a, b = boxes[i], boxes[i + 1]
        if centers[i][0] == centers[i + 1][0]:
            if centers[i + 1][1] > centers[i][1]:
                edges.append(((centers[i][0], a[3]), (centers[i + 1][0], b[1])))
            else:
                edges.append(((centers[i][0], a[1]), (centers[i + 1][0], b[3])))
        elif centers[i + 1][0] > centers[i][0]:
            edges.append(((a[2], centers[i][1]), (b[0], centers[i + 1][1])))
        else:
            edges.append(((a[0], centers[i][1]), (b[2], centers[i + 1][1])))

    frames = []
    duration = 150
    for active in range(n):
        for tick in range(step_seconds):
            im = Image.new('RGB', (W, H), BG)
            d = ImageDraw.Draw(im)
            d.rounded_rectangle((28, 24, W - 28, 134), radius=28, fill=NAVY)
            d.text((58, 42), 'STOCKMIND  /  USER JOURNEY', font=small_bold, fill='#b9a6ff')
            d.text((58, 66), title, font=title_font, fill='white')
            d.rounded_rectangle((836, 56, 1134, 104), radius=24, fill='#192d55', outline='#435681', width=2)
            d.text((860, 68), f'STEP  {active + 1:02d}  /  {n:02d}', font=small_bold, fill='#d8ccff')
            d.text((60, 150), subtitle, font=regular, fill=MUTED)

            # Draw the journey connectors first so the cards stay crisp.
            for edge_index, (a, b) in enumerate(edges):
                completed = edge_index < active
                col = PURPLE if completed else '#c8cde0'
                arrow(d, a, b, col, 5 if completed else 3)
                if edge_index == active - 1:
                    progress = tick / max(1, step_seconds - 1)
                    px = int(a[0] + (b[0] - a[0]) * progress)
                    py = int(a[1] + (b[1] - a[1]) * progress)
                    d.ellipse((px - 15, py - 15, px + 15, py + 15), fill='#b7f6ff')
                    d.ellipse((px - 8, py - 8, px + 8, py + 8), fill='#25c4da')

            for i, (x1, y1, x2, y2) in enumerate(boxes):
                if i == active:
                    fill, outline, text_color = PURPLE, '#a68aff', 'white'
                    d.rounded_rectangle((x1 - 7, y1 - 7, x2 + 7, y2 + 7), radius=25,
                                        outline='#cabdff', width=4)
                elif i < active:
                    fill, outline, text_color = MINT_LIGHT, '#9fdfca', INK
                else:
                    fill, outline, text_color = 'white', '#d8dced', INK
                d.rounded_rectangle((x1 + 4, y1 + 6, x2 + 4, y2 + 6), radius=21, fill='#e6e4ef')
                d.rounded_rectangle((x1, y1, x2, y2), radius=21, fill=fill, outline=outline, width=3)
                bubble_color = '#ffffff' if i == active else (MINT if i < active else PURPLE_LIGHT)
                d.ellipse((x1 + 16, y1 + 17, x1 + 54, y1 + 55), fill=bubble_color)
                num_color = PURPLE if i == active or i > active else 'white'
                if i < active:
                    d.text((x1 + 26, y1 + 20), '✓', font=medium, fill='white')
                else:
                    number = str(i + 1)
                    nb = d.textbbox((0, 0), number, font=small_bold)
                    d.text((x1 + 35 - (nb[2] - nb[0]) / 2, y1 + 26), number, font=small_bold, fill=num_color)
                center_text(d, (x1 + 62, y1 + 5, x2 - 10, y2 - 4), labels[i], medium, text_color)

            note_y = 548
            d.rounded_rectangle((58, note_y, W - 58, note_y + 58), radius=19,
                                fill=AMBER_LIGHT, outline='#f5d18d', width=2)
            d.ellipse((78, note_y + 13, 110, note_y + 45), fill=AMBER)
            d.text((88, note_y + 14), '!', font=bold, fill='white')
            d.text((126, note_y + 15), note, font=regular, fill='#77541b')
            d.text((60, 622), 'StockMind  •  follow the highlighted steps', font=small_bold, fill=MUTED)
            frames.append(im.quantize(colors=128, method=Image.Quantize.MEDIANCUT))

    frames[0].save(OUT / filename, save_all=True, append_images=frames[1:], duration=duration,
                   loop=0, optimize=True, disposal=2)


login_labels = [
    ['Open StockMind'], ['Sign in or', 'create account'], ['Enter email and', 'password'],
    ['Credentials', 'verified?'], ['Choose account', 'role'], ['Open your', 'workspace']
]
login_boxes = [
    (60, 220, 340, 320), (460, 220, 740, 320), (860, 220, 1140, 320),
    (860, 390, 1140, 490), (460, 390, 740, 490), (60, 390, 340, 490)
]
make_flow('login-user-flow.gif', 'Sign in to StockMind', 'Secure access takes each account to the right workspace.',
          login_labels, login_boxes,
          'If details are invalid, retry sign-in or request a password reset.')

buyer_labels = [
    ['Sign in or', 'register'], ['Browse the', 'marketplace'], ['Choose product', 'and quantity'],
    ['Add product to', 'the cart'], ['Checkout and', 'complete payment'], ['Order', 'confirmed'],
    ['Seller prepares', 'the order'], ['Order is', 'shipped'], ['Delivered to', 'the buyer'],
    ['Receive the', 'goods']
]
buyer_boxes = [
    (38, 205, 230, 295), (268, 205, 460, 295), (498, 205, 690, 295),
    (728, 205, 920, 295), (958, 205, 1150, 295),
    (958, 390, 1150, 480), (728, 390, 920, 480), (498, 390, 690, 480),
    (268, 390, 460, 480), (38, 390, 230, 480)
]
make_flow('buyer-purchase-flow.gif', 'From marketplace to delivery',
          'The buyer journey, from choosing an offer to receiving the order.',
          buyer_labels, buyer_boxes,
          'If payment fails, review the checkout details and try again.')
