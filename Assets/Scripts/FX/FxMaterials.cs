using UnityEngine;

namespace FunArKiller.FX
{
    /// <summary>
    /// Effekt-Materialien aus Assets/Resources/FX (dadurch landen die zugehörigen Shader sicher im Build).
    /// </summary>
    public static class FxMaterials
    {
        static Material s_DepthMask, s_VertexColor, s_Fire, s_Ring;
        static Texture2D s_SoftDot, s_RingTex;

        public static Material DepthMask => s_DepthMask ??= Load("FX_DepthMask");
        public static Material VertexColor => s_VertexColor ??= Load("FX_VertexColor");

        /// <summary>Additives Partikelmaterial mit prozeduraler weicher Scheibe.</summary>
        public static Material Fire
        {
            get
            {
                if (s_Fire == null)
                {
                    s_Fire = new Material(Load("FX_Fire")) { name = "FX_Fire (Instanz)" };
                    s_Fire.SetTexture("_MainTex", SoftDot);
                }
                return s_Fire;
            }
        }

        /// <summary>Additiver Ring (Druckwelle).</summary>
        public static Material Ring
        {
            get
            {
                if (s_Ring == null)
                {
                    s_Ring = new Material(Load("FX_Fire")) { name = "FX_Ring (Instanz)" };
                    s_Ring.SetTexture("_MainTex", RingTex);
                }
                return s_Ring;
            }
        }

        static Texture2D RingTex
        {
            get
            {
                if (s_RingTex != null)
                    return s_RingTex;
                const int n = 128;
                s_RingTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Ring", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var dx = (x + 0.5f) / n * 2f - 1f;
                    var dy = (y + 0.5f) / n * 2f - 1f;
                    var r = Mathf.Sqrt(dx * dx + dy * dy);
                    var band = Mathf.Clamp01(1f - Mathf.Abs(r - 0.85f) / 0.12f); // heller Ring bei 85 % Radius
                    var inner = Mathf.Clamp01(1f - r) * 0.25f;                   // leichter Schimmer innen
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(band * band + inner)));
                }
                s_RingTex.SetPixels32(px);
                s_RingTex.Apply(false, true);
                return s_RingTex;
            }
        }

        static Material Load(string name)
        {
            var m = Resources.Load<Material>("FX/" + name);
            if (m == null)
                Debug.LogError($"[FX] Material Resources/FX/{name} fehlt");
            return m;
        }

        static Texture2D SoftDot
        {
            get
            {
                if (s_SoftDot != null)
                    return s_SoftDot;
                const int n = 64;
                s_SoftDot = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var dx = (x + 0.5f) / n * 2f - 1f;
                    var dy = (y + 0.5f) / n * 2f - 1f;
                    var d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    var a = (byte)(255 * d * d);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
                s_SoftDot.SetPixels32(px);
                s_SoftDot.Apply(false, true);
                return s_SoftDot;
            }
        }
    }
}
