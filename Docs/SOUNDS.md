# Hut ab! – Sound-Liste

Alle Sounds für das Spiel, mit Prompts zum Generieren auf der eigenen GPU.

**Einbau:** Die fertigen Dateien kommen nach `Assets/Resources/Audio/` (Unterordner `sfx/` und `music/` sind okay). Mehr ist nicht nötig:
- **Erkennung:** Der Code findet jede Datei automatisch über ihren Namen.
- **Fehlende Sounds** bleiben einfach stumm.
- **Import-Einstellungen:** Mono, Kompression und Streaming setzt der Import automatisch (`Assets/Scripts/Editor/AudioImportSettings.cs`).

## Regeln für die Dateien

| Was | Vorgabe |
|---|---|
| **Name** | **exakt die ID** aus der Tabelle, z. B. `enemy_hit.wav` |
| **Varianten** | Suffix `_01`, `_02` … → `enemy_hit_01.wav`, `enemy_hit_02.wav`. Das Spiel wählt zufällig eine Variante. Empfehlung steht in der Spalte **Var.** |
| **Format** | WAV (oder OGG), 44,1 oder 48 kHz, 16 bit |
| **Effekte** | mono reicht (wird beim Import sowieso gemischt), Stille am Anfang **hart wegschneiden** (Latenz!) |
| **Loops** (`*_loop`, `music_*`) | nahtlos loopbar, Anfang und Ende ohne Fade |
| **Pegel** | Effekte Peak ≈ −1 dBFS, Musik deutlich leiser mastern (≈ −16 LUFS), Loops ≈ −20 LUFS |
| **Pitch** | Viele Gegner-Sounds werden im Spiel automatisch mit der Zeitlupe tiefer gepitcht (Spalte **Zeit**). Daher neutral, eher etwas höher generieren. |

**Stil-Leitlinie:** verspielt, cartoonhaft, warm, *nicht* realistisch-brutal. Die Gegner sind kleine Strohhut-Wanderer auf einer Tischplatte (Spielzeug-Maßstab). Feuer und Explosion sollen kräftig klingen, aber eher nach „Arcade“ als nach Kriegsfilm. Keine Stimmen mit echten Wörtern, nur Gebrabbel und Laute.

## Effekte (SFX)

| ID | Wann | Länge | Var. | Zeit | Prompt (Englisch, für Stable Audio Open / AudioGen) |
|---|---|---|---|---|---|
| `ui_tap` | Button gedrückt | 0,1 s | 1 | – | `short soft UI click, wooden toy button, clean, no reverb` |
| `field_place` | Spielfeld wird auf den Tisch gesetzt | 1,2 s | 1 | – | `magical portal opening on a wooden table, deep whoosh into a warm glowing hum, fantasy game, short` |
| `wave_start` | Welle beginnt | 1,5 s | 1 | – | `cartoon war horn short blast followed by a single taiko drum hit, playful, game start` |
| `wave_clear` | Welle geschafft | 2 s | 1 | – | `short cheerful victory jingle, marimba and plucked strings, arcade game level complete, 2 seconds` |
| `grenade_unlock` | +3 Faust-Granaten | 0,8 s | 1 | – | `power-up pickup sound, rising sparkly chime with a punchy knuckle crack, game reward` |
| `enemy_spawn` | Gegner kriecht aus dem Boden | 0,6 s | 3 | ✔ | `small creature popping out of the ground, dirt rumble and a tiny grumpy grunt, cartoon, short` |
| `enemy_hit` | Gegner getroffen, überlebt | 0,3 s | 4 | ✔ | `cartoon slap hit on a tiny creature with a short squeaky ouch vocalization, no words, comedic` |
| `enemy_death` | Gegner stirbt (fällt um, versinkt) | 0,8 s | 4 | ✔ | `tiny cartoon creature defeated, comedic squeal and a soft thud falling over, playful, no words` |
| `enemy_split` | Teiler zerfällt in 3 Minis | 0,5 s | 2 | ✔ | `bubbly pop splitting into three, squishy cartoon multiply sound, short` |
| `enemy_fall` | Gegner springt ins Loch | 1,5 s | 3 | ✔ | `tiny cartoon creature jumps into a deep hole, gleeful yelp fading into the distance with echo, comedic fall` |
| `base_hit` | Gegner ist ins Loch gefallen → Schaden | 0,7 s | 2 | – | `deep magical impact rumble from inside a pit, glowing energy crackle, heavy thud, game damage` |
| `base_alarm` | Basis nur noch ≤ 30 % HP | 0,6 s | 1 | – | `short warning alarm, two low pulsing beeps, urgent but not annoying, game ui` |
| `game_over` | Basis zerstört | 2,5 s | 1 | – | `comedic sad trombone wah wah descending, cartoon game over, short` |
| `revive` | Weiterspielen per Video | 1,5 s | 1 | – | `magical revival, rising choir pad and sparkling chimes, uplifting, short game power-up` |
| `time_freeze` | Hand verlässt das Feld → Zeit steht | 0,8 s | 1 | – | `tape stop slow down effect, deep whoosh into silence, time freezing, cinematic game` |
| `time_resume` | Hand wieder im Feld → Zeit läuft | 0,6 s | 1 | – | `reverse tape stop speeding up, rising whoosh, time resumes, cinematic game` |
| `fire_whoosh` | Schneller Wisch mit der Feuerhand | 0,5 s | 3 | – | `fast fire swoosh, torch swung quickly through the air, short burst of flame` |
| `fist_ready` | Faust erkannt, Granate verfügbar | 0,4 s | 1 | – | `knuckle crack and a short charging energy hum, power ready, game` |
| `fist_empty` | Faust erkannt, aber keine Granate | 0,3 s | 1 | – | `dull empty click, failed action, soft cartoon dud sound` |
| `fist_explosion` | Faust schlägt auf → Explosion | 1,5 s | 3 | – | `punchy cartoon explosion with a heavy fist slam on a wooden table, short boom, debris rattle and low rumble, arcade game` |
| `multi_kill` | Granate trifft ≥ 3 Gegner | 1 s | 1 | – | `crowd of tiny creatures screaming comically in unison, short, cartoon, no words` |

## Loops

| ID | Wann | Länge | Prompt |
|---|---|---|---|
| `fire_loop` | Feuer am Finger (Lautstärke folgt der Hand) | 4–6 s, loopbar | `crackling small torch flame loop, steady fire crackle, close mic, seamless loop` |
| `time_frozen_loop` | Während die Zeit steht | 6–10 s, loopbar | `eerie frozen time ambience, low sustained drone with faint ticking clock, suspended, seamless loop` |

## Musik

Für Musik eignet sich eher **MusicGen** (Stable Audio Open geht bis ~47 s). Die Tonhöhe der Musik folgt im Spiel der Zeitlupe (0,5×–1,3×). Darum klingt Musik mit klarem Rhythmus am besten.

| ID | Wann | Länge | Prompt |
|---|---|---|---|
| `music_calm` | Zwischen den Wellen (Hand ins Feld zum Start) | 30–60 s, Loop | `playful lo-fi game menu music, plucked strings, light percussion, warm and curious, 90 bpm, loopable` |
| `music_wave` | Während einer Welle | 60–90 s, Loop | `energetic quirky tabletop battle music, pizzicato strings, taiko drums, bouncy bass, comedic tension, 120 bpm, video game, loopable` |
| `music_gameover` | Game Over – die Gegner tanzen auf den Trümmern | 20–30 s, Loop | `silly victory dance music for tiny villains, funky bass, cartoon brass stabs, cheeky and celebratory, 110 bpm, loopable` |

## Generieren auf der eigenen GPU (RTX 3060, 12 GB)

### Effekte mit Stable Audio Open 1.0
Lizenz: Stability AI Community License, für kommerzielle Nutzung unter 1 Mio. $ Jahresumsatz frei. Vor dem Release bitte selbst prüfen.

```bash
python -m venv .venv && .venv/bin/pip install stable-audio-tools torch torchaudio
```

```python
# gen_sfx.py – erzeugt für jede ID n Varianten
import torch, torchaudio
from einops import rearrange
from stable_audio_tools import get_pretrained_model
from stable_audio_tools.inference.generation import generate_diffusion_cond

model, cfg = get_pretrained_model("stabilityai/stable-audio-open-1.0")  # HF-Login nötig (Lizenz akzeptieren)
model = model.to("cuda").half()
sr, n = cfg["sample_rate"], cfg["sample_size"]

JOBS = {  # id: (prompt, sekunden, varianten)
    "enemy_hit": ("cartoon slap hit on a tiny creature with a short squeaky ouch vocalization, no words, comedic", 1, 4),
    # … weitere Zeilen aus den Tabellen oben
}
for sid, (prompt, secs, var) in JOBS.items():
    for i in range(var):
        audio = generate_diffusion_cond(
            model, steps=100, cfg_scale=7,
            conditioning=[{"prompt": prompt, "seconds_start": 0, "seconds_total": secs}],
            negative_conditioning=[{"prompt": "speech, words, music, low quality, distorted", "seconds_start": 0, "seconds_total": secs}],
            sample_size=n, sampler_type="dpmpp-3m-sde", device="cuda", seed=-1)
        audio = rearrange(audio, "b d n -> d (b n)")[:, : int(secs * sr)].float()
        audio = audio / audio.abs().max().clamp(min=1e-6) * 0.89  # ≈ −1 dBFS
        name = f"{sid}_{i+1:02d}.wav" if var > 1 else f"{sid}.wav"
        torchaudio.save(name, audio.cpu(), sr)
        print("ok", name)
```

Tipps:
- **Pro ID 6–10 Kandidaten** erzeugen und die besten behalten. Bei Effekten trifft das Modell den Ton nicht immer.
- **`seconds_total`** knapp über der Ziellänge wählen und danach trimmen (siehe unten).

### Musik mit MusicGen (AudioCraft)
Lizenz: Modellgewichte CC-BY-NC 4.0, also **nicht kommerziell**! Für den Release entweder:
- Musik selbst produzieren,
- lizenzfreie Musik nutzen,
- oder Stable Audio Open mit Musik-Prompts verwenden (bis 47 s, kommerziell unter den Lizenzbedingungen oben okay).

```python
from audiocraft.models import MusicGen
from audiocraft.data.audio import audio_write
m = MusicGen.get_pretrained("facebook/musicgen-medium")  # passt in 12 GB
m.set_generation_params(duration=60)
wav = m.generate(["energetic quirky tabletop battle music, pizzicato strings, taiko drums, bouncy bass, 120 bpm, loopable"])
audio_write("music_wave", wav[0].cpu(), m.sample_rate, strategy="loudness", loudness_headroom_db=16)
```

### Nachbearbeitung mit ffmpeg

```bash
# Stille am Anfang/Ende weg + kurzer Fade-out (Effekte)
ffmpeg -i in.wav -af "silenceremove=start_periods=1:start_threshold=-45dB,areverse,silenceremove=start_periods=1:start_threshold=-50dB,areverse,afade=t=out:st=0:d=0.05" -ac 1 out.wav

# Loudness für Loops/Musik
ffmpeg -i in.wav -af loudnorm=I=-18:TP=-1.5:LRA=11 out.wav

# Loop nahtlos machen (Crossfade Ende→Anfang, 0,3 s) – für fire_loop / time_frozen_loop
ffmpeg -i in.wav -filter_complex "[0]atrim=0:0.3,asetpts=PTS-STARTPTS[head];[0]atrim=0.3,asetpts=PTS-STARTPTS[body];[body][head]acrossfade=d=0.3" loop.wav
```

## Prüfliste vor dem Kopieren
- [ ] Dateiname = ID (plus `_01` … bei Varianten), Kleinschreibung
- [ ] Effekte beginnen sofort (keine Stille vorne)
- [ ] Loops knacken nicht am Übergang (in Audacity mit Loop-Wiedergabe prüfen)
- [ ] Nichts übersteuert, Musik leiser als Effekte
- [ ] Lizenz des Modells für den kommerziellen Release passt
