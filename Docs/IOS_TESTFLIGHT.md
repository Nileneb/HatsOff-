# Hut ab! – iPhone-Beta über TestFlight (ohne eigenen Mac)

Gebaut wird in GitHub Actions (`.github/workflows/ios-testflight.yml`):
1. **Linux-Runner** – Unity exportiert das Xcode-Projekt (`StoreBuilder.BuildIosXcode`, werbefrei).
2. **macOS-Runner** – Swift-Pakete (AdMob/UMP via SPM), automatische Signierung per API-Key, Upload zu TestFlight (`Tools/ios/fastlane/Fastfile`).

Schon im Projekt eingestellt: Bundle-ID `games.linn.hutab`, iOS ≥ 15, IL2CPP, ARKit-Loader + ARKit „Required“, Kamera-Begründung, App-Icon,
AdMob-iOS-ID (Google-Test-ID – Beta startet AdMob ohnehin nicht), Export-Compliance `ITSAppUsesNonExemptEncryption=false` (`Assets/Scripts/Editor/IosPostprocess.cs`).

## 0. Lokal testen (ohne Mac)
Das iOS-Modul ist lokal installiert. Export bei **geschlossenem** Unity-Editor:
```bash
~/Unity/Hub/Editor/6000.6.1f1/Editor/Unity -batchmode -quit -nographics -projectPath "$PWD" \
  -buildTarget iOS -executeMethod FunArKiller.EditorTools.StoreBuilder.BuildIosXcode -logFile Logs/ios-export.log
```
Ergebnis: `Builds/iOS/` (Xcode-Projekt). Kompilieren/Signieren geht nur auf macOS – das macht der Workflow.
Danach öffnet Unity das Projekt mit Plattform iOS; zurück zu Android: Build Settings → Android → Switch Platform
(oder Batch: `-buildTarget Android -quit`).

## 1. Apple Developer Program (einmalig, 99 $/Jahr)
- https://developer.apple.com/programs/enroll/ – als **Einzelperson** mit deiner Apple-ID (2FA nötig). Freischaltung meist 1–2 Tage.
- Ohne eigenes Apple-Gerät: Anmeldung geht im Browser; die App „Apple Developer“ ist nicht nötig.
- Danach notieren: **Team-ID** (developer.apple.com → Account → Membership details, 10 Zeichen).

## 2. App in App Store Connect anlegen
https://appstoreconnect.apple.com → Apps → **+ Neue App**
- Plattform iOS · Name `Hut ab!` (falls vergeben: `Hut ab! AR`) · Sprache Deutsch
- Bundle-ID: `games.linn.hutab` – erscheint nur, wenn sie vorher registriert ist:
  developer.apple.com → Certificates, IDs & Profiles → Identifiers → **+** → App IDs → App → Explicit `games.linn.hutab`, keine Capabilities nötig.
- SKU: `hutab`

## 3. API-Key für den Build-Server
App Store Connect → Benutzer und Zugriff → **Integrationen → App Store Connect API** → Team-Schlüssel **+**
- Name `github-ci`, Rolle **App Manager** (reicht für Signierung + TestFlight; „Admin“ nur falls die automatische Signierung Zertifikate nicht anlegen darf)
- `.p8`-Datei herunterladen (**geht nur einmal!**) → nach `~/.config/hutab/` legen, nie ins Repo.
- Notieren: **Key-ID** und **Issuer-ID** (oben auf der Seite).

## 4. GitHub-Secrets setzen (Repo Nileneb/FunArKiller)
```bash
cd ~/Schreibtisch/Unity/FunArKiller
# Unity-Lizenz (Personal) – die lokale Aktivierungsdatei genügt
gh secret set UNITY_LICENSE  < ~/.local/share/unity3d/Unity/Unity_lic.ulf
gh secret set UNITY_EMAIL      # Unity-Konto-E-Mail (interaktiv eingeben)
gh secret set UNITY_PASSWORD   # Unity-Konto-Passwort
# Apple
gh secret set ASC_KEY_ID       # z. B. 2X9R4HXF34
gh secret set ASC_ISSUER_ID    # UUID
gh secret set APPLE_TEAM_ID    # 10 Zeichen
gh secret set ASC_KEY_P8 < ~/.config/hutab/AuthKey_<KEYID>.p8
```

## 5. Build starten
```bash
gh workflow run ios-testflight.yml -f changelog="Erste iPhone-Beta"
gh run watch
```
Oder GitHub → Actions → **iOS TestFlight** → *Run workflow*.
Dauer: ca. 30–60 min (erster Lauf länger, danach Library-Cache). Kosten: private Repos haben 2 000 Actions-Minuten/Monat frei,
macOS-Minuten zählen **10-fach** – ein Lauf braucht ca. 15–25 macOS-Minuten → etwa 8 iOS-Builds/Monat gratis.

Danach in App Store Connect → TestFlight: Der Build erscheint nach ca. 10–30 min „Verarbeitung“.

## 6. Tester einladen
- **Interne Tester** (bis 100, Mitglieder deines App-Store-Connect-Teams): sofort, ohne Review.
- **Externe Tester** (bis 10 000, beliebige Personen): Gruppe anlegen → Build hinzufügen → **Beta-App-Review** (erster Build ca. 1 Tag, danach meist sofort).
  - Testinformationen ausfüllen: Beschreibung, Feedback-E-Mail, „Was testen?“ – z. B.: *„AR-Spiel: Handy auf einen Tisch richten, mit der Hand spielen. Bitte melden: Wird der Tisch erkannt? Funktioniert die Hand-Erkennung? Ruckelt es?“*
  - Anmeldung für das Review: „Anmeldung erforderlich: Nein“.
  - **Öffentlichen Link** aktivieren → Tester installieren die App „TestFlight“ und öffnen den Link.
- Tester-Feedback (Screenshots + Text, Abstürze) landet in App Store Connect → TestFlight → Feedback.

## 7. Was Tester ohne Mac-Test besonders prüfen sollten
Da wir kein eigenes iPhone haben, gezielt abfragen:
1. Startet die App und fragt nach der Kamera?
2. Wird der Tisch erkannt und die Steinplatte platziert (horizontale + vertikale Fläche)?
3. Hand-Erkennung: Läuft die Zeit nur mit der Hand im Feld? Faust auf den Tisch → Feuerring?
4. Bildrate/Hitze nach 5 min.
5. Gerätemodell + iOS-Version (ARKit läuft ab iPhone 6s/SE; Hand-KI braucht eher iPhone XS oder neuer).

## Bekannte Unterschiede iOS ↔ Android
- **Vibration:** auf iOS aus (Unitys `Handheld.Vibrate` ist für Treffer viel zu lang; ein natives kurzes Haptik-Feedback wäre ein eigenes Plugin).
- **Tiefen-API:** ARCore-Depth gibt es nur auf Android; ARKit braucht dafür LiDAR. Das Spiel nutzt Depth derzeit nicht im Code – kein Problem.
- **Werbung:** iOS-Release mit Werbung braucht zusätzlich echte AdMob-iOS-ID, ATT-Dialog, `NSUserTrackingUsageDescription` und SKAdNetwork-IDs (siehe `Docs/DATENSCHUTZ_HUTAB.md`, Abschnitt 6).

## Fehlersuche
| Symptom | Ursache / Lösung |
|---|---|
| Job `export` scheitert bei der Lizenz | `UNITY_LICENSE` muss den **Inhalt** der `.ulf` enthalten; Personal-Lizenz ggf. lokal erneut aktivieren (Unity Hub) und neu setzen |
| `export`: Image für 6000.6.1f1 nicht gefunden | game-ci hat für diese Version (noch) kein `ios`-Image → `unityVersion` im Workflow auf eine verfügbare 6000.6.x setzen oder Projekt-Version anheben |
| `testflight`: „No signing certificate“ / „No profiles“ | API-Key-Rolle auf **Admin** erhöhen oder Bundle-ID in Developer-Portal registrieren (Schritt 2) |
| Upload: „bundle version must be higher“ | Build-Nummer = GitHub-Run-Nummer; einfach erneut starten |
| App stürzt sofort ab (Tester-Feedback) | Absturzbericht in TestFlight → Feedback → Abstürze; Log hier hineinkopieren |
