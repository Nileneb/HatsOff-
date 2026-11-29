using UnityEngine;

namespace FunArKiller.FX
{
    /// <summary>
    /// Faust-Einschlag: Ein Feuerring läuft vom Einschlag über die Tischplatte nach außen und lässt
    /// brennenden Boden zurück, der langsam verglüht. Partikel werden pro Frame direkt auf dem Ring emittiert
    /// (der Ring folgt einer Ease-Out-Kurve, Dichte ∝ Umfang). Unskalierte Zeit, zerstört sich selbst.
    /// </summary>
    public class FireRingFx : MonoBehaviour
    {
        const float k_SpreadTime = 0.55f;   // bis der Ring den vollen Radius erreicht
        const float k_BurnTime = 1.6f;      // so lange flackert der überstrichene Boden nach
        const float k_FrontDensity = 900f;  // Flammen pro Meter Ringumfang und Sekunde
        const float k_GroundRate = 260f;    // Glutflammen pro m² und Sekunde

        float m_Radius;
        float m_Start;
        float m_PrevR;
        ParticleSystem m_Front, m_Ground, m_Embers;

        public static void Spawn(Vector3 position, Vector3 up, float radius)
        {
            var go = new GameObject("FireRing");
            go.transform.SetPositionAndRotation(position + up * 0.003f, Quaternion.FromToRotation(Vector3.up, up));
            var fx = go.AddComponent<FireRingFx>();
            fx.m_Radius = radius;
        }

        void Start()
        {
            m_Start = Time.unscaledTime;
            var s = m_Radius;
            // Front: kräftige, hochschlagende Flammen.
            m_Front = MakeSystem("Front", 1500, s * 0.22f, s * 0.42f, 0.35f, 0.6f,
                new Color(1f, 0.85f, 0.4f), new Color(1f, 0.4f, 0.05f));
            // Boden: kleinere, ruhigere Flammen im überstrichenen Bereich.
            m_Ground = MakeSystem("Ground", 800, s * 0.1f, s * 0.2f, 0.4f, 0.8f,
                new Color(1f, 0.6f, 0.15f), new Color(0.9f, 0.25f, 0.02f));
            // Funken/Glut, die vom Ring aufsteigen.
            m_Embers = MakeSystem("Embers", 300, 0.002f, 0.005f, 0.6f, 1.1f,
                new Color(1f, 0.9f, 0.6f), new Color(1f, 0.45f, 0.1f));
            Destroy(gameObject, k_SpreadTime + k_BurnTime + 1.2f);
        }

        ParticleSystem MakeSystem(string name, int max, float sizeMin, float sizeMax, float lifeMin, float lifeMax, Color a, Color b)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = max;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.55f, 0.3f), 0.6f), new GradientColorKey(new Color(0.5f, 0.15f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.3f)));
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.03f;
            noise.frequency = 6f;
            noise.scrollSpeed = 1.5f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = FxMaterials.Fire;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        void Update()
        {
            var t = Time.unscaledTime - m_Start;
            var dt = Time.unscaledDeltaTime;
            var spreading = t < k_SpreadTime;
            var k = Mathf.Clamp01(t / k_SpreadTime);
            var r = m_Radius * (1f - (1f - k) * (1f - k) * (1f - k)); // Ease-Out: schnell los, bremst am Rand

            if (spreading)
            {
                // Front: Flammen auf dem Ring, abhängig vom Umfang; leicht nach außen und oben.
                var n = Mathf.CeilToInt(2f * Mathf.PI * Mathf.Max(r, m_Radius * 0.1f) * k_FrontDensity * dt);
                var outSpeed = (r - m_PrevR) / Mathf.Max(dt, 1e-4f) * 0.25f;
                for (var i = 0; i < n; i++)
                {
                    var dir = RandomDir();
                    var rr = Mathf.Lerp(m_PrevR, r, Random.value);
                    Emit(m_Front, dir * rr, dir * outSpeed + Vector3.up * Random.Range(0.04f, 0.12f));
                    if (Random.value < 0.15f)
                        Emit(m_Embers, dir * rr + Vector3.up * 0.005f, dir * Random.Range(0.02f, 0.08f) + Vector3.up * Random.Range(0.12f, 0.3f));
                }
            }

            // Boden brennt hinter der Front nach und verglüht.
            var burnFade = 1f - Mathf.Clamp01((t - k_SpreadTime) / k_BurnTime);
            if (burnFade > 0f && r > 0.005f)
            {
                var area = Mathf.PI * r * r;
                var n = Mathf.FloorToInt(area * k_GroundRate * burnFade * dt + Random.value);
                for (var i = 0; i < n; i++)
                {
                    var p = RandomDir() * (r * Mathf.Sqrt(Random.value));
                    Emit(m_Ground, p, Vector3.up * Random.Range(0.02f, 0.06f));
                }
            }
            m_PrevR = r;
        }

        static Vector3 RandomDir()
        {
            var a = Random.value * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }

        static void Emit(ParticleSystem ps, Vector3 localPos, Vector3 localVel)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = localPos,
                velocity = localVel,
                applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
        }
    }
}
