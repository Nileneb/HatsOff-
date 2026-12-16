# Hut ab! – Verzeichnis der Datenverarbeitung (Vorlage für die DSGVO-Seite auf app.linn.games)

Stand: 2026-11-29 · App: **Hut ab!** · Android-Paket / iOS-Bundle-ID: `games.linn.hutab`
Zweck dieses Dokuments: Grundlage, um die bestehende Datenschutzerklärung auf app.linn.games um die App zu erweitern.
Es ist eine technische Bestandsaufnahme, **keine Rechtsberatung** – die Formulierungen auf der Website bitte daran ausrichten.

---

## 1. Überblick in einem Satz
Die App braucht kein Konto, hat keinen eigenen Server und überträgt selbst keine Daten. Die Kamera wird nur auf dem Gerät ausgewertet.
Daten fließen nur an **Google (AdMob, nur in der Version mit Werbung; Google Play Services for AR)**, **Apple (ARKit/TestFlight)**, **Unity (Engine-Diagnose)** sowie an die Stores als Vertriebsplattform.

## 2. Verarbeitungen im Einzelnen

### 2.1 Kamera (Augmented Reality + Hand-Erkennung) – lokal
| | |
|---|---|
| Daten | Live-Kamerabild, Bewegungssensoren (Beschleunigung, Gyroskop), daraus abgeleitet: Tischflächen, Position der Hand (21 Gelenkpunkte), Handgröße |
| Zweck | Spielfeld auf den Tisch legen (AR) und das Spiel mit der Hand steuern |
| Ort | **ausschließlich auf dem Gerät**: AR über ARCore (Android) bzw. ARKit (iOS); Hand-Erkennung über ein KI-Modell (BlazePalm/Hand-Landmarks), das lokal auf der Grafikkarte des Geräts läuft (Unity Inference Engine) |
| Speicherung | Keine. Bilder werden nicht gespeichert, nicht aufgezeichnet, nicht übertragen. Einzige Ausnahme: zwei Zahlen zur Handgröße (Kalibrierung, siehe 2.5) |
| Rechtsgrundlage | Art. 6 Abs. 1 lit. b DSGVO (Bereitstellung des vom Nutzer gewünschten Spiels); Zugriff auf die Kamera erst nach Erlaubnis im System-Dialog |
| Hinweis | Biometrie: Die Hand wird nur als Steuerung erkannt, **nicht** zur Identifizierung einer Person genutzt (keine biometrischen Daten i. S. v. Art. 9 DSGVO) |

### 2.2 Google Play Services for AR (ARCore) – Android
- **Pflichthinweis laut ARCore-Nutzungsbedingungen** (wörtlich übernehmen, auf Deutsch zusätzlich):
  > This application runs on Google Play Services for AR (ARCore), which is provided by Google LLC and governed by the Google Privacy Policy.
  > Diese App nutzt Google Play-Dienste für AR (ARCore), bereitgestellt von Google LLC; es gilt die Datenschutzerklärung von Google: https://policies.google.com/privacy
- ARCore ist eine eigene App/Komponente von Google auf dem Gerät; Google kann dabei nach eigener Datenschutzerklärung technische Daten verarbeiten.

### 2.3 Apple ARKit – iOS
- Systemfunktion von iOS, Verarbeitung lokal. Kamera-Begründung im System-Dialog: „Die Kamera zeigt deinen Tisch als Spielfeld und erkennt deine Hand. Die Bilder bleiben auf dem Gerät.“

### 2.4 Google AdMob + Google UMP (Einwilligungsverwaltung) – **nur Version mit Werbung**
| | |
|---|---|
| Wann | Nur in der Store-Version mit Werbung. **Beta-Builds (werbefrei, Define `HUTAB_ADFREE`) starten AdMob nicht** – das SDK ist eingebunden, wird aber nie initialisiert (`Assets/Scripts/Ads/AdsManager.cs`, `Start()` bricht ab) |
| Anbieter | Google Ireland Ltd., Gordon House, Barrow Street, Dublin 4, Irland (Mutter: Google LLC, USA) |
| Werbeformen | Belohnungsvideo („Wiederbeleben“, freiwillig) und Interstitial (höchstens alle 3 Wellen, mindestens 90 s Abstand) |
| Daten | Werbe-ID (Android: AAID; iOS: IDFA nur nach ATT-Erlaubnis, sonst IDFV), IP-Adresse (daraus ungefährer Standort), Geräte- und App-Informationen (Modell, Betriebssystem, Sprache, App-Version), Interaktionen mit Anzeigen, Diagnose-/Absturzdaten des SDK |
| Zweck | Ausspielen und Messen von Werbung, Betrugsprävention, Frequenzbegrenzung; mit Einwilligung personalisierte Werbung |
| Rechtsgrundlage | Einwilligung: Art. 6 Abs. 1 lit. a DSGVO und § 25 Abs. 1 TDDDG (Zugriff auf Werbe-ID). Ohne Einwilligung nur nicht-personalisierte Werbung (UMP-Einstellung) |
| Einwilligung | Google UMP-Dialog beim ersten Start (EU/EWR/UK/CH); widerrufbar über „Datenschutz-Optionen“ (Button „Werbe-Optionen“ unten rechts im HUD, erscheint nur wenn UMP ihn verlangt – `GameHud`) |
| Drittland | USA – Google LLC ist unter dem EU-US Data Privacy Framework zertifiziert; zusätzlich Standardvertragsklauseln |
| Speicherdauer | nach Googles Richtlinien (Werbe-Cookies/IDs bis zu 13 Monate bzw. bis zum Zurücksetzen der Werbe-ID) |
| iOS zusätzlich | App-Tracking-Transparency-Abfrage (ATT) vor Nutzung der IDFA; SKAdNetwork-IDs für Attribution (**noch nicht umgesetzt – erst mit dem iOS-Release mit Werbung**) |
| Links | https://policies.google.com/privacy · https://policies.google.com/technologies/partner-sites · https://business.safety.google/adsprocessorterms/ |

### 2.5 Lokal gespeicherte Daten (auf dem Gerät, nie übertragen)
| Schlüssel | Inhalt | Zweck |
|---|---|---|
| Highscore | höchste erreichte Welle/Punktzahl | Bestwert anzeigen |
| Handkalibrierung (2 Werte) | Handflächenlänge, Knöchelbreite in Metern | genauere Hand-Erkennung |
| UMP-Einwilligung (nur mit Werbung) | Einwilligungsstatus (IAB-TCF-String) | Wahl des Nutzers merken |

Löschung: durch Löschen der App-Daten oder Deinstallation. Speicherung in Android `SharedPreferences` / iOS `NSUserDefaults` (Unity PlayerPrefs) – Rechtsgrundlage § 25 Abs. 2 Nr. 2 TDDDG (unbedingt erforderlich) bzw. Art. 6 Abs. 1 lit. b DSGVO.

### 2.6 Unity-Engine (Unity Technologies)
- Projekt-Einstellungen: Unity Analytics **aus**, Cloud Diagnostics/Crash-Reporting **aus**, Performance Reporting **aus**, Unity Ads **aus**.
- **An**: „Engine Diagnostics“ (`InsightsSettings.m_EngineDiagnosticsEnabled: 1`) und Hardware-Statistik (`submitAnalytics: 1`) – Unity erhält dabei anonyme technische Daten (Gerätemodell, OS, GPU, Engine-Abstürze), keine Spielinhalte.
- **Entscheidung offen:** abschalten (bei Unity Personal ggf. nicht für alle Optionen möglich) oder offenlegen. Bis dahin offenlegen:
  Anbieter Unity Technologies ApS (Kopenhagen) / Unity Software Inc. (USA), Zweck: Stabilität und Kompatibilität der Engine, Rechtsgrundlage Art. 6 Abs. 1 lit. f DSGVO (berechtigtes Interesse an einer funktionierenden App), Drittland USA (DPF). https://unity.com/legal/game-player-and-app-user-privacy-policy

### 2.7 Vertrieb und Beta-Tests (eigene Verantwortliche)
- **Google Play** (Download, Updates, Bewertungen, Absturzberichte über Android vitals, Test-Programme): Verantwortlich ist Google. Bei geschlossenen Tests sieht der Entwickler die E-Mail-Adressen der eingeladenen Tester (Liste, die wir selbst anlegen) – Rechtsgrundlage Art. 6 Abs. 1 lit. b DSGVO (Teilnahme am Test auf eigenen Wunsch).
- **Apple TestFlight / App Store**: Verantwortlich ist Apple. Bei TestFlight sehen wir Name/E-Mail (eingeladene Tester), freiwilliges Feedback mit Screenshots, Absturzberichte, Gerätemodell und Installationsdaten.
- **Feedback per E-Mail**: Inhalt + Absender, nur zur Bearbeitung des Feedbacks.

## 3. Berechtigungen der App
| Android | iOS | Wofür |
|---|---|---|
| CAMERA | NSCameraUsageDescription | AR + Hand-Erkennung (lokal) |
| HIGH_SAMPLING_RATE_SENSORS | – | schnelle Bewegungssensoren für stabiles AR-Tracking (ARCore) |
| VIBRATE | – | kurzes Vibrieren bei Treffern |
| INTERNET, ACCESS_NETWORK_STATE | – | Werbung (AdMob) |
| com.google.android.gms.permission.AD_ID, ACCESS_ADSERVICES_AD_ID / _ATTRIBUTION / _TOPICS | (ATT, später) | Werbe-ID und Android Privacy Sandbox (vom AdMob-SDK eingetragen) |
| WAKE_LOCK, FOREGROUND_SERVICE | – | vom Google-SDK eingetragen (Hintergrund-Aufgaben des SDK), von der App selbst nicht genutzt |

(Liste geprüft am gemergten Manifest des Release-Builds.)

## 4. Änderungen gegenüber der bisherigen Erklärung auf app.linn.games
Neu aufzunehmen (die bestehende Erklärung betrifft die Web-App):
1. **Neuer Abschnitt „Mobile App ‚Hut ab!‘“** mit Geltungsbereich (Android + iOS, Paket `games.linn.hutab`).
2. **Kamera-Verarbeitung nur lokal** (2.1) inkl. Klarstellung „keine biometrische Identifizierung“.
3. **ARCore-Pflichthinweis** (2.2) – wörtlich.
4. **Google AdMob + UMP** (2.4) als neuer Empfänger, inkl. Werbe-ID, Einwilligung, Widerruf, Drittlandübermittlung USA.
5. **Unity Technologies** (2.6) als Empfänger technischer Diagnosedaten.
6. **Lokale Speicherung** (2.5) mit TDDDG-Bezug.
7. **App-Stores/Testprogramme** (2.7) als eigene Verantwortliche; Umgang mit Tester-E-Mails.
8. **Kinder**: App richtet sich an Nutzer ab 13 Jahren; keine wissentliche Verarbeitung von Daten jüngerer Kinder.
9. **Betroffenenrechte** (Auskunft, Löschung, Widerspruch, Widerruf, Beschwerde bei der Aufsichtsbehörde – Berlin: BlnBDI) – sind vermutlich schon vorhanden, nur auf die App erweitern.
10. Eigene **Ankerseite oder Anker** anlegen (z. B. `https://app.linn.games/datenschutz#hutab`) – diese URL kommt in Play Console und App Store Connect.

## 5. Store-Formulare – Kurzfassung
**Google Play „Datensicherheit“:** siehe `Docs/PLAY_PUBLISH.md` Abschnitt 4.

**Apple „App-Datenschutz“ (App Store Connect), Stand Beta ohne Werbung:**
- Beta (werbefrei, TestFlight): „Daten werden nicht erfasst“ ist vertretbar, außer Diagnose: *Absturzdaten* (Unity-Engine) – „nicht mit der Identität verknüpft“, „nicht für Tracking“.
- Mit Werbung (später): *Kennungen → Geräte-ID* (Tracking: ja, nach ATT), *Standort → Ungefährer Standort* (Werbung), *Nutzungsdaten → Produktinteraktion, Werbedaten* (Werbung, Analyse), *Diagnose → Absturzdaten, Leistungsdaten*.

## 6. Offene Punkte im Code (vor dem Release mit Werbung)
- [x] „Werbe-Optionen“-Button im HUD (UMP `ShowPrivacyOptionsForm`), sichtbar wenn `PrivacyOptionsRequired`
- [x] Button „Datenschutz“ im HUD → https://app.linn.games/datenschutz (beim Platzieren, Bereit, Game Over)
- [ ] iOS: ATT-Dialog + `NSUserTrackingUsageDescription` + SKAdNetwork-Liste von Google
- [ ] Entscheidung Unity Engine Diagnostics / HW-Statistik (2.6)
- [x] ARCore-Hinweis in der App: Zeile beim Platzieren „Nutzt Google Play-Dienste für AR (ARCore) – Datenschutz: Google“ (Tippen → policies.google.com/privacy)
