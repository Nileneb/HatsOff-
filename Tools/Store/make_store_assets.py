"""Store-Grafiken für Play/App Store: Icon, Feature-Grafik, Screenshots mit Überschrift.
Aufruf:  python Tools/Store/make_store_assets.py   (braucht Pillow + ffmpeg; Rohmaterial aus Promo/raw/take1)
Ausgabe: Docs/store/  und  Assets/Art/AppIcon.png (1024², ohne Alpha – App-Store-tauglich)
"""
import math, os, random, subprocess, tempfile
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
FONT = os.path.join(ROOT, "Tools", "Promo", "fonts", "Anton-Regular.ttf")
RAW = os.path.join(ROOT, "Promo", "raw", "take1")
OUT = os.path.join(ROOT, "Docs", "store")
ORANGE = (255, 120, 20)
GOLD = (255, 210, 120)
VOID_TOP, VOID_BOT = (26, 12, 48), (3, 3, 10)


def font(size):
    return ImageFont.truetype(FONT, size)


def glow_text(lines, size, width, fill=(255, 255, 255), glow=ORANGE, stroke=6, glow_radius=18, spacing=0.05, align="center"):
    f = font(size)
    lh = int(size * (1 + spacing))
    pad = glow_radius * 3
    h = lh * len(lines) + pad * 2

    def mask(with_stroke):
        m = Image.new("L", (width, h), 0)
        d = ImageDraw.Draw(m)
        y = pad
        for l in lines:
            tw = d.textlength(l, font=f)
            x = (width - tw) / 2 if align == "center" else pad
            if with_stroke:
                d.text((x, y), l, font=f, fill=255, stroke_width=stroke, stroke_fill=255)
            else:
                d.text((x, y), l, font=f, fill=255)
            y += lh
        return m

    outer, inner = mask(True), mask(False)
    img = Image.new("RGBA", (width, h), (0, 0, 0, 0))
    gl = Image.new("RGBA", img.size, glow + (0,))
    gl.putalpha(outer.filter(ImageFilter.GaussianBlur(glow_radius)).point(lambda v: min(255, int(v * 1.6))))
    img = Image.alpha_composite(img, gl)
    ol = Image.new("RGBA", img.size, (20, 6, 0, 0)); ol.putalpha(outer)
    img = Image.alpha_composite(img, ol)
    fl = Image.new("RGBA", img.size, fill + (0,)); fl.putalpha(inner)
    return Image.alpha_composite(img, fl)


def void_bg(w, h, seed=1, embers=True):
    img = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(img)
    for y in range(h):
        k = y / h
        d.line([(0, y), (w, y)], fill=tuple(int(a * (1 - k) + b * k) for a, b in zip(VOID_TOP, VOID_BOT)))
    img = img.convert("RGBA")
    rnd = random.Random(seed)
    d = ImageDraw.Draw(img)
    for _ in range(int(w * h / 4000)):
        d.point((rnd.randrange(w), rnd.randrange(h)), fill=(255, 255, 255, rnd.randint(60, 200)))
    if embers:
        g = Image.new("L", (w, h), 0)
        ImageDraw.Draw(g).ellipse((-w * 0.3, h * 0.7, w * 1.3, h * 1.5), fill=200)
        gl = Image.new("RGBA", (w, h), (255, 90, 10, 0))
        gl.putalpha(g.filter(ImageFilter.GaussianBlur(w / 7)).point(lambda v: int(v * 0.55)))
        img = Image.alpha_composite(img, gl)
    return img


def fire_ring(size, cx, cy, r, width):
    """Leuchtender Feuerring wie die Faust-Explosion im Spiel."""
    layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    for blur, col, wmul in ((size / 18, (255, 70, 0), 2.6), (size / 50, (255, 140, 20), 1.4), (size / 200, (255, 235, 170), 0.5)):
        m = Image.new("L", (size, size), 0)
        w = width * wmul
        ImageDraw.Draw(m).ellipse((cx - r, cy - r, cx + r, cy + r), outline=255, width=int(w))
        c = Image.new("RGBA", (size, size), col + (0,))
        c.putalpha(m.filter(ImageFilter.GaussianBlur(blur)).point(lambda v: min(255, int(v * 1.8))))
        layer = Image.alpha_composite(layer, c)
    return layer


def top_hat(size, cx, cy, s, angle):
    """Zylinder („Hut ab!“) als Silhouette mit goldener Kante, gedreht."""
    hat = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(hat)
    body = (22, 14, 30)
    # Krempe
    d.ellipse((cx - 0.62 * s, cy + 0.18 * s, cx + 0.62 * s, cy + 0.42 * s), fill=body, outline=GOLD, width=int(s * 0.03))
    # Krone
    d.rounded_rectangle((cx - 0.38 * s, cy - 0.62 * s, cx + 0.38 * s, cy + 0.3 * s), int(s * 0.06), fill=body, outline=GOLD, width=int(s * 0.03))
    d.ellipse((cx - 0.38 * s, cy - 0.7 * s, cx + 0.38 * s, cy - 0.54 * s), fill=(40, 26, 52), outline=GOLD, width=int(s * 0.03))
    # Hutband
    d.rectangle((cx - 0.365 * s, cy + 0.05 * s, cx + 0.365 * s, cy + 0.19 * s), fill=ORANGE)
    hat = hat.rotate(angle, resample=Image.BICUBIC, center=(cx, cy))
    glow = Image.new("RGBA", hat.size, (255, 120, 20, 0))
    glow.putalpha(hat.split()[3].filter(ImageFilter.GaussianBlur(s * 0.06)).point(lambda v: int(v * 0.8)))
    return Image.alpha_composite(glow, hat)


def make_icon():
    S = 1024
    img = void_bg(S, S, seed=7, embers=False)
    img = Image.alpha_composite(img, fire_ring(S, S / 2, S * 0.56, S * 0.36, S * 0.035))
    img = Image.alpha_composite(img, top_hat(S, S / 2, S * 0.5, S * 0.62, 14))
    icon = img.convert("RGB")
    os.makedirs(os.path.join(ROOT, "Assets", "Art"), exist_ok=True)
    icon.save(os.path.join(ROOT, "Assets", "Art", "AppIcon.png"))
    icon.resize((512, 512), Image.LANCZOS).save(os.path.join(OUT, "icon_512.png"))


def frame(src, t, crop_y=210):
    with tempfile.TemporaryDirectory() as td:
        p = os.path.join(td, "f.png")
        subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-ss", str(t), "-i", os.path.join(RAW, src),
                        "-frames:v", "1", "-vf", f"crop=1080:1920:0:{crop_y}", p], check=True)
        return Image.open(p).convert("RGBA")


def make_feature():
    W, H = 1024, 500
    bg = frame("chunk_01.mp4", 57.9).resize((1024, 1820), Image.LANCZOS).crop((0, 760, 1024, 1260))
    bg = bg.filter(ImageFilter.GaussianBlur(2))
    shade = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    m = Image.linear_gradient("L").rotate(90, expand=True).resize((W, H))  # links dunkel → rechts hell
    shade = Image.new("RGBA", (W, H), (8, 4, 18, 0)); shade.putalpha(m.point(lambda v: int(60 + v * 0.7)))
    img = Image.alpha_composite(bg, shade)
    title = glow_text(["HUT AB!"], 150, 620, glow_radius=22, stroke=8)
    img.alpha_composite(title, (0, 40))
    sub = glow_text(["DEINE HAND", "STEUERT DIE ZEIT"], 54, 620, fill=GOLD, glow=(255, 80, 0), glow_radius=10, stroke=3)
    img.alpha_composite(sub, (0, 250))
    img.convert("RGB").save(os.path.join(OUT, "feature_1024x500.png"))


SHOTS = [  # (Quelle, Zeit, DE-Überschrift, EN-Überschrift)
    ("chunk_01.mp4", 57.9, ["FAUST", "= FEUERRING"], ["FIST", "= RING OF FIRE"]),
    ("chunk_00.mp4", 116.0, ["HAND WEG", "= ZEIT STEHT"], ["HAND OUT", "= TIME STOPS"]),
    ("chunk_00.mp4", 144.4, ["WISCH SIE", "VOM TISCH"], ["SWIPE THEM", "OFF THE TABLE"]),
    ("chunk_00.mp4", 161.6, ["VERTEIDIGE", "DEINE BASIS"], ["DEFEND", "YOUR BASE"]),
    ("chunk_00.mp4", 162.6, ["DEIN TISCH", "WIRD ZUR FESTUNG"], ["YOUR TABLE", "BECOMES A FORTRESS"]),
]


def make_screenshots():
    for i, (src, t, de, en) in enumerate(SHOTS, 1):
        base = frame(src, t)
        for lang, lines in (("de", de), ("en", en)):
            img = base.copy()
            veil = Image.new("L", img.size, 0)
            ImageDraw.Draw(veil).rectangle((0, 0, 1080, 560), fill=240)
            veil = veil.filter(ImageFilter.GaussianBlur(70))
            dark = Image.new("RGBA", img.size, (8, 4, 18, 0)); dark.putalpha(veil)
            img = Image.alpha_composite(img, dark)
            txt = glow_text(lines, 130, 1080)
            img.alpha_composite(txt, (0, 290 - txt.height // 2))
            img.convert("RGB").save(os.path.join(OUT, f"screenshot_{lang}_{i}.png"))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    make_icon()
    make_feature()
    make_screenshots()
    print("ok", OUT)
