using UnityEngine;

namespace FunArKiller.FX
{
    /// <summary>
    /// Kleine Explosion auf der Tischplatte: Blitz, Feuerbälle, Funken und eine flache Druckwelle.
    /// Einmal-Effekt, zerstört sich selbst. Läuft in unskalierter Zeit.
    /// </summary>
    public static class ExplosionFx
    {
        public static void Spawn(Vector3 position, Vector3 up, float radius)
        {
            var root = new GameObject("Explosion");
            root.transform.position = position + up * 0.005f;
            root.transform.rotation = Quaternion.FromToRotation(Vector3.up, up);

            Burst(root.transform, "Flash", 1, 0.12f, 0f, radius * 2.2f, radius * 2.6f,
                new Color(1f, 0.95f, 0.8f), new Color(1f, 0.7f, 0.3f), shapeRadius: 0.001f);
            Burst(root.transform, "Fireballs", 40, 0.6f, 0.25f, radius * 0.35f, radius * 0.7f,
                new Color(1f, 0.75f, 0.3f), new Color(1f, 0.35f, 0.05f), shapeRadius: radius * 0.25f, rise: 0.15f);
            Burst(root.transform, "Sparks", 70, 0.8f, 0.7f, 0.003f, 0.006f,
                Color.white, new Color(1f, 0.5f, 0.1f), shapeRadius: radius * 0.1f, gravity: 0.25f);
            Burst(root.transform, "Smoke", 18, 1.2f, 0.08f, radius * 0.5f, radius * 0.9f,
                new Color(0.25f, 0.18f, 0.12f, 0.6f), new Color(0.15f, 0.12f, 0.1f, 0.4f), shapeRadius: radius * 0.3f, rise: 0.06f);
            Shockwave(root.transform, radius);

            Object.Destroy(root, 2.5f);
        }

        static ParticleSystem Burst(Transform parent, string name, int count, float lifetime, float speed, float sizeMin, float sizeMax,
            Color a, Color b, float shapeRadius, float rise = 0f, float gravity = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.duration = 0.1f;
            main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = gravity;
            main.maxParticles = count;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = Mathf.Max(0.0005f, shapeRadius);
            shape.rotation = new Vector3(-90f, 0f, 0f); // Halbkugel zeigt nach oben (lokal +Y)

            if (rise > 0f)
            {
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.y = new ParticleSystem.MinMaxCurve(rise * 0.5f, rise);
                vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            }

            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = 0.15f;
            limit.limit = 0.05f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.3f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.2f, 1f), new Keyframe(1f, 1.3f)));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = FxMaterials.Fire;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            ps.Play();
            return ps;
        }

        /// <summary>Flacher, wachsender Ring auf der Tischebene.</summary>
        static void Shockwave(Transform parent, float radius)
        {
            var go = new GameObject("Shockwave");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.duration = 0.1f;
            main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 0.4f;
            main.startSpeed = 0f;
            main.startSize = radius * 4f;
            main.startColor = new Color(1f, 0.8f, 0.5f, 1f);
            main.maxParticles = 1;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)1) });
            var shape = ps.shape;
            shape.enabled = false;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.1f, 1f, 1f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.sharedMaterial = FxMaterials.Ring;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
        }
    }
}
