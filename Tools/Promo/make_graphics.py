"""Text-Overlays (transparente PNGs) und Endkarte für das Werbevideo. Pillow + qrcode.
Aufruf: python make_graphics.py <ausgabeordner>"""
import math, random, sys, os
from PIL import Image, ImageDraw, ImageFilter, ImageFont
import qrcode

OUT = sys.argv[1] if len(sys.argv) > 1 else "Promo/work/gfx"
os.makedirs(OUT, exist_ok=True)
HERE = os.path.dirname(os.path.abspath(__file__))
FONT = os.path.join(HERE, "fonts", "Anton-Regular.ttf")
W, H = 1080, 1920
BETA_URL = "https://play.google.com/apps/testing/games.linn.hutab"
ORANGE = (255, 120, 20)
GOLD = (255, 210, 120)


def font(size):
    return ImageFont.truetype(FONT, size)


def glow_text(lines, size, fill=(255, 255, 255), glow=ORANGE, stroke=6, glow_radius=18, spacing=0.05, tracking=0):
    """Mehrzeiliger, zentrierter Text mit dunkler Kontur und orangem Glühen, auf transparentem Bild W×?"""
    f = font(size)
    heights = [f.getbbox(l)[3] - f.getbbox(l)[1] for l in lines]
    lh = int(size * (1 + spacing))
    pad = glow_radius * 3
    img_h = lh * len(lines) + pad * 2
    base = Image.new("RGBA", (W, img_h), (0, 0, 0, 0))
    mask = Image.new("L", (W, img_h), 0)
    d = ImageDraw.Draw(mask)
    y = pad
    for l in lines:
        tw = d.textlength(l, font=f)
        d.text(((W - tw) / 2, y), l, font=f, fill=255, stroke_width=stroke, stroke_fill=255)
        y += lh
    g = mask.filter(ImageFilter.GaussianBlur(glow_radius))
    glow_layer = Image.new("RGBA", base.size, glow + (0,))
    glow_layer.putalpha(g.point(lambda v: min(255, int(v * 1.6))))
    base = Image.alpha_composite(base, glow_layer)
    # dunkle Kontur
    outline = Image.new("RGBA", base.size, (20, 6, 0, 0))
    outline.putalpha(mask)
    base = Image.alpha_composite(base, outline)
    # Füllung
    fill_mask = Image.new("L", base.size, 0)
    d2 = ImageDraw.Draw(fill_mask)
    y = pad
    for l in lines:
        tw = d2.textlength(l, font=f)
        d2.text(((W - tw) / 2, y), l, font=f, fill=255)
        y += lh
    fl = Image.new("RGBA", base.size, fill + (0,))
    fl.putalpha(fill_mask)
    base = Image.alpha_composite(base, fl)
    return base


def save_overlay(name, lines, size, y_center, **kw):
    """Vollbild-PNG (W×H) mit dem Text, mittig bei y_center."""
    t = glow_text(lines, size, **kw)
    full = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    # Dunkler, weicher Schleier hinter dem Titel – überdeckt Spiel-Hinweise an derselben Stelle.
    veil = Image.new("L", (W, H), 0)
    hh = t.height * 0.5 + 90
    ImageDraw.Draw(veil).rounded_rectangle((60, y_center - hh, W - 60, y_center + hh), 80, fill=235)
    veil = veil.filter(ImageFilter.GaussianBlur(45))
    dark = Image.new("RGBA", (W, H), (8, 4, 18, 0))
    dark.putalpha(veil)
    full = Image.alpha_composite(full, dark)
    full.alpha_composite(t, (0, int(y_center - t.height / 2)))
    full.save(os.path.join(OUT, name + ".png"))


# Safe Zone: oben ~220 px, unten ~380 px frei (TikTok/Reels-UI). Text im oberen Drittel.
save_overlay("t_table", ["DEIN TISCH", "WIRD ZUR FESTUNG"], 115, 480)
save_overlay("t_freeze1", ["HAND WEG?"], 150, 500)
save_overlay("t_freeze2", ["= ZEIT STEHT"], 150, 500, glow=(90, 170, 255))
save_overlay("t_freeze3", ["HAND REIN", "= ZEIT LÄUFT"], 130, 500)
save_overlay("t_fist", ["FAUST", "= FEUERRING"], 140, 460)
save_overlay("t_defend", ["VERTEIDIGE", "DEINE BASIS"], 120, 460)
save_overlay("t_bumper", ["DEINE HAND", "STEUERT DIE ZEIT"], 120, 480)


def end_card(name, seed=3):
    rnd = random.Random(seed)
    img = Image.new("RGB", (W, H), (0, 0, 0))
    px = img.load()
    # Leere: dunkles Violett → Schwarz, wie im Spiel.
    for y in range(H):
        k = y / H
        c = (int(26 * (1 - k) + 3 * k), int(12 * (1 - k) + 3 * k), int(48 * (1 - k) + 10 * k))
        for x in range(W):
            px[x, y] = c
    img = img.convert("RGBA")
    # Glut von unten.
    glow = Image.new("L", (W, H), 0)
    gd = ImageDraw.Draw(glow)
    gd.ellipse((-300, H - 520, W + 300, H + 520), fill=200)
    glow = glow.filter(ImageFilter.GaussianBlur(160))
    gl = Image.new("RGBA", (W, H), (255, 90, 10, 0))
    gl.putalpha(glow.point(lambda v: int(v * 0.55)))
    img = Image.alpha_composite(img, gl)
    # Sterne + Funken.
    d = ImageDraw.Draw(img)
    for _ in range(260):
        x, y = rnd.randrange(W), rnd.randrange(H)
        a = rnd.randint(60, 200)
        d.point((x, y), fill=(255, 255, 255, a))
    sp = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sd = ImageDraw.Draw(sp)
    for _ in range(90):
        x = rnd.randrange(W); y = rnd.randrange(int(H * 0.45), H)
        r = rnd.uniform(1.5, 4.5)
        sd.ellipse((x - r, y - r, x + r, y + r), fill=(255, rnd.randint(140, 210), 60, rnd.randint(120, 255)))
    img = Image.alpha_composite(img, sp.filter(ImageFilter.GaussianBlur(1.2)))
    img = Image.alpha_composite(img, sp)

    title = glow_text(["HUT AB!"], 260, glow=ORANGE, glow_radius=30, stroke=10)
    img.alpha_composite(title, (0, 300 - title.height // 2))
    sub = glow_text(["DEINE HAND STEUERT DIE ZEIT"], 62, glow=ORANGE, glow_radius=10, stroke=3)
    img.alpha_composite(sub, (0, 520 - sub.height // 2))
    cta = glow_text(["JETZT BETA TESTEN"], 118, fill=GOLD, glow=(255, 80, 0), glow_radius=22, stroke=6)
    img.alpha_composite(cta, (0, 680 - cta.height // 2))

    # QR-Code in heller Karte.
    qr = qrcode.QRCode(error_correction=qrcode.constants.ERROR_CORRECT_M, box_size=12, border=2)
    qr.add_data(BETA_URL)
    qr.make(fit=True)
    q = qr.make_image(fill_color=(15, 8, 25), back_color=(255, 248, 235)).convert("RGBA")
    q = q.resize((640, 640), Image.NEAREST)
    card = Image.new("RGBA", (700, 700), (0, 0, 0, 0))
    cd = ImageDraw.Draw(card)
    cd.rounded_rectangle((0, 0, 699, 699), 44, fill=(255, 248, 235, 255))
    card.alpha_composite(q, (30, 30))
    shadow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sh = Image.new("L", (W, H), 0)
    ImageDraw.Draw(sh).rounded_rectangle(((W - 700) // 2, 770, (W + 700) // 2, 1470), 44, fill=255)
    sh = sh.filter(ImageFilter.GaussianBlur(30))
    shadow = Image.new("RGBA", (W, H), (255, 110, 20, 0)); shadow.putalpha(sh.point(lambda v: int(v * 0.8)))
    img = Image.alpha_composite(img, shadow)
    img.alpha_composite(card, ((W - 700) // 2, 770))
    link = glow_text(["LINK IN BIO · ANDROID · AR"], 64, glow=(0, 0, 0), glow_radius=8, stroke=2)
    img.alpha_composite(link, (0, 1515 - link.height // 2))
    img.convert("RGB").save(os.path.join(OUT, name + ".png"))


end_card("endcard")
print("ok", OUT)
