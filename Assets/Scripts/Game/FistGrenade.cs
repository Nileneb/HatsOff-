using FunArKiller.FX;
using FunArKiller.Hand;
using UnityEngine;

namespace FunArKiller.Game
{
    /// <summary>
    /// Faust-Granate: Faust erkennen (Landmarks: Fingerspitzen eingerollt) und auf den Tisch schlagen
    /// → Explosion mit großem Radius, Boden bebt. Pro Welle +3 (GameManager), sammelbar.
    /// Auslöser: Faust + kurzer schneller Schlag, der abrupt stoppt – oder Faust ruhig aufs Feld halten.
    /// </summary>
    public class FistGrenade : MonoBehaviour
    {
        [SerializeField] WaveSpawner spawner;

        [Header("Explosion")]
        [SerializeField, Tooltip("Alles darin stirbt (Meter)")] float killRadius = 0.1f;
        [SerializeField, Tooltip("Darüber hinaus weggeschleudert (Meter)")] float pushRadius = 0.2f;
        [SerializeField] float cooldown = 0.8f;

        [Header("Geste")]
        [SerializeField, Tooltip("Finger gilt als eingerollt, wenn Spitze näher am Handgelenk ist als Grundgelenk × Faktor")] float curlFactor = 1.1f;
        [SerializeField, Tooltip("… und die Spitze höchstens so weit (× Handflächenlänge) von der Handflächenmitte entfernt ist")] float curlPalmDist = 0.75f;
        [SerializeField, Tooltip("Mindestens so viele der 4 Finger eingerollt – der Zeigefinger MUSS dabei sein (sonst ist Zeigen = Faust)")] int minCurled = 4;
        [SerializeField, Tooltip("Faust muss so lange (s) stabil erkannt sein, bevor sie zünden kann")] float fistStable = 0.2f;
        [SerializeField, Tooltip("Schlag: Spitzentempo (m/s) davor")] float slamPeakSpeed = 0.35f;
        [SerializeField, Tooltip("Schlag: Tempo, unter dem der Schlag als 'aufgeschlagen' gilt")] float slamStopSpeed = 0.15f;
        [SerializeField, Tooltip("Alternative: Faust so lange ruhig im Feld halten (s)")] float holdToFire = 1.0f;

        public bool FistDetected { get; private set; }

        [SerializeField, Tooltip("Schlag über die Höhe: vorher mindestens so hoch (m) …")] float slamFromHeight = 0.07f;
        [SerializeField, Tooltip("… und jetzt höchstens so hoch (m)")] float slamToHeight = 0.03f;

        float m_PeakSpeed;
        float m_PeakHeight;
        float m_FistSince = -1f;
        float m_NextAllowed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var sp = FindAnyObjectByType<WaveSpawner>();
            if (sp != null && FindAnyObjectByType<FistGrenade>() == null)
                sp.gameObject.AddComponent<FistGrenade>().spawner = sp;
        }

        static readonly int[] s_Tips = { HandLandmark.IndexTip, HandLandmark.MiddleTip, HandLandmark.RingTip, HandLandmark.PinkyTip };
        static readonly int[] s_Mcps = { 5, 9, 13, 17 };

        void Update()
        {
            var hand = HandProjector.Instance;
            var game = GameManager.Instance;
            var wasFist = FistDetected;
            FistDetected = hand != null && hand.HandPresent && IsFist(hand.State.landmarks);

            if (hand == null || game == null || game.Current != GameManager.State.Wave || !hand.InField)
            {
                m_FistSince = -1f;
                m_PeakSpeed = 0f;
                return;
            }

            // Spitzentempo der letzten ~0.3 s (klingt ab).
            m_PeakSpeed = Mathf.Max(m_PeakSpeed * Mathf.Exp(-Time.unscaledDeltaTime / 0.3f), hand.Speed);
            m_PeakHeight = Mathf.Max(m_PeakHeight * Mathf.Exp(-Time.unscaledDeltaTime / 0.4f), hand.Height);

            if (!FistDetected)
            {
                m_FistSince = -1f;
                return;
            }
            if (!wasFist || m_FistSince < 0f)
            {
                m_FistSince = Time.unscaledTime;
                Sfx.Play(game.Grenades > 0 ? "fist_ready" : "fist_empty", 0.8f);
            }
            if (Time.unscaledTime < m_NextAllowed || Time.unscaledTime - m_FistSince < fistStable)
                return;

            var slam = (m_PeakSpeed > slamPeakSpeed && hand.Speed < slamStopSpeed)
                       || (m_PeakHeight > slamFromHeight && hand.Height < slamToHeight); // Faust saust auf den Tisch
            var held = Time.unscaledTime - m_FistSince > holdToFire && hand.Speed < slamStopSpeed;
            if (!slam && !held)
                return;

            m_NextAllowed = Time.unscaledTime + cooldown;
            m_PeakSpeed = 0f;
            m_PeakHeight = 0f;
            m_FistSince = Time.unscaledTime + 10f; // nicht sofort erneut per Halten
            if (!game.TryUseGrenade())
                return;
            Detonate(hand.Field, hand.WorldPos);
        }

        void Detonate(Playfield field, Vector3 worldPos)
        {
            if (Debug.isDebugBuild)
                Debug.Log($"[Faust] BOOM bei {worldPos}");
            var killed = spawner.Explode(worldPos, killRadius, pushRadius);
            ExplosionFx.Spawn(worldPos, field.transform.up, killRadius);
            FireRingFx.Spawn(worldPos, field.transform.up, pushRadius); // Feuerkreis läuft über die getroffene Fläche
            field.Quake(worldPos, 0.45f, 0.012f);
            Haptics.Pulse(150);
            Sfx.Play("fist_explosion", 1f);
            if (killed >= 3)
                Sfx.Play("multi_kill", 0.9f);
        }

        /// <summary>
        /// Faust = Zeigefinger eingerollt UND insgesamt mindestens minCurled Finger (Bildkoordinaten, rotationsunabhängig).
        /// Eingerollt heißt: Spitze nicht weiter vom Handgelenk als das Grundgelenk × curlFactor UND nah an der
        /// Handflächenmitte. Ein gestreckter Finger, der zur Kamera zeigt (verkürzt), liegt trotzdem außerhalb der Handfläche.
        /// </summary>
        bool IsFist(Vector2[] lm)
        {
            if (lm == null || lm.Length < HandLandmark.Count)
                return false;
            var wrist = lm[HandLandmark.Wrist];
            var palmCentre = (lm[0] + lm[5] + lm[9] + lm[13] + lm[17]) / 5f;
            var palmLen = (lm[9] - wrist).magnitude;
            if (palmLen < 1f)
                return false;
            var curled = 0;
            for (var i = 0; i < 4; i++)
            {
                var tip = lm[s_Tips[i]];
                var isCurled = (tip - wrist).magnitude < (lm[s_Mcps[i]] - wrist).magnitude * curlFactor
                               && (tip - palmCentre).magnitude < palmLen * curlPalmDist;
                if (isCurled)
                    curled++;
                else if (i == 0)
                    return false; // Zeigefinger gestreckt = Zielen, nie Faust
            }
            return curled >= minCurled;
        }
    }
}
