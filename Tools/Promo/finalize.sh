#!/usr/bin/env bash
# Endausgabe: Lautheit -14 LUFS (2 Durchläufe), H.264 High 12 Mbit/s, AAC 192k, faststart (Social-Upload).
set -euo pipefail
for cut in "$@"; do
  in="Promo/out/hutab_${cut}_mix.mp4"; out="Promo/out/hutab_${cut}.mp4"
  m=$(ffmpeg -hide_banner -i "$in" -af loudnorm=I=-14:TP=-1.0:LRA=9:print_format=json -f null - 2>&1 | sed -n '/^{/,/^}/p')
  g() { echo "$m" | python3 -c "import json,sys;print(json.load(sys.stdin)['$1'])"; }
  ffmpeg -v error -y -i "$in" -af "loudnorm=I=-14:TP=-1.0:LRA=9:measured_I=$(g input_i):measured_TP=$(g input_tp):measured_LRA=$(g input_lra):measured_thresh=$(g input_thresh):offset=$(g target_offset):linear=true" \
    -c:v libx264 -profile:v high -preset slow -b:v 12M -maxrate 16M -bufsize 24M -pix_fmt yuv420p -r 30 \
    -c:a aac -b:a 192k -ar 48000 -movflags +faststart "$out"
  echo "$out"
done
