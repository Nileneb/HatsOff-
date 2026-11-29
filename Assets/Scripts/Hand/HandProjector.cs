using FunArKiller.Game;
using UnityEngine;

namespace FunArKiller.Hand
{
    /// <summary>
    /// Wählt die Hand-Quelle (KI, sonst Touch) und bestimmt die 3D-Position der Fingerspitze über dem Tisch.
    ///
    /// Höhe über dem Tisch aus der Handgröße: Die Hand wird als ungefähr parallel zur Tischplatte angenommen.
    /// Gesucht ist die Höhe h, in der die Sichtstrahlen durch Handgelenk/Knöchel genau die echten Handmaße ergeben
    /// (monoton → Bisektion). Die echten Maße werden bei der Start-Geste (Hand flach auf dem Tisch, h = 0) gemessen
    /// und gespeichert. Trefferpunkt = Fußpunkt senkrecht unter der Fingerspitze – nicht mehr der Schnitt des
    /// Kamerastrahls mit dem Tisch (der lag bei schwebender Hand deutlich dahinter).
    /// </summary>
    public class HandProjector : MonoBehaviour
    {
        public static HandProjector Instance { get; private set; }

        [SerializeField] Camera arCamera;
        [SerializeField] BlazePalmHandInput aiInput;
        [SerializeField] TouchHandInput touchInput;
        [SerializeField, Tooltip("Touch auch auf dem Gerät erlauben (Debug/Barrierefreiheit)")] bool allowTouchOnDevice = true;
        [SerializeField, Tooltip("Toleranz über den Feldrand hinaus (Meter)")] float fieldMargin = 0.03f;
        [SerializeField, Tooltip("Glättung des Hand-Tempos (höher = direkter)")] float speedSmoothing = 8f;

        [Header("Höhe über dem Tisch")]
        [SerializeField, Tooltip("Startwert: Handgelenk → Mittelfinger-Grundgelenk (m), bis kalibriert")] float defaultPalmLength = 0.09f;
        [SerializeField, Tooltip("Startwert: Zeigefinger- → Kleinfinger-Grundgelenk (m), bis kalibriert")] float defaultKnuckleWidth = 0.07f;
        [SerializeField] float maxHeight = 0.45f;
        [SerializeField, Tooltip("Glättung der Höhe (höher = direkter)")] float heightSmoothing = 10f;

        const string k_PalmKey = "hand_palm_len";
        const string k_KnuckleKey = "hand_knuckle_len";

        public Playfield Field { get; set; }
        public bool HandPresent { get; private set; }
        public bool InField { get; private set; }
        /// <summary>Fußpunkt senkrecht unter der Fingerspitze, auf der Tischebene.</summary>
        public Vector3 WorldPos { get; private set; }
        /// <summary>Fußpunkt im vorigen Frame (für Treffer entlang der ganzen Wischstrecke).</summary>
        public Vector3 PrevWorldPos { get; private set; }
        /// <summary>Geschätzte 3D-Position der Fingerspitze.</summary>
        public Vector3 TipWorld { get; private set; }
        /// <summary>Höhe der Fingerspitze über dem Tisch (m). 0 ohne Landmarks (Touch/nur Handfläche).</summary>
        public float Height { get; private set; }
        public Vector3 Velocity { get; private set; }
        public Vector2 ScreenPos { get; private set; }
        /// <summary>Geglättetes Hand-Tempo (m/s, 3D).</summary>
        public float Speed { get; private set; }
        public HandState State { get; private set; }
        public BlazePalmHandInput Ai => aiInput;
        public bool UsingAi => aiInput != null && aiInput.isActiveAndEnabled && aiInput.IsAvailable;
        public float PalmLength => m_PalmLen;
        public bool Calibrated { get; private set; }
        /// <summary>Aktuelle Hand kommt vom Touchscreen (Debug), nicht aus dem Kamerabild.</summary>
        public bool FromTouch { get; private set; }

        bool m_HadPos;
        float m_PalmLen, m_KnuckleLen;
        float m_CalPalmSum, m_CalKnuckleSum;
        int m_CalCount;

        void Awake()
        {
            Instance = this;
            if (arCamera == null)
                arCamera = Camera.main;
            Calibrated = PlayerPrefs.HasKey(k_PalmKey);
            m_PalmLen = PlayerPrefs.GetFloat(k_PalmKey, defaultPalmLength);
            m_KnuckleLen = PlayerPrefs.GetFloat(k_KnuckleKey, defaultKnuckleWidth);
        }

        void Update()
        {
            var state = ReadState();
            State = state;
            HandPresent = state.present;
            ScreenPos = state.screenPos;

            if (!state.present || Field == null)
            {
                InField = false;
                Velocity = Vector3.zero;
                Speed = 0f;
                Height = 0f;
                m_HadPos = false;
                return;
            }

            var up = Field.transform.up;
            var origin = Field.transform.position;

            // Höhe schätzen (nur mit Landmarks), geglättet.
            var dt = Time.unscaledDeltaTime;
            var targetHeight = state.HasLandmarks && TrySolveHeight(state.landmarks, up, origin, out var h) ? h : 0f;
            Height = m_HadPos ? Mathf.Lerp(Height, targetHeight, 1f - Mathf.Exp(-heightSmoothing * dt)) : targetHeight;

            // Fingerspitze = Sichtstrahl ∩ Ebene in Höhe h; Fußpunkt senkrecht darunter.
            var ray = arCamera.ScreenPointToRay(state.screenPos);
            if (!RayAtHeight(ray, up, origin, Height, out var tip) && !RayAtHeight(ray, up, origin, 0f, out tip))
            {
                InField = false;
                m_HadPos = false;
                return;
            }
            var foot = tip - up * Vector3.Dot(tip - origin, up);

            Velocity = m_HadPos && dt > 0f ? (tip - TipWorld) / dt : Vector3.zero;
            Speed = Mathf.Lerp(Speed, Velocity.magnitude, 1f - Mathf.Exp(-speedSmoothing * dt));
            TipWorld = tip;
            PrevWorldPos = m_HadPos ? WorldPos : foot;
            WorldPos = foot;
            m_HadPos = true;
            InField = Field.Contains(foot, fieldMargin);
        }

        // ---------- Höhe ----------

        bool RayAtHeight(Ray ray, Vector3 up, Vector3 origin, float height, out Vector3 point)
        {
            var plane = new Plane(up, origin + up * height);
            if (plane.Raycast(ray, out var d))
            {
                point = ray.GetPoint(d);
                return true;
            }
            point = default;
            return false;
        }

        /// <summary>Summe der beiden Handmaße, wenn die Hand flach in Höhe h läge (NaN, wenn ein Strahl die Ebene verfehlt).</summary>
        float MeasuredSize(Vector2[] lm, Vector3 up, Vector3 origin, float h, out float palm, out float knuckle)
        {
            palm = knuckle = float.NaN;
            if (!RayAtHeight(arCamera.ScreenPointToRay(lm[HandLandmark.Wrist]), up, origin, h, out var w) ||
                !RayAtHeight(arCamera.ScreenPointToRay(lm[9]), up, origin, h, out var m) ||
                !RayAtHeight(arCamera.ScreenPointToRay(lm[5]), up, origin, h, out var i) ||
                !RayAtHeight(arCamera.ScreenPointToRay(lm[17]), up, origin, h, out var p))
                return float.NaN;
            palm = (m - w).magnitude;
            knuckle = (p - i).magnitude;
            return palm + knuckle;
        }

        /// <summary>Höhe h ∈ [0, max], in der die Hand ihre echte Größe hätte. Je höher, desto kleiner die gemessene Größe.</summary>
        bool TrySolveHeight(Vector2[] lm, Vector3 up, Vector3 origin, out float height)
        {
            height = 0f;
            var target = m_PalmLen + m_KnuckleLen;
            var camHeight = Vector3.Dot(arCamera.transform.position - origin, up);
            var hi = Mathf.Min(maxHeight, camHeight - 0.08f);
            if (hi <= 0f)
                return false;

            var atTable = MeasuredSize(lm, up, origin, 0f, out _, out _);
            if (float.IsNaN(atTable))
                return false;
            if (atTable <= target) // wirkt kleiner als flach auf dem Tisch → liegt auf (oder Messfehler)
                return true;
            var atTop = MeasuredSize(lm, up, origin, hi, out _, out _);
            if (!float.IsNaN(atTop) && atTop >= target)
            {
                height = hi;
                return true;
            }

            float lo = 0f;
            for (var it = 0; it < 18; it++)
            {
                var mid = (lo + hi) * 0.5f;
                var size = MeasuredSize(lm, up, origin, mid, out _, out _);
                if (float.IsNaN(size) || size < target)
                    hi = mid;
                else
                    lo = mid;
            }
            height = (lo + hi) * 0.5f;
            return true;
        }

        // ---------- Kalibrierung (Start-Geste: Hand flach aufs Feld) ----------

        /// <summary>Während die Hand zum Start flach auf dem Feld liegt: echte Handmaße aufnehmen (h = 0).</summary>
        public void SampleFlatHand()
        {
            if (Field == null || !InField || !State.HasLandmarks)
                return;
            var size = MeasuredSize(State.landmarks, Field.transform.up, Field.transform.position, 0f, out var palm, out var knuckle);
            if (float.IsNaN(size))
                return;
            m_CalPalmSum += palm;
            m_CalKnuckleSum += knuckle;
            m_CalCount++;
        }

        /// <summary>Kalibrierung übernehmen (genug plausible Messungen) und speichern.</summary>
        public void FinishCalibration()
        {
            if (m_CalCount >= 10)
            {
                var palm = m_CalPalmSum / m_CalCount;
                var knuckle = m_CalKnuckleSum / m_CalCount;
                if (palm > 0.05f && palm < 0.13f && knuckle > 0.04f && knuckle < 0.11f)
                {
                    // Gleitend mitteln, falls schon kalibriert (eine schiefe Messung zerstört nichts).
                    m_PalmLen = Calibrated ? Mathf.Lerp(m_PalmLen, palm, 0.5f) : palm;
                    m_KnuckleLen = Calibrated ? Mathf.Lerp(m_KnuckleLen, knuckle, 0.5f) : knuckle;
                    Calibrated = true;
                    PlayerPrefs.SetFloat(k_PalmKey, m_PalmLen);
                    PlayerPrefs.SetFloat(k_KnuckleKey, m_KnuckleLen);
                    PlayerPrefs.Save();
                    if (Debug.isDebugBuild)
                        Debug.Log($"[Hand] kalibriert: Handlänge {m_PalmLen * 100f:F1} cm, Knöchelbreite {m_KnuckleLen * 100f:F1} cm ({m_CalCount} Messungen)");
                }
                else if (Debug.isDebugBuild)
                    Debug.Log($"[Hand] Kalibrierung verworfen: {palm * 100f:F1} / {knuckle * 100f:F1} cm");
            }
            m_CalPalmSum = m_CalKnuckleSum = 0f;
            m_CalCount = 0;
        }

        HandState ReadState()
        {
            var useTouch = Application.isEditor || allowTouchOnDevice || !UsingAi;
            FromTouch = useTouch && touchInput != null && touchInput.Current.present;
            if (FromTouch)
                return touchInput.Current;
            if (UsingAi)
                return aiInput.Current;
            return HandState.None;
        }
    }
}
