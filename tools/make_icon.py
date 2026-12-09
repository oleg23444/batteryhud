"""Малює іконку програми: python3 tools/make_icon.py → src/BatteryHud.App/app.ico"""
from PIL import Image, ImageDraw, ImageFilter

S = 1024

def gradient(c1, c2):
    g = Image.linear_gradient('L').resize((S * 2, S * 2)).rotate(45).crop((S // 2, S // 2, S // 2 + S, S // 2 + S))
    return Image.composite(Image.new('RGBA', (S, S), c2), Image.new('RGBA', (S, S), c1), g)

def rounded(box, r):
    m = Image.new('L', (S, S), 0)
    ImageDraw.Draw(m).rounded_rectangle(box, r, fill=255)
    return m

img = Image.new('RGBA', (S, S), (0, 0, 0, 0))
tile = rounded((32, 32, S - 32, S - 32), 228)
img.paste(gradient((42, 46, 68, 255), (12, 13, 22, 255)), (0, 0), tile)

# кільце заряду на три чверті
def ring(start, end, width=76):
    m = Image.new('L', (S, S), 0)
    d = ImageDraw.Draw(m)
    box = (162, 162, S - 162, S - 162)
    d.arc(box, start, end, fill=255, width=width)
    import math
    r = (box[2] - box[0]) / 2 - width / 2
    for a in (start, end):
        x, y = S / 2 + r * math.cos(math.radians(a)), S / 2 + r * math.sin(math.radians(a))
        d.ellipse((x - width / 2, y - width / 2, x + width / 2, y + width / 2), fill=255)
    return m

track = Image.new('L', (S, S), 0)
ImageDraw.Draw(track).arc((162, 162, S - 162, S - 162), 0, 360, fill=34, width=76)
img.alpha_composite(Image.composite(Image.new('RGBA', (S, S), (255, 255, 255, 255)), Image.new('RGBA', (S, S), (255, 255, 255, 0)), track))

arc = ring(-90, 190)
color = gradient((79, 240, 168, 255), (25, 198, 216, 255))
glow = Image.new('RGBA', (S, S), (0, 0, 0, 0))
glow.paste(color, (0, 0), arc.filter(ImageFilter.GaussianBlur(26)).point(lambda v: int(v * 0.55)))
img.alpha_composite(glow)
img.paste(color, (0, 0), arc)

# блискавка в центрі
bolt = Image.new('L', (S, S), 0)
ImageDraw.Draw(bolt).polygon([(566, 292), (386, 548), (498, 548), (456, 736), (640, 470), (524, 470)], fill=255)
img.paste(Image.new('RGBA', (S, S), (255, 255, 255, 255)), (0, 0), bolt)

big = img.resize((256, 256), Image.LANCZOS)
big.save('src/BatteryHud.App/app.ico', sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)])
img.resize((512, 512), Image.LANCZOS).save('tools/icon.png')
