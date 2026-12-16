using FunArKiller.AR;
using FunArKiller.FX;
using FunArKiller.Game;
using FunArKiller.Hand;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace FunArKiller.UI
{
    /// <summary>
    /// Komplettes HUD, zur Laufzeit gebaut (MVP: keine Prefab-/Canvas-Arbeit nötig).
    /// Oben: Welle / Score / Leben. Mitte: Hinweise. GameOver-Panel mit Revive (Rewarded), Neustart, Neu platzieren.
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        [SerializeField] GameManager game;
        [SerializeField] PlayfieldPlacer placer;
        [SerializeField] HandProjector hand;
        [SerializeField] TimeController timeController;

        TextMeshProUGUI m_Wave, m_Score, m_Hp, m_Prompt, m_GameOverText, m_Debug, m_Grenades;
        Image m_ReadyBar;
        GameObject m_TopBar, m_GameOverPanel, m_ReadyBarRoot;
        Button m_ReviveButton, m_ReplaceButton, m_BgButton, m_PrivacyButton, m_PrivacyOptionsButton, m_ArCoreNotice;
        FunArKiller.Ads.AdsManager m_Ads;

        /// <summary>Datenschutzerklärung (Play-Richtlinie: Link im Store UND in der App).</summary>
        public const string PrivacyUrl = "https://app.linn.games/datenschutz";
        const string k_GooglePrivacyUrl = "https://policies.google.com/privacy";
        RectTransform m_CanvasRect;

        static readonly Color k_Panel = new(0.05f, 0.05f, 0.1f, 0.75f);
        static readonly Color k_Accent = new(1f, 0.35f, 0.4f);

        void Start()
        {
            EnsureEventSystem();
            Build();
            game.StateChanged += _ => Refresh();
            game.ScoreChanged += Refresh;
            game.BaseHpChanged += (_, _) => Refresh();
            game.GrenadesChanged += Refresh;
            Refresh();
        }

        FistGrenade m_Fist;

        void Update()
        {
            if (m_Fist == null)
                m_Fist = FindAnyObjectByType<FistGrenade>();
            switch (game.Current)
            {
                case GameManager.State.Placing:
                    m_Prompt.text = !placer.IsTracking
                        ? "AR startet …\nBewege das Handy langsam hin und her"
                        : placer.HasTarget
                            ? $"Tisch erkannt ({placer.LastFit})\nTippen – das Spielfeld deckt ihn ab"
                            : placer.OnlyFloorFound
                                ? "Nur Boden erkannt –\nrichte die Kamera auf den Tisch"
                                : "Richte die Kamera schräg auf den Tisch\nund schwenk langsam darüber"; 
                    break;
                case GameManager.State.Ready:
                    m_ReadyBar.fillAmount = game.ReadyProgress;
                    break;
                case GameManager.State.Wave:
                    m_Prompt.text = !hand.InField
                        ? "ZEIT STEHT\nHand ins Feld!"
                        : Time.timeScale < 0.4f ? "Beweg dich –\ndie Zeit folgt deiner Hand" : "";
                    break;
            }
            UpdateDebug();
        }

        void UpdateDebug()
        {
            if (m_Debug == null)
                return;
            if (Promo.Capture)
            {
                m_Debug.text = "";
                return;
            }
            var ai = hand.Ai;
            var aiText = hand.UsingAi
                ? (ai.Paused ? "KI pausiert (Platzierung)" : $"KI {(ai.LastWasTracking ? "Track" : "Detect")} | palm {ai.LastScore:F2} | lm {ai.LastLandmarkScore:F2} | {ai.LastInferenceMs:F0} ms")
                : "KI aus (Touch)";
            var fps = 1f / Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            m_Debug.text =
                $"{aiText}\n" +
                $"Faust {(m_Fist != null && m_Fist.FistDetected ? "JA" : "nein")} | Höhe {hand.Height * 100f:F0} cm (Hand {hand.PalmLength * 100f:F1}{(hand.Calibrated ? "" : "?")}) | Hand {(hand.HandPresent ? "JA" : "nein")} | Feld {(hand.InField ? "JA" : "nein")} | {hand.Speed:F2} m/s | Zeit {Time.timeScale:F2}x\n" +
                $"AR {UnityEngine.XR.ARFoundation.ARSession.state} | Planes {placer.PlaneCount} | Ziel {placer.LastHitType} {placer.LastFit} | Tap {placer.LastTapResult} | {fps:F0} fps";
        }

        void Refresh()
        {
            var s = game.Current;
            m_TopBar.SetActive(s != GameManager.State.Placing);
            m_GameOverPanel.SetActive(s == GameManager.State.GameOver);
            m_ReadyBarRoot.SetActive(s == GameManager.State.Ready);
            m_ReplaceButton.gameObject.SetActive(s == GameManager.State.Ready);
            m_BgButton.gameObject.SetActive(s != GameManager.State.Placing && !Promo.Capture);

            // Datenschutz nur außerhalb des Spielgeschehens (Platzieren, Bereit, Game Over)
            var calm = s == GameManager.State.Placing || s == GameManager.State.Ready || s == GameManager.State.GameOver;
            m_PrivacyButton.gameObject.SetActive(calm && !Promo.Capture);
            if (m_Ads == null)
                m_Ads = FindAnyObjectByType<FunArKiller.Ads.AdsManager>();
            m_PrivacyOptionsButton.gameObject.SetActive(calm && !Promo.Capture && m_Ads != null && m_Ads.PrivacyOptionsRequired);
            if (m_ArCoreNotice != null)
                m_ArCoreNotice.gameObject.SetActive(s == GameManager.State.Placing && !Promo.Capture);

            m_Wave.text = $"Welle {game.Wave}";
            m_Score.text = $"{game.Score}";
            var b = game.Base;
            m_Hp.text = b != null ? $"Basis {b.Hp}/{b.maxHp}" : "";
            m_Grenades.text = game.Grenades > 0 ? $"FAUST ×{game.Grenades}" : "";
            m_Grenades.gameObject.SetActive(s == GameManager.State.Wave || s == GameManager.State.Ready);

            if (s == GameManager.State.Ready)
                m_Prompt.text = game.Wave == 1
                    ? "Schwenk über den ganzen Tisch – das Feld wächst mit.\nDann Hand FLACH aufs Feld legen zum Start"
                    : $"Welle {game.Wave}: Hand ins Feld zum Starten";
            if (s == GameManager.State.GameOver)
            {
                m_Prompt.text = "";
                m_GameOverText.text = $"BASIS ZERSTÖRT\n\nPunkte: {game.Score}\nRekord: {game.Highscore}\nWelle {game.Wave}";
                m_ReviveButton.gameObject.SetActive(game.ReviveAvailable);
            }
        }

        // ---------- Aufbau ----------

        void Build()
        {
            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;
            m_CanvasRect = (RectTransform)canvasGo.transform;

            var safe = MakeRect("Safe", m_CanvasRect);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeArea>();

            // Top-Bar
            var top = MakeRect("TopBar", safe);
            top.anchorMin = new Vector2(0, 1); top.anchorMax = new Vector2(1, 1);
            top.pivot = new Vector2(0.5f, 1); top.sizeDelta = new Vector2(-40, 110); top.anchoredPosition = new Vector2(0, -20);
            top.gameObject.AddComponent<Image>().color = k_Panel;
            m_TopBar = top.gameObject;
            m_Wave = MakeText("Wave", top, 44, TextAlignmentOptions.Left, new Vector2(0, 0), new Vector2(0.33f, 1));
            m_Score = MakeText("Score", top, 56, TextAlignmentOptions.Center, new Vector2(0.33f, 0), new Vector2(0.67f, 1));
            m_Hp = MakeText("Hp", top, 44, TextAlignmentOptions.Right, new Vector2(0.67f, 0), new Vector2(1, 1));

            // Faust-Granaten (unter der Top-Bar)
            var grenRect = MakeRect("Grenades", safe);
            grenRect.anchorMin = new Vector2(0, 1); grenRect.anchorMax = new Vector2(1, 1);
            grenRect.pivot = new Vector2(0.5f, 1); grenRect.sizeDelta = new Vector2(-40, 70); grenRect.anchoredPosition = new Vector2(0, -140);
            m_Grenades = AddText(grenRect, 40, TextAlignmentOptions.Right);
            m_Grenades.color = new Color(1f, 0.6f, 0.2f);
            m_Grenades.fontStyle = FontStyles.Bold;
            m_Grenades.outlineWidth = 0.2f;
            m_Grenades.outlineColor = Color.black;

            // Hinweistext
            var promptRect = MakeRect("Prompt", safe);
            promptRect.anchorMin = new Vector2(0, 0.62f); promptRect.anchorMax = new Vector2(1, 0.8f);
            promptRect.sizeDelta = new Vector2(-80, 0);
            m_Prompt = AddText(promptRect, 50, TextAlignmentOptions.Center);
            m_Prompt.fontStyle = FontStyles.Bold;
            m_Prompt.outlineWidth = 0.2f;
            m_Prompt.outlineColor = Color.black;

            // Ready-Fortschritt
            var barRoot = MakeRect("ReadyBar", safe);
            barRoot.anchorMin = barRoot.anchorMax = new Vector2(0.5f, 0.58f);
            barRoot.sizeDelta = new Vector2(600, 24);
            barRoot.gameObject.AddComponent<Image>().color = k_Panel;
            m_ReadyBarRoot = barRoot.gameObject;
            var fill = MakeRect("Fill", barRoot);
            Stretch(fill);
            m_ReadyBar = fill.gameObject.AddComponent<Image>();
            m_ReadyBar.color = k_Accent;
            m_ReadyBar.type = Image.Type.Filled;
            m_ReadyBar.fillMethod = Image.FillMethod.Horizontal;
            m_ReadyBar.sprite = WhiteSprite();

            // Debug-Zeile (nur Development-Builds)
            if (Debug.isDebugBuild)
            {
                m_Debug = MakeText("Debug", safe, 26, TextAlignmentOptions.BottomLeft, new Vector2(0, 0.12f), new Vector2(1, 0.24f));
                m_Debug.color = new Color(1f, 1f, 0.4f);
                m_Debug.outlineWidth = 0.25f;
                m_Debug.outlineColor = Color.black;
            }

            // "Neu platzieren" unten
            m_BgButton = MakeButton("Hintergrund", safe, new Vector2(0.14f, 0.06f), new Vector2(250, 90), () =>
            {
                BackgroundCutout.Enabled = !BackgroundCutout.Enabled;
            }, k_Panel);
            m_ReplaceButton = MakeButton("Neu platzieren", safe, new Vector2(0.5f, 0.06f), new Vector2(460, 110), game.Replace, k_Panel);

            // Datenschutz unten rechts (gegenüber "Hintergrund"), Optionen (UMP) darüber – nur im Release mit Werbung nötig
            m_PrivacyButton = MakeButton("Datenschutz", safe, new Vector2(0.86f, 0.06f), new Vector2(250, 90), () => Application.OpenURL(PrivacyUrl), k_Panel);
            SetLabelSize(m_PrivacyButton, 36);
            m_PrivacyOptionsButton = MakeButton("Werbe-Optionen", safe, new Vector2(0.86f, 0.115f), new Vector2(250, 80), () =>
            {
                if (m_Ads != null)
                    m_Ads.ShowPrivacyOptions();
            }, k_Panel);
            SetLabelSize(m_PrivacyOptionsButton, 32);
#if UNITY_ANDROID
            // Pflichthinweis laut ARCore-Nutzungsbedingungen
            m_ArCoreNotice = MakeButton("Nutzt Google Play-Dienste für AR (ARCore) – Datenschutz: Google", safe, new Vector2(0.5f, 0.15f), new Vector2(1000, 60),
                () => Application.OpenURL(k_GooglePrivacyUrl), new Color(0, 0, 0, 0));
            SetLabelSize(m_ArCoreNotice, 28);
            m_ArCoreNotice.GetComponentInChildren<TextMeshProUGUI>().color = new Color(0.85f, 0.85f, 0.85f, 0.9f);
#endif

            // GameOver-Panel
            var go = MakeRect("GameOver", safe);
            go.anchorMin = new Vector2(0.08f, 0.25f); go.anchorMax = new Vector2(0.92f, 0.75f);
            go.sizeDelta = Vector2.zero;
            go.gameObject.AddComponent<Image>().color = new Color(0.05f, 0.05f, 0.1f, 0.92f);
            m_GameOverPanel = go.gameObject;
            m_GameOverText = MakeText("Text", go, 54, TextAlignmentOptions.Center, new Vector2(0, 0.5f), new Vector2(1, 0.95f));
            m_ReviveButton = MakeButton(FunArKiller.Ads.AdsManager.AdFree ? "Weiterspielen" : "Weiterspielen (Video)", go, new Vector2(0.5f, 0.38f), new Vector2(700, 120), game.RequestRevive, k_Accent);
            MakeButton("Neues Spiel", go, new Vector2(0.5f, 0.22f), new Vector2(700, 110), game.Restart, new Color(0.25f, 0.25f, 0.35f));
            MakeButton("Neu platzieren", go, new Vector2(0.5f, 0.08f), new Vector2(700, 100), game.Replace, new Color(0.18f, 0.18f, 0.25f));
        }

        static RectTransform MakeRect(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static TextMeshProUGUI AddText(RectTransform rt, float size, TextAlignmentOptions align)
        {
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.fontSize = size;
            t.alignment = align;
            t.color = Color.white;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        static TextMeshProUGUI MakeText(string name, RectTransform parent, float size, TextAlignmentOptions align, Vector2 aMin, Vector2 aMax)
        {
            var rt = MakeRect(name, parent);
            rt.anchorMin = aMin; rt.anchorMax = aMax;
            rt.offsetMin = new Vector2(20, 0); rt.offsetMax = new Vector2(-20, 0);
            return AddText(rt, size, align);
        }

        static Button MakeButton(string label, RectTransform parent, Vector2 anchor, Vector2 size, UnityEngine.Events.UnityAction onClick, Color color)
        {
            var rt = MakeRect(label, parent);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = size;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => Sfx.Play("ui_tap", 0.7f));
            btn.onClick.AddListener(onClick);
            var textRt = MakeRect("Label", rt);
            Stretch(textRt);
            var t = AddText(textRt, 46, TextAlignmentOptions.Center);
            t.text = label;
            return btn;
        }

        static void SetLabelSize(Button b, float size) => b.GetComponentInChildren<TextMeshProUGUI>().fontSize = size;

        static Sprite s_White;
        static Sprite WhiteSprite()
        {
            if (s_White == null)
                s_White = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            return s_White;
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null)
                return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
    }

    /// <summary>Passt ein RectTransform an die Safe Area (Notch/Kamera-Loch) an.</summary>
    public class SafeArea : MonoBehaviour
    {
        Rect m_Last;

        void Update()
        {
            var area = Screen.safeArea;
            if (area == m_Last || Screen.width == 0)
                return;
            m_Last = area;
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
            rt.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
