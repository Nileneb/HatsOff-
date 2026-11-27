using FunArKiller.Hand;
using UnityEngine;

namespace FunArKiller.FX
{
    /// <summary>
    /// Feuer an der Zeigefingerspitze: Flammenkern + Funken, in Weltkoordinaten simuliert
    /// (schnelles Wischen zieht eine Feuerspur). Läuft in unskalierter Zeit – das Feuer gehört
    /// dem Spieler und brennt auch, wenn die Spielzeit steht. Startet sich selbst, sobald ein HandProjector existiert.
    /// </summary>
    public class FingerFire : MonoBehaviour
    {
        [SerializeField, Tooltip("Abstand der Flamme vor der Tischebene entlang des Sichtstrahls (Finger schwebt über dem Tisch)")]
        float aboveTable = 0.06f;
        [SerializeField] float fallbackDistance = 0.3f;

        ParticleSystem m_Core, m_Sparks;
        Camera m_Camera;
        bool m_Emitting;
        bool m_Whooshed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindAnyObjectByType<HandProjector>() != null && FindAnyObjectByType<FingerFire>() == null)
                new GameObject("FingerFire").AddComponent<FingerFire>();
        }

        void Awake()
        {
            m_Camera = Camera.main;
            m_Core = CreateCore(transform);
            m_Sparks = CreateSparks(transform);
            SetEmitting(false);
        }

        void LateUpdate()
        {
            var hand = HandProjector.Instance;
            var show = hand != null && hand.HandPresent && hand.Field != null;
            if (show)
            {
                if (m_Camera == null)
                    m_Camera = Camera.main;
                // Geschätzte 3D-Fingerspitze; ohne Höhenschätzung (Touch/Handfläche) etwas vor die Tischebene ziehen.
                var tip = hand.TipWorld;
                if (hand.Height <= 0.001f)
                {
                    var toCam = m_Camera.transform.position - tip;
                    tip += toCam.normalized * Mathf.Min(aboveTable, toCam.magnitude * 0.5f);
                }
                transform.position = tip;

                // Intensität folgt der Handgeschwindigkeit (und damit der Spielzeit).
                var speed = Mathf.Clamp01(hand.Speed / 0.6f);
                var inField = hand.InField ? 1f : 0.45f;
                var core = m_Core.emission;
                core.rateOverTime = (45f + 140f * speed) * inField;
                var sparks = m_Sparks.emission;
                sparks.rateOverTime = (4f + 50f * speed) * inField;
                var main = m_Core.main;
                main.startSizeMultiplier = Mathf.Lerp(0.018f, 0.03f, speed) * Mathf.Lerp(0.7f, 1f, inField);

                if (speed > 0.75f && !m_Whooshed)
                {
                    m_Whooshed = true;
                    Sfx.Play("fire_whoosh", 0.7f);
                }
                else if (speed < 0.4f)
                    m_Whooshed = false;
            }
            Sfx.Loop("fire_loop", show ? (hand.InField ? 0.55f : 0.25f) : 0f);
            SetEmitting(show);
        }

        void SetEmitting(bool on)
        {
            if (on == m_Emitting)
                return;
            m_Emitting = on;
            var a = m_Core.emission; a.enabled = on;
            var b = m_Sparks.emission; b.enabled = on;
        }

        static ParticleSystem Base(string name, Transform parent, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = FxMaterials.Fire;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = -10f;
            return ps;
        }

        static ParticleSystem CreateCore(Transform parent)
        {
            var ps = Base("FlameCore", parent, 400);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.04f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1f);
            main.startSizeMultiplier = 0.022f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.55f, 0.15f));
            var shape = ps.shape;
            shape.radius = 0.004f;

            // Flammen steigen auf (Welt-oben).
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.04f;
            noise.frequency = 3f;
            noise.scrollSpeed = 1.5f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.1f), 0.35f), new GradientColorKey(new Color(0.8f, 0.12f, 0.03f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.15f)));

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-2f, 2f);

            var emission = ps.emission;
            emission.rateOverDistance = 250f; // Feuerspur beim Wischen
            ps.Play();
            return ps;
        }

        static ParticleSystem CreateSparks(Transform parent)
        {
            var ps = Base("Sparks", parent, 150);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.18f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.002f, 0.004f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.5f), new Color(1f, 0.5f, 0.1f));
            main.gravityModifier = -0.02f;
            var shape = ps.shape;
            shape.radius = 0.006f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.4f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.08f;
            noise.frequency = 4f;
            ps.Play();
            return ps;
        }
    }
}
