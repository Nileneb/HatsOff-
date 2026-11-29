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

        static Material s_Board;

        /// <summary>Blickdichte Platte: Basalt-Fliesen (prozedurale Textur, 1 UV = 1 Kachelblock à 4×4 Fliesen).</summary>
        public static Material Board
        {
            get
            {
                if (s_Board == null)
                {
                    s_Board = new Material(Load("FX_Board")) { name = "FX_Board (Instanz)" };
                    s_Board.SetTexture("_MainTex", StoneTiles());
                }
                return s_Board;
            }
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                var h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Kachelbare Value-Noise (Periode p Zellen).</summary>
        static float Noise(float x, float y, int p, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int Wx(int v) => ((v % p) + p) % p;
            var a = Hash(Wx(x0), Wx(y0), seed); var b = Hash(Wx(x0 + 1), Wx(y0), seed);
            var c = Hash(Wx(x0), Wx(y0 + 1), seed); var d = Hash(Wx(x0 + 1), Wx(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static Texture2D StoneTiles()
        {
            const int n = 512, tiles = 4;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "BoardStone", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var px = new Color32[n * n];
            var baseCol = new Color(0.20f, 0.19f, 0.22f);
            var warm = new Color(0.30f, 0.20f, 0.15f);
            var cool = new Color(0.14f, 0.16f, 0.21f);
            var grout = new Color(0.035f, 0.03f, 0.04f);
            const float tileSize = (float)n / tiles;
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                // Versetzte Reihen (Mauerverband).
                var row = Mathf.FloorToInt(y / tileSize);
                var xs = x + (row % 2) * tileSize * 0.5f;
                var col = Mathf.FloorToInt(xs / tileSize) % tiles;
                var lx = (xs % tileSize) / tileSize;
                var ly = (y % tileSize) / tileSize;
                var edge = Mathf.Min(Mathf.Min(lx, 1f - lx), Mathf.Min(ly, 1f - ly)); // 0 = Fuge

                // Fliesenfarbe variiert pro Fliese.
                var hv = Hash(col, row, 7);
                var tile = Color.Lerp(Color.Lerp(cool, baseCol, hv), warm, Hash(col, row, 13) * 0.35f);
                var u = (float)x / n; var v = (float)y / n;
                var grain = Noise(u * 64f, v * 64f, 64, 1) * 0.5f + Noise(u * 16f, v * 16f, 16, 2) * 0.35f + Noise(u * 128f, v * 128f, 128, 3) * 0.15f;
                tile *= (0.7f + 0.6f * grain) * 1.3f;
                // Risse/Flecken.
                var stain = Noise(u * 8f, v * 8f, 8, 5);
                tile *= Mathf.Lerp(0.8f, 1.05f, stain);
                // Fase: oben/links heller, unten/rechts dunkler.
                const float bevel = 0.07f;
                if (edge < bevel)
                {
                    var k = edge / bevel;
                    var light = (lx < bevel || ly > 1f - bevel) ? 1.25f : 0.65f;
                    tile *= Mathf.Lerp(light, 1f, k);
                }
                var g = Mathf.Clamp01((edge + (Noise(u * 96f, v * 96f, 96, 9) - 0.5f) * 0.01f - 0.012f) / 0.018f);
                g = g * g * (3f - 2f * g);
                var cFinal = Color.Lerp(grout, tile, g);
                px[y * n + x] = cFinal;
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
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
