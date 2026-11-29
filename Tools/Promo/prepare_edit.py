"""Werbevideo vorbereiten: schneidet die Clips (ffmpeg: 9:16-Ausschnitt, Tempo, Farblook, Wackeln) und schreibt
eine Timeline-JSON, die build_edit.py in Blender zusammensetzt.

Aufruf (aus dem Projektordner):  python3 Tools/Promo/prepare_edit.py [reel|bumper|all]
Eingaben: Promo/work/cfr/c00.mp4, c01.mp4 (30 fps CFR), Promo/raw/take1/events.tsv, Promo/work/gfx/*.png
Ausgaben: Promo/work/clips/<cut>_NN.mp4, Promo/work/<cut>_timeline.json
"""
import json, os, subprocess, sys, glob, random

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
WORK = os.path.join(ROOT, "Promo", "work")
CFR = os.path.join(WORK, "cfr")
GFX = os.path.join(WORK, "gfx")
CLIPS = os.path.join(WORK, "clips")
PACK = os.path.join(ROOT, "Assets", "RPG Magic Sound Effects Pack 3 [ELEMENTAL]")
MUSIC = os.path.join(ROOT, "Assets", "Resources", "Audio", "music_main.wav")
FPS = 30
BEAT = 0.5  # 120 BPM

# Log-Zeitstempel laufen dem Bild leicht hinterher (gemessen an den Explosionen/Freeze-Frames).
EVENT_OFFSET = {"c00": -0.38, "c01": -0.18}


def sfx(name):
    hits = glob.glob(os.path.join(glob.escape(PACK), "**", "RPG3_" + name + ".wav"), recursive=True)
    if not hits:
        raise SystemExit(f"Sound fehlt: {name}")
    return hits[0]


SND = {
    "explosion": sfx("FireMagicEpic_MeteorImpact02_P1_ImpactWithTone"),
    "explosion2": sfx("FireMagic_Explosion01v2_withTone"),
    "kill": [sfx(f"GenericPunch_Impact0{i}") for i in (1, 2, 3)] + [sfx("Magic2_LightImpact01"), sfx("Magic2_LightImpact03")],
    "whoosh": [sfx(f"Magic_LowWhoosh0{i}") for i in (1, 2, 3, 4)],
    "subtle": [sfx(f"Generic_SubtleWhoosh0{i}") for i in (1, 2, 3, 4)],
    "freeze": sfx("IceMagic_FreezeShort01"),
    "resume": sfx("FireMagic_Cast03v2_Short"),
    "alarm": sfx("DarkMagic3_HeavyImpact01"),
    "board": sfx("Magic_BoulderImpact01"),
    "end_hit": sfx("FireMagicEpic_Impact01"),
    "shimmer": sfx("MagicShimmer_Cast01"),
    "riser": sfx("Magic_Charge01v2_Medium"),
}


def load_events():
    ev = []
    with open(os.path.join(ROOT, "Promo", "raw", "take1", "events.tsv")) as f:
        next(f)
        for line in f:
            c, t, e = line.rstrip("\n").split("\t")
            ch = "c" + c.split("_")[1][:2]
            ev.append((ch, float(t) + EVENT_OFFSET.get(ch, 0.0), e))
    return ev


EVENTS = load_events()


class Clip:
    """Ein Schnitt-Clip: Quelle, Segmente (src_in, src_out, tempo), Ausschnitt-Versatz, Farblook, Wackeln."""

    def __init__(self, src, segments, crop=0, grade=None, shake=None, sfx_events=True, label="", punch=None):
        self.src, self.segments, self.crop = src, segments, crop
        self.grade = grade or []      # [(t_von, t_bis, "freeze")] in Clip-Zeit (s)
        self.shake = shake or []      # [(t, stärke)] in Clip-Zeit
        self.sfx_events = sfx_events
        self.label = label
        self.punch = punch or []      # [(t_von, t_bis, skalierung)] Punch-in (Blender-Transform)

    @property
    def duration(self):
        return sum((b - a) / s for a, b, s in self.segments)

    def to_clip_time(self, src_t):
        """Quellzeit → Clip-Zeit (None, wenn außerhalb)."""
        acc = 0.0
        for a, b, s in self.segments:
            if a <= src_t < b:
                return acc + (src_t - a) / s
            acc += (b - a) / s
        return None


def render_clip(clip, path):
    parts = []
    inputs = []
    for i, (a, b, s) in enumerate(clip.segments):
        inputs += ["-ss", f"{a:.3f}", "-t", f"{b - a:.3f}", "-i", os.path.join(CFR, clip.src + ".mp4")]
        speed = f"setpts=(PTS-STARTPTS)/{s}"
        # Zeitlupe: Bewegungsinterpolation statt Standbild-Doppelungen.
        interp = ",minterpolate=fps=30:mi_mode=blend" if s < 0.99 else ""
        parts.append(f"[{i}:v]{speed}{interp},fps={FPS},setsar=1[s{i}]")
    n = len(clip.segments)
    chain = ";".join(parts) + ";" + "".join(f"[s{i}]" for i in range(n)) + f"concat=n={n}:v=1:a=0[cat]"
    # 9:16-Ausschnitt (+ Reserve fürs Wackeln: 8 % größer skaliert).
    y0 = 210 + clip.crop
    post = [f"crop=1080:1920:0:{y0}"]
    if clip.shake:
        terms = []
        for t, amp in clip.shake:
            terms.append(f"{amp}*exp(-(t-{t:.3f})*9)*gte(t,{t:.3f})")
        a = "+".join(terms)
        post = [f"crop=1080:1920:0:{y0}", "scale=1166:2074",
                f"crop=1080:1920:'43+({a})*sin(t*83)':'77+({a})*cos(t*67)'"]
    for (t0, t1, kind) in clip.grade:
        if kind == "freeze":
            en = f"between(t,{t0:.3f},{t1:.3f})"
            post.append(f"hue=s=0:enable='{en}'")
            post.append(f"colorbalance=bs=0.30:bm=0.14:rs=-0.10:enable='{en}'")
            post.append(f"eq=brightness=-0.03:contrast=1.08:enable='{en}'")
    # Leichter Look für alle: etwas mehr Kontrast/Sättigung, Vignette.
    post.append("eq=contrast=1.06:saturation=1.12")
    post.append("vignette=angle=PI/7")
    chain += f";[cat]{','.join(post)},format=yuv420p[out]"
    cmd = ["ffmpeg", "-v", "error", "-y", *inputs, "-filter_complex", chain, "-map", "[out]",
           "-t", f"{clip.duration:.3f}", "-c:v", "libx264", "-preset", "slow", "-crf", "14", "-g", "15", "-an", path]
    subprocess.run(cmd, check=True)


def kill_sfx_for(clip, start, rnd):
    """Spiel-Ereignisse im Clip → Soundeffekte (Treffer)."""
    out = []
    if not clip.sfx_events:
        return out
    lo = clip.segments[0][0]
    hi = clip.segments[-1][1]
    last = -1
    for ch, t, e in EVENTS:
        if ch != clip.src or not (lo <= t < hi):
            continue
        ct = clip.to_clip_time(t)
        if ct is None or ct - last < 0.12:
            continue
        if e in ("enemy_death", "enemy_hit"):
            out.append({"t": start + ct, "file": rnd.choice(SND["kill"]), "vol": 0.55})
            last = ct
        elif e == "base_hit":
            out.append({"t": start + ct, "file": SND["alarm"], "vol": 0.45})
            last = ct
    return out


def build(cut):
    rnd = random.Random(7)
    T = []          # Video-Clips
    overlays = []   # Text-PNGs
    flashes = []    # Weißblitze
    sounds = []     # Soundeffekte
    freeze_muffle = []  # Musik dumpf (Zeitbereiche)

    def add(clip, at):
        T.append((clip, at))
        sounds.extend(kill_sfx_for(clip, at, rnd))
        return at + clip.duration

    def text(name, t0, t1, pop=True):
        overlays.append({"file": os.path.join(GFX, name + ".png"), "t0": t0, "t1": t1, "pop": pop})

    def hook_shot(t):
        hook = Clip("c01", [(57.40, 57.68, 1.0), (57.68, 58.29, 0.5)], shake=[(0.30, 26)], sfx_events=False, label="hook")
        sounds.append({"t": t + 0.02, "file": SND["riser"], "vol": 0.35})
        sounds.append({"t": t + 0.28, "file": SND["explosion"], "vol": 1.0})
        flashes.append({"t": t + 0.28, "len": 0.2, "strength": 0.85})
        return add(hook, t)

    if cut == "reel":
        # 0,0–1,5 Hook: Faust-Feuerring (Zeitlupe), Kernsatz sofort sichtbar.
        text("t_bumper", 0.0, 1.5)
        t = hook_shot(0.0)
        # 1,5–2,5 AR: echte Hand auf echtem Tisch (halbe Geschwindigkeit) – der einzige "echte" Moment.
        sounds.append({"t": t, "file": rnd.choice(SND["whoosh"]), "vol": 0.5})
        text("t_table", t, t + 1.0)
        t = add(Clip("c01", [(132.10, 132.60, 0.5)], crop=-100, sfx_events=False, label="ar_hand"), t)
        # 2,5–6,0 Mechanik: Hand weg → Zeit steht (Punch-in, kalt) → Hand rein → Zeit läuft.
        fr = Clip("c00", [(113.80, 117.30, 1.0)], grade=[(1.22, 2.60, "freeze")], label="freeze",
                  punch=[(1.22, 2.60, 1.15)])
        sounds.append({"t": t + 1.20, "file": SND["freeze"], "vol": 0.8})
        sounds.append({"t": t + 2.60, "file": SND["resume"], "vol": 0.8})
        freeze_muffle.append((t + 1.20, t + 2.60))
        text("t_freeze1", t + 0.05, t + 1.16)
        text("t_freeze2", t + 1.12, t + 2.60)
        text("t_freeze3", t + 2.60, t + 3.50)
        t = add(fr, t)                                             # → 6,0
        # 6,0–12,5 Montage im Takt, endet an der Basis.
        montage = [
            Clip("c00", [(70.55, 71.25, 1.0)], label="multikill"),
            Clip("c00", [(148.00, 149.00, 1.0)], crop=100, label="flick"),
            Clip("c00", [(40.45, 40.95, 1.0)], label="streak"),
            Clip("c00", [(37.30, 37.80, 1.0)], label="orbkill"),
            Clip("c00", [(131.95, 132.12, 1.0), (132.12, 132.535, 0.5)], crop=150, shake=[(0.17, 22)], sfx_events=False, label="explosion2"),
            Clip("c00", [(144.15, 144.65, 1.0)], crop=-100, label="edge"),
            Clip("c01", [(137.80, 138.60, 1.0)], crop=-50, label="swarm"),
            Clip("c00", [(161.20, 162.20, 1.0)], label="nearmiss"),
            Clip("c00", [(162.40, 162.90, 1.0)], crop=-100, label="pitkills"),
        ]
        for i, c in enumerate(montage):
            if c.label == "explosion2":
                sounds.append({"t": t + 0.17, "file": SND["explosion2"], "vol": 0.9})
                flashes.append({"t": t + 0.17, "len": 0.12, "strength": 0.6})
                text("t_fist", t, t + 1.2)
            if c.label == "nearmiss":
                sounds.append({"t": t, "file": SND["alarm"], "vol": 0.6})
                text("t_defend", t, t + 1.5)
            if i > 0:
                sounds.append({"t": t, "file": rnd.choice(SND["subtle"]), "vol": 0.35})
            t = add(c, t)
        end_at = t
        end_len = 3.5
    else:  # bumper, 6 s: Hook → Kill → Zeitstopp → Endkarte
        t = hook_shot(0.0)
        text("t_bumper", 0.0, 1.5)
        t = add(Clip("c00", [(70.55, 71.25, 1.0)], label="multikill"), t)
        fr = Clip("c00", [(122.30, 123.30, 1.0)], grade=[(0.0, 0.85, "freeze")], label="freeze", punch=[(0.0, 0.85, 1.12)])
        sounds.append({"t": t, "file": SND["freeze"], "vol": 0.8})
        sounds.append({"t": t + 0.85, "file": SND["resume"], "vol": 0.8})
        freeze_muffle.append((t, t + 0.85))
        text("t_freeze2", t, t + 0.85)
        t = add(fr, t)
        end_at = t
        end_len = 6.0 - t

    # Endkarte.
    sounds.append({"t": end_at, "file": SND["end_hit"], "vol": 0.9})
    sounds.append({"t": end_at + 0.15, "file": SND["shimmer"], "vol": 0.5})
    flashes.append({"t": end_at, "len": 0.15, "strength": 0.9})
    total = end_at + end_len

    os.makedirs(CLIPS, exist_ok=True)
    clips_json = []
    for i, (c, at) in enumerate(T):
        p = os.path.join(CLIPS, f"{cut}_{i:02d}_{c.label}.mp4")
        print(f"  {cut} {i:02d} {c.label:<11} {at:5.2f}s +{c.duration:.2f}s", flush=True)
        render_clip(c, p)
        clips_json.append({"file": p, "t": at, "dur": c.duration, "punch": c.punch})

    tl = {
        "cut": cut, "fps": FPS, "total": total,
        "clips": clips_json,
        "endcard": {"file": os.path.join(GFX, "endcard.png"), "t": end_at, "dur": end_len},
        "overlays": overlays, "flashes": flashes, "sounds": sounds,
        "music": {"file": MUSIC, "muffled": os.path.join(WORK, "music_muffled.wav"), "muffle": freeze_muffle, "vol": 0.55},
        "out": os.path.join(ROOT, "Promo", "out", f"hutab_{cut}.mp4"),
        "blend": os.path.join(ROOT, "Promo", "out", f"hutab_{cut}.blend"),
    }
    with open(os.path.join(WORK, f"{cut}_timeline.json"), "w") as f:
        json.dump(tl, f, indent=1)
    print(f"{cut}: {total:.2f} s, {len(T)} Clips, {len(sounds)} Sounds")


if __name__ == "__main__":
    os.makedirs(os.path.join(ROOT, "Promo", "out"), exist_ok=True)
    muff = os.path.join(WORK, "music_muffled.wav")
    if not os.path.exists(muff):
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", MUSIC, "-af", "lowpass=f=700,lowpass=f=700,volume=0.8", muff], check=True)
    which = sys.argv[1] if len(sys.argv) > 1 else "all"
    for cut in (["reel", "bumper"] if which == "all" else [which]):
        build(cut)
