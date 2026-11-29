"""Werbevideo in Blender (VSE) zusammensetzen und rendern.
Aufruf:  blender -b --factory-startup -P Tools/Promo/build_edit.py -- Promo/work/reel_timeline.json
Speichert zusätzlich eine .blend zum Nachbearbeiten von Hand (Promo/out/hutab_<cut>.blend).
"""
import json, sys
import bpy

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
tl = json.load(open(args[0]))
FPS = tl["fps"]


def F(t):
    """Sekunden → Blender-Frame (1-basiert)."""
    return int(round(t * FPS)) + 1


scene = bpy.context.scene
scene.render.resolution_x, scene.render.resolution_y = 1080, 1920
scene.render.resolution_percentage = 100
# Kein Filmic/AgX-Look: Videos und Grafiken 1:1 durchreichen.
scene.view_settings.view_transform = "Standard"
scene.view_settings.look = "None"
scene.sequencer_colorspace_settings.name = "sRGB"
scene.render.fps = FPS
scene.render.fps_base = 1.0
scene.frame_start = 1
scene.frame_end = F(tl["total"]) - 1
se = scene.sequence_editor_create()
S = se.strips

# Kanäle: 1-2 Video, 3 Endkarte, 4 Text, 5 Blitz, 6-7 Musik, 8+ Sounds
for i, c in enumerate(tl["clips"]):
    m = S.new_movie(name=f"clip{i:02d}", filepath=c["file"], channel=1 + (i % 2), frame_start=F(c["t"]))
    m.frame_final_duration = max(1, F(c["t"] + c["dur"]) - F(c["t"]))
    # Punch-in (z. B. beim Zeitstopp): harter Zoom rein, am Ende zurück.
    for (p0, p1, sc) in c.get("punch", []):
        a, b = F(c["t"] + p0), F(c["t"] + p1)
        for f, v in ((a - 1, 1.0), (a, sc), (b - 1, sc * 1.02), (b, 1.0)):
            m.transform.scale_x = m.transform.scale_y = v
            m.transform.keyframe_insert("scale_x", frame=f)
            m.transform.keyframe_insert("scale_y", frame=f)

# Endkarte: langsamer Zoom + Einblenden aus Weiß (Blitz liegt drüber).
ec = tl["endcard"]
img = S.new_image(name="endcard", filepath=ec["file"], channel=3, frame_start=F(ec["t"]), fit_method="ORIGINAL")
img.frame_final_duration = F(ec["t"] + ec["dur"]) - F(ec["t"])
tr = img.transform
f0, f1 = img.frame_final_start, img.frame_final_end
for f, s in ((f0, 1.12), (f0 + 6, 1.0), (f1, 1.05)):
    tr.scale_x = tr.scale_y = s
    tr.keyframe_insert("scale_x", frame=f)
    tr.keyframe_insert("scale_y", frame=f)

# Text-Overlays: kurzer Pop (Skalierung 1,25 → 1) und Ausblenden.
for i, o in enumerate(tl["overlays"]):
    s = S.new_image(name=f"text{i:02d}", filepath=o["file"], channel=4, frame_start=F(o["t0"]), fit_method="ORIGINAL")
    s.frame_final_duration = max(2, F(o["t1"]) - F(o["t0"]))
    s.blend_type = "ALPHA_OVER"
    a, b = s.frame_final_start, s.frame_final_end
    if o.get("pop", True):
        for f, sc in ((a, 1.25), (a + 3, 0.97), (a + 5, 1.0)):
            s.transform.scale_x = s.transform.scale_y = sc
            s.transform.keyframe_insert("scale_x", frame=f)
            s.transform.keyframe_insert("scale_y", frame=f)
    for f, al in ((a, 0.0), (a + 2, 1.0), (b - 3, 1.0), (b, 0.0)):
        s.blend_alpha = al
        s.keyframe_insert("blend_alpha", frame=f)

# Weißblitze.
for i, fl in enumerate(tl["flashes"]):
    c = S.new_effect(name=f"flash{i:02d}", type="COLOR", channel=5, frame_start=F(fl["t"]), length=max(2, int(fl["len"] * FPS)))
    c.color = (1.0, 0.96, 0.88)
    c.blend_type = "ADD"
    a, b = c.frame_final_start, c.frame_final_end
    for f, al in ((a, fl["strength"]), (b, 0.0)):
        c.blend_alpha = al
        c.keyframe_insert("blend_alpha", frame=f)

# Musik: trocken + dumpf (Zeitstopp), gegenläufige Lautstärke; Ausblenden am Ende.
mu = tl["music"]
dry = S.new_sound(name="music", filepath=mu["file"], channel=6, frame_start=1)
wet = S.new_sound(name="music_muffled", filepath=mu["muffled"], channel=7, frame_start=1)
end = scene.frame_end
for s in (dry, wet):
    s.frame_final_duration = end
vol = mu["vol"]


def key(strip, f, v):
    strip.volume = v
    strip.keyframe_insert("volume", frame=f)


key(dry, 1, vol); key(wet, 1, 0.0)
for (t0, t1) in mu["muffle"]:
    a, b = F(t0), F(t1)
    key(dry, a - 2, vol); key(dry, a + 3, vol * 0.15); key(dry, b - 1, vol * 0.15); key(dry, b + 2, vol)
    key(wet, a - 2, 0.0); key(wet, a + 3, vol * 1.1); key(wet, b - 1, vol * 1.1); key(wet, b + 2, 0.0)
# Ducking unter großen Einschlägen.
for snd in tl["sounds"]:
    if snd["vol"] >= 0.9:
        f = F(snd["t"])
        key(dry, f - 1, vol); key(dry, f + 1, vol * 0.45); key(dry, f + 18, vol)
key(dry, end - int(0.6 * FPS), vol); key(dry, end, 0.0)

# Soundeffekte (überlappende auf freie Kanäle verteilen).
busy = {}
for i, snd in enumerate(tl["sounds"]):
    f = F(snd["t"])
    ch = 8
    while busy.get(ch, -1) >= f:
        ch += 1
    s = S.new_sound(name=f"sfx{i:03d}", filepath=snd["file"], channel=ch, frame_start=f)
    s.volume = snd["vol"]
    if s.frame_final_end > end:
        s.frame_final_end = end
    busy[ch] = s.frame_final_end

# Ausgabe: H.264 + AAC (Lautheit wird danach mit ffmpeg normalisiert).
r = scene.render
try:
    r.image_settings.media_type = "VIDEO"
except Exception:
    pass
r.image_settings.file_format = "FFMPEG"
r.ffmpeg.format = "MPEG4"
r.ffmpeg.codec = "H264"
r.ffmpeg.constant_rate_factor = "PERC_LOSSLESS"
r.ffmpeg.ffmpeg_preset = "GOOD"
r.ffmpeg.gopsize = 15
r.ffmpeg.audio_codec = "AAC"
r.ffmpeg.audio_bitrate = 256
r.ffmpeg.audio_mixrate = 48000
r.ffmpeg.audio_channels = "STEREO"
r.filepath = tl["out"].replace(".mp4", "_mix.mp4")
scene.render.use_sequencer = True

bpy.ops.wm.save_as_mainfile(filepath=tl["blend"])
bpy.ops.render.render(animation=True)
print("RENDER_OK", r.filepath)
