#!/usr/bin/env bash
# Werbevideo-Rohmaterial aufnehmen: Bildschirm (adb screenrecord, Stücke à 3 min) + Logcat mit [Promo]-Ereignissen.
# Start:  Tools/Promo/record.sh [session-name]     Stop: touch Promo/raw/<session>/STOP  (oder Strg+C)
# Ergebnis: Promo/raw/<session>/chunk_NN.mp4, chunks.tsv (Gerätezeit beim Start je Stück), log.txt (logcat -v epoch)
set -u
ADB="${ADB:-$HOME/Unity/Hub/Editor/6000.6.1f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb}"
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
SESSION="${1:-$(date +%Y%m%d_%H%M%S)}"
OUT="$ROOT/Promo/raw/$SESSION"
mkdir -p "$OUT"
rm -f "$OUT/STOP"

"$ADB" logcat -c
"$ADB" logcat -v epoch -s Unity:I > "$OUT/log.txt" &
LOGPID=$!

# Spiel im Aufnahme-Modus (neu) starten.
"$ADB" shell am force-stop games.linn.hutab
"$ADB" shell am start -n games.linn.hutab/com.unity3d.player.UnityPlayerGameActivity --ez promo true >/dev/null

cleanup() {
    "$ADB" shell pkill -INT screenrecord 2>/dev/null
    sleep 2
    kill "$LOGPID" 2>/dev/null
    for f in $("$ADB" shell ls /sdcard/hutab_promo_*.mp4 2>/dev/null | tr -d '\r'); do
        "$ADB" pull "$f" "$OUT/$(basename "$f" | sed 's/hutab_promo_/chunk_/')" >/dev/null && "$ADB" shell rm "$f"
    done
    echo "fertig: $OUT"
    exit 0
}
trap cleanup INT TERM

: > "$OUT/chunks.tsv"
n=0
while [ ! -f "$OUT/STOP" ]; do
    name=$(printf "hutab_promo_%02d.mp4" "$n")
    # Startzeit (Gerät, Epoch) unmittelbar vor dem Start; screenrecord startet ~50 ms später.
    "$ADB" shell "echo \$(date +%s.%N) $name > /sdcard/hutab_promo_start.txt; screenrecord --bit-rate 20000000 --time-limit 180 /sdcard/$name" &
    RECPID=$!
    while kill -0 "$RECPID" 2>/dev/null; do
        [ -f "$OUT/STOP" ] && "$ADB" shell pkill -INT screenrecord
        sleep 1
    done
    "$ADB" shell cat /sdcard/hutab_promo_start.txt | tr -d '\r' >> "$OUT/chunks.tsv"
    n=$((n + 1))
done
cleanup
