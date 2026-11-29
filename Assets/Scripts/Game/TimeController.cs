using FunArKiller.FX;
using FunArKiller.Hand;
using UnityEngine;
using UnityEngine.Rendering;

namespace FunArKiller.Game
{
    /// <summary>
    /// Kernmechanik: Spielzeit läuft nur mit Hand im Spielfeld – und umso schneller, je schneller sich die Hand bewegt.
    /// Hand weg → fast Stillstand. Hand ruhig im Feld → Zeitlupe. Schnelle Bewegung → bis über Echtzeit.
    /// Entsättigungs-Volume und Pitch-Shift als Feedback. Außerhalb einer Welle läuft die Zeit normal.
    /// </summary>
    public class TimeController : MonoBehaviour
    {
        [SerializeField, Range(0f, 0.2f), Tooltip("Zeit ohne Hand im Feld")] float frozenScale = 0.02f;
        [SerializeField, Range(0f, 1f), Tooltip("Zeit bei ruhiger Hand im Feld")] float idleInFieldScale = 0.15f;
        [SerializeField, Tooltip("Hand-Tempo (m/s), bei dem die Zeit normal (1×) läuft")] float speedForRealtime = 0.3f;
        [SerializeField, Tooltip("Obergrenze der Zeit bei sehr schneller Hand")] float maxScale = 1.75f;
        [SerializeField, Tooltip("Wie schnell die Zeit hochfährt (pro Sekunde)")] float rampUp = 10f;
        [SerializeField, Tooltip("Wie schnell die Zeit abbremst (pro Sekunde)")] float rampDown = 4f;
        [SerializeField, Tooltip("Optional: Volume mit Entsättigung/Vignette, Gewicht = Einfrier-Grad")] Volume frozenVolume;
        [SerializeField, Tooltip("Optional: zusätzliche Musikquelle (Pitch bleibt 1)")] AudioSource music;

        public bool Active { get; set; }

        /// <summary>0 = Zeit läuft (≥1×), 1 = eingefroren.</summary>
        public float FrozenAmount { get; private set; }

        const float k_DefaultFixedDelta = 0.02f;
        bool m_FrozenSoundState;

        void Update()
        {
            var target = TargetScale();
            var current = Time.timeScale;
            var rate = target > current ? rampUp : rampDown;
            var scale = Mathf.MoveTowards(current, target, rate * Time.unscaledDeltaTime);
            Time.timeScale = scale;
            Time.fixedDeltaTime = k_DefaultFixedDelta * Mathf.Max(scale, 0.05f);

            FrozenAmount = Mathf.Clamp01(Mathf.InverseLerp(1f, frozenScale, scale));
            if (frozenVolume != null)
                frozenVolume.weight = FrozenAmount;
            // Musik bleibt in Originaltempo/-tonhöhe (Pitch-Kopplung nervt auf Dauer); Zeitstopp nur als Dämpfung.
            if (music != null)
                music.pitch = 1f;
            Sfx.MusicMuffle(Active ? FrozenAmount : 0f);

            // Zeitstopp hörbar machen: Ein-/Ausfrieren + Dröhnen, solange die Zeit steht.
            if (Active)
            {
                if (!m_FrozenSoundState && FrozenAmount > 0.85f)
                {
                    m_FrozenSoundState = true;
                    Sfx.Play("time_freeze", 0.8f, pitchJitter: 0f);
                }
                else if (m_FrozenSoundState && FrozenAmount < 0.4f)
                {
                    m_FrozenSoundState = false;
                    Sfx.Play("time_resume", 0.8f, pitchJitter: 0f);
                }
            }
            else
                m_FrozenSoundState = false;
            Sfx.Loop("time_frozen_loop", Active ? FrozenAmount * 0.5f : 0f);
        }

        float TargetScale()
        {
            if (!Active)
                return 1f;
            var hand = HandProjector.Instance;
            if (hand == null || !hand.InField)
                return frozenScale;
            var t = hand.Speed / Mathf.Max(speedForRealtime, 0.01f); // 0 = ruhig, 1 = Echtzeit
            return Mathf.Min(maxScale, idleInFieldScale + (1f - idleInFieldScale) * t);
        }

        void OnDisable()
        {
            Time.timeScale = 1f;
            Time.fixedDeltaTime = k_DefaultFixedDelta;
        }
    }
}
