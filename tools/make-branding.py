#!/usr/bin/env python3
"""Gera o banner, o diagrama e a pré-visualização do GitHub a partir do logótipo original (Assets/logo.png).
Requer Pillow:  pip install pillow      Uso (na raiz do projeto):  python tools/make-branding.py"""
import os
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "docs", "assets")
os.makedirs(ASSETS, exist_ok=True)
NAME = "Claude Auto Continue"          # mantenha igual a AppInfo.Name (Services/AppInfo.cs)
TAGLINE = "Automatic resume & message queue for Claude Desktop"

# Cores do ícone original
NAVY = (17, 21, 28)
NAVY_2 = (34, 46, 60)
BG_1 = (24, 31, 42)
GREEN = (0, 176, 80)
GREEN_SOFT = (120, 214, 160)
TEXT = (240, 240, 240)
MUTED = (160, 172, 188)

def font(size, bold=False):
    for p in (f"/usr/share/fonts/opentype/inter/Inter-{'Bold' if bold else 'Regular'}.otf",
              f"/usr/share/fonts/opentype/inter/Inter-{'Bold' if bold else 'SemiBold'}.otf",
              "C:/Windows/Fonts/segoeuib.ttf" if bold else "C:/Windows/Fonts/segoeui.ttf"):
        if os.path.exists(p): return ImageFont.truetype(p, size)
    return ImageFont.load_default()

def lerp(a, b, t): return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))

def gradient(size, c1, c2):
    w, h = size
    g = Image.new("RGB", size)
    px = g.load()
    for y in range(h):
        for x in range(w):
            px[x, y] = lerp(c1, c2, (x / w * 0.6 + y / h * 0.4))
    return g

logo = Image.open(os.path.join(ROOT, "Assets", "logo.png")).convert("RGBA")
logo.save(os.path.join(ASSETS, "logo.png"))

def glow(img, box, color, blur):
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(layer).ellipse(box, fill=color)
    return Image.alpha_composite(img, layer.filter(ImageFilter.GaussianBlur(blur)))

def tricolor(draw, x, y, w, h):
    """Faixa com as cores da bandeira de Portugal (verde 40% / vermelho 60%)."""
    draw.rectangle([x, y, x + int(w * 0.4), y + h], fill=(4, 106, 56))
    draw.rectangle([x + int(w * 0.4), y, x + w, y + h], fill=(218, 41, 28))

def ring(base, pos, size, radius):
    ImageDraw.Draw(base).rounded_rectangle([pos[0], pos[1], pos[0] + size, pos[1] + size], radius=radius,
                                           outline=(70, 86, 106), width=2)

def shadow_paste(base, img, pos, blur=16, alpha=130):
    sh = Image.new("RGBA", base.size, (0, 0, 0, 0))
    sh.paste((0, 0, 0, alpha), (pos[0], pos[1] + 8), img.split()[3])
    base = Image.alpha_composite(base, sh.filter(ImageFilter.GaussianBlur(blur)))
    base.alpha_composite(img, pos)
    return base

# ------------------------------------------------------------------ banner
W, H = 1600, 420
bn = gradient((W, H), BG_1, NAVY_2).convert("RGBA")
bn = glow(bn, [W - 700, -300, W + 100, 480], GREEN + (46,), 110)
lg = logo.resize((250, 250), Image.LANCZOS)
bn = shadow_paste(bn, lg, (90, 85))
ring(bn, (98, 93), 234, 56)
d = ImageDraw.Draw(bn)
d.text((395, 96), NAME, font=font(98, True), fill=TEXT)
d.text((400, 222), TAGLINE, font=font(36), fill=MUTED)
chips = Image.new("RGBA", (W, H), (0, 0, 0, 0))
cd = ImageDraw.Draw(chips)
x = 400
for chip in ("Windows 10/11", ".NET 10", "22 languages", "100% local"):
    f = font(25, True)
    tw = cd.textlength(chip, font=f)
    cd.rounded_rectangle([x, 296, x + tw + 44, 346], radius=25, fill=(255, 255, 255, 14), outline=GREEN + (255,), width=2)
    cd.text((x + 22, 308), chip, font=f, fill=(222, 244, 232, 255))
    x += tw + 44 + 16
bn = Image.alpha_composite(bn, chips)
tricolor(ImageDraw.Draw(bn), 0, H - 8, W, 8)
bn.convert("RGB").save(os.path.join(ASSETS, "banner.png"), optimize=True)

# ------------------------------------------------------------------ diagrama "how it works"
W, H = 1600, 470
im = Image.new("RGB", (W, H), BG_1)
d = ImageDraw.Draw(im)
d.text((60, 36), "How it works", font=font(44, True), fill=TEXT)
steps = [
    ("1", "Monitor", "Checks Claude every\n30–120 seconds"),
    ("2", "Limit detected", "Reads the limit and\nthe reset time"),
    ("3", "Wait for reset", "Live countdown plus\nyour chosen delay"),
    ("4", "Resume", "Safe click on\nContinue / Try again"),
    ("5", "Send the queue", "Sends messages one\nby one, no duplicates"),
]
cw, ch_, gap, y0 = 272, 280, 38, 112
x0 = (W - (cw * 5 + gap * 4)) // 2
for i, (n, title, body) in enumerate(steps):
    x = x0 + i * (cw + gap)
    d.rounded_rectangle([x, y0, x + cw, y0 + ch_], radius=18, fill=GREEN)
    d.rounded_rectangle([x, y0 + 6, x + cw, y0 + ch_], radius=18, fill=NAVY_2, outline=(58, 70, 86), width=2)
    cx, cy = x + 52, y0 + 70
    d.ellipse([cx - 28, cy - 28, cx + 28, cy + 28], fill=GREEN)
    nb = d.textbbox((0, 0), n, font=font(32, True))
    d.text((cx - (nb[2] - nb[0]) / 2 - nb[0], cy - (nb[3] - nb[1]) / 2 - nb[1]), n, font=font(32, True), fill="white")
    d.text((x + 26, y0 + 122), title, font=font(29, True), fill=TEXT)
    d.multiline_text((x + 26, y0 + 172), body, font=font(21), fill=MUTED, spacing=8)
    if i < 4:
        ax, ay = x + cw + 7, y0 + ch_ // 2
        d.polygon([(ax, ay - 13), (ax + 24, ay), (ax, ay + 13)], fill=GREEN)
d.text((60, H - 56), "Uncertain sends are never repeated automatically — you confirm them.", font=font(24), fill=MUTED)
tricolor(d, 0, H - 8, W, 8)
im.save(os.path.join(ASSETS, "how-it-works.png"), optimize=True)

# ------------------------------------------------------------------ pré-visualização GitHub (1280x640)
SW, SH = 1280, 640
sp = gradient((SW, SH), BG_1, NAVY_2).convert("RGBA")
sp = glow(sp, [SW - 620, -260, SW + 120, 500], GREEN + (50,), 100)
sp = shadow_paste(sp, logo.resize((280, 280), Image.LANCZOS), (110, 130))
ring(sp, (120, 140), 262, 62)
sd = ImageDraw.Draw(sp)
sd.text((450, 150), "Claude Auto", font=font(104, True), fill=TEXT)
sd.text((450, 262), "Continue", font=font(104, True), fill=GREEN)
sd.text((454, 410), "Automatic resume & message queue for Claude Desktop", font=font(32), fill=MUTED)
sd.text((454, 470), "Windows  ·  22 languages  ·  100% local", font=font(28, True), fill=GREEN_SOFT)
tricolor(sd, 0, SH - 10, SW, 10)
sp.convert("RGB").save(os.path.join(ASSETS, "social-preview.png"), optimize=True)
print("OK:", sorted(os.listdir(ASSETS)))
