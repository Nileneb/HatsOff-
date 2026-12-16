# Hut ab! – Erstveröffentlichung im Play Store (Klick-Anleitung)

Ergänzt `Docs/BETA.md`. Store-Texte und Grafiken liegen in `Docs/store/`.

## 1. App anlegen (einmalig, ca. 10 min)
Play Console → **App erstellen**:
- App-Name: `Hut ab! – AR Tischverteidigung` · Standardsprache: Deutsch (de-DE)
- App oder Spiel: **Spiel** · Kostenlos oder kostenpflichtig: **Kostenlos**
- Erklärungen (Richtlinien, US-Exportgesetze) bestätigen

## 2. Ersten AAB von Hand hochladen
Die API kann keine App anlegen und braucht einen ersten manuellen Upload.
1. **Testen → Interner Test → Neuen Release erstellen**
2. *Play App-Signatur*: „Von Google generierten Schlüssel verwenden“ (Standard) bestätigen – unser `hutab-upload.keystore` ist dann nur der Upload-Schlüssel.
3. `Builds/HutAb-beta-<n>.aab` hochladen (neuester Beta-Build).
4. Versionshinweise: Inhalt von `Docs/store/notes_de.txt` bzw. `notes_en.txt`.
5. **Tester**: E-Mail-Liste anlegen (Google-Konten der Tester), Opt-in-Link kopieren und verschicken.

## 3. Geschlossenen Test starten – die 14-Tage-Uhr
Private Entwicklerkonten brauchen vor der Produktion **mindestens 12 Tester, die 14 Tage am Stück** im geschlossenen Test angemeldet sind.
- **Testen → Geschlossener Test → Track „Alpha“** → denselben AAB übernehmen („Aus Mediathek hinzufügen“).
- Tester-Liste (dieselbe E-Mail-Liste geht) + Feedback-Kanal (E-Mail oder URL) angeben.
- Geschlossene Tests laufen durch ein **Review** (einige Stunden bis wenige Tage). Danach den Opt-in-Link teilen: `https://play.google.com/apps/testing/games.linn.hutab` – derselbe Link steckt im QR-Code des Promo-Videos.
- Tipp: Lieber 15–20 Tester einladen, falls einzelne abspringen.

## 4. „App einrichten“ – fertige Antworten

| Abschnitt | Antwort |
|---|---|
| **Datenschutzerklärung** | `https://app.linn.games/datenschutz` – muss **vorher online und um Hut ab! erweitert** sein (Vorlage: `Docs/DATENSCHUTZ_HUTAB.md`); ohne sie lässt sich „App-Inhalte“ nicht abschließen. In der App verlinkt der Button „Datenschutz“ dieselbe URL (`GameHud.PrivacyUrl`) |
| **App-Zugriff** | Alle Funktionen ohne besondere Zugangsdaten verfügbar |
| **Anzeigen** | **Ja, enthält Werbung** (Release mit AdMob geplant; Beta-Builds zeigen keine, die Angabe gilt aber für die App) |
| **Inhaltseinstufung** | Fragebogen-Kategorie *Spiel*. Gewalt: **ja, Cartoon/Fantasy-Gewalt** gegen Fantasie-Figuren, **kein Blut**, keine realistische Gewalt gegen Menschen. Sex/Drogen/Glücksspiel/Sprache: nein. Nutzerinteraktion/Teilen von Daten: nein. Ergebnis voraussichtlich USK 6 / PEGI 7 |
| **Zielgruppe** | **13–15, 16–17, 18+** (nicht unter 13 → keine Familienrichtlinien, AdMob ohne Kinder-Einschränkungen). „Spricht die App Kinder an?“: Nein |
| **Nachrichten-App** | Nein |
| **Behörden-App / Finanzen / Gesundheit** | Nein |
| **Datensicherheit** | siehe unten |
| **Werbe-ID** (Android 13+) | **Ja**, die App nutzt die Werbe-ID (AdMob, Zweck: Werbung/Analyse) |

### Datensicherheit (Data safety)
Gilt für die App insgesamt – deshalb schon jetzt inklusive AdMob angeben, sonst muss vor dem Release mit Werbung nachgebessert werden.

- **Erfasst oder teilt die App Daten?** Ja
- **Werden alle Daten bei der Übertragung verschlüsselt?** Ja
- **Können Nutzer das Löschen anfordern?** Nein – es gibt kein Konto; die App selbst speichert nichts auf Servern. (Werbe-ID lässt sich in den Android-Einstellungen zurücksetzen/löschen.)

| Datentyp | Erfasst | Geteilt | Zweck | Optional? |
|---|---|---|---|---|
| Ungefährer Standort (aus IP, AdMob) | ja | ja | Werbung | ja (Einwilligung) |
| Geräte- oder andere IDs (Werbe-ID) | ja | ja | Werbung, Analyse, Betrugsprävention | ja (Einwilligung) |
| App-Interaktionen (Anzeigen-Interaktion) | ja | ja | Werbung, Analyse | ja |
| Absturzprotokolle / Diagnosedaten (AdMob-SDK, Unity-Engine-Diagnose) | ja | nein | Analyse, App-Funktionalität | nein |
| Fotos/Videos (Kamera) | **nein** – Kamerabilder werden nur auf dem Gerät verarbeitet, nicht gespeichert, nicht übertragen | | | |

Hinweis „Ephemere Verarbeitung“: Das Kamerabild gilt nicht als „erfasst“, weil es das Gerät nie verlässt.

## 5. Store-Eintrag (Hauptinhalt des Store-Eintrags)
Alles aus `Docs/store/listing_de.md` (Deutsch) und – als Übersetzung hinzufügen – `listing_en.md` (en-US).
Grafiken: `icon_512.png`, `feature_1024x500.png`, je 5 Screenshots (`screenshot_de_*` / `screenshot_en_*`).
Video optional: `Promo/out/hutab_reel.mp4` auf YouTube laden, Link eintragen.

## 6. Upload per API einrichten (einmalig, ca. 15 min)
1. **Google Cloud Console** (console.cloud.google.com) → neues Projekt, z. B. `hutab-publish`.
2. **APIs & Dienste → Bibliothek** → „Google Play Android Developer API“ → **Aktivieren**.
3. **IAM → Dienstkonten → Dienstkonto erstellen** (Name `play-upload`, keine Projektrollen nötig).
4. Dienstkonto öffnen → **Schlüssel → Schlüssel hinzufügen → JSON** → Datei speichern als
   `~/.config/hutab/play-service-account.json` (**nie ins Repo**, `chmod 600`).
5. **Play Console → Nutzer und Berechtigungen → Neue Nutzer einladen** → E-Mail des Dienstkontos (`play-upload@…iam.gserviceaccount.com`)
   → App-Berechtigung *Hut ab!*: „Releases für Test-Tracks verwalten“ + „Releases ansehen“ (Produktion erst später).
6. Testlauf (prüft alles, veröffentlicht nichts):
   ```bash
   Tools/Store/.venv/bin/python Tools/Store/play_upload.py Builds/HutAb-beta-<n>.aab --track internal --dry-run
   ```
   Neue Berechtigungen brauchen manchmal bis zu 24 h, bis die API sie akzeptiert.

## 7. Ab dann: neue Beta veröffentlichen
```bash
# 1. Unity: FunArKiller → Store → Beta-AAB bauen (werbefrei)   → Builds/HutAb-beta-<n>.aab
# 2. Notes in Docs/store/notes_de.txt / notes_en.txt anpassen (max. 500 Zeichen)
Tools/Store/.venv/bin/python Tools/Store/play_upload.py Builds/HutAb-beta-<n>.aab \
    --track alpha --notes-de Docs/store/notes_de.txt --notes-en Docs/store/notes_en.txt
```
`--track internal` = interner Test (sofort), `alpha` = geschlossener Test (kurzes Review).
Erstmalige Einrichtung der Umgebung: `python3 -m venv Tools/Store/.venv && Tools/Store/.venv/bin/pip install -r Tools/Store/requirements.txt`
