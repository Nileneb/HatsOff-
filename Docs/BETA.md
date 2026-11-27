# Hut ab! – Beta im Play Store

## Builds (Unity-Menü `FunArKiller/Store`)

| Menüpunkt | Ergebnis | Wofür |
|---|---|---|
| **Beta-AAB bauen (werbefrei)** | `Builds/HutAb-beta-<code>.aab` | Test-Tracks (intern/geschlossen), du + Beta-Tester |
| **Release-AAB bauen (mit Werbung)** | `Builds/HutAb-release-<code>.aab` | Produktion – erst mit echten AdMob-IDs! |
| **Werbefreie Test-APK aufs Handy** | `Builds/HutAb-adfree.apk` | schnell aufs eigene Gerät, ohne Store |

- **Versionsnummer:** Jeder AAB-Build erhöht den `versionCode` (Play akzeptiert jede Nummer nur einmal).
- **Signatur:** Signiert wird mit dem Upload-Key aus `~/.config/hutab/`. Keystore und Passwort **sichern** (Passwortmanager + Backup)! Dank *Play App Signing* lässt sich ein verlorener Upload-Key zwar zurücksetzen, das kostet aber Tage.

## Play Console – einmalig

1. **App erstellen.** Name „Hut ab!“, Spiel, kostenlos, Paketname kommt mit dem ersten Upload: `games.linn.hutab`.
2. **Interner Test** (Testen → Interner Test). Bis 100 Tester, sofort verfügbar, **kein Review-Warten**. Dorthin kommt der erste Beta-AAB. Tester per E-Mail-Liste hinzufügen und den Opt-in-Link teilen.
3. **Geschlossener Test** mit **mindestens 12 Testern über 14 Tage** (Pflicht für neue private Entwicklerkonten vor der Produktion). Am besten parallel zum internen Test starten, damit die Uhr läuft. Die Tester müssen die App in dieser Zeit wirklich installiert haben.
4. **Pflichtangaben** (Dashboard „App einrichten“):
   - **Datenschutzerklärung (URL):** Kamera wird nur lokal auf dem Gerät verarbeitet (Hand- und Flächenerkennung). Es werden keine Bilder gespeichert oder übertragen. Später kommt AdMob dazu: Werbe-ID, Consent via UMP.
   - **Datensicherheit:** Beta ohne Werbung, aber das AdMob-SDK ist eingebunden. Für die Produktion trotzdem „Geräte-IDs / Werbung“ angeben.
   - **Enthält Werbung:** für die Produktion „Ja“.
   - **Inhaltseinstufung:** Fragebogen, Cartoon-Gewalt ohne Blut.
   - **Zielgruppe:** 13+ empfohlen (bei Kindern gelten strengere Regeln für Werbung).
5. **Store-Eintrag:** Icon 512×512, Feature-Grafik 1024×500, mindestens 2 Screenshots. Ein Gameplay-Video (YouTube-Link) ist optional, bei AR aber sehr hilfreich.

## Vor der Produktion (mit Werbung)

- [ ] AdMob-Konto: App anlegen, **echte App-ID** und **Anzeigenblöcke** (Rewarded, Interstitial) eintragen:
  - `Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset`
  - IDs am `AdsManager` in der Szene
- [ ] `app-ads.txt` auf der Entwickler-Website hinterlegen
- [ ] UMP-Consent-Nachricht (DSGVO) in AdMob → Datenschutz & Mitteilungen anlegen
- [ ] Release-AAB bauen, in die Produktion hochladen
