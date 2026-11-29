using System.Collections.Generic;
using FunArKiller.Game;
using FunArKiller.Hand;
using UnityEngine;

namespace FunArKiller.FX
{
    /// <summary>
    /// Hintergrund ausschneiden: Vom Kamerabild bleiben nur Spielfeld und Hand sichtbar, außen herum "Leere".
    ///
    /// Ablauf pro Frame (Render-Queue, alles vor der normalen Geometrie):
    ///   1. Fenster (Stencil = 1): Spielfeld-Rechteck auf der Tischebene (Welt) + Hand-Umriss (Bildschirm, aus den Landmarks).
    ///   2. Leere: Vollbild-Quad, nur wo Stencil != 1.
    ///   3. Weicher Rand: Band an der Innenseite der Fenster, blendet das Kamerabild zur Leere über.
    /// Beim Platzieren (noch kein Feld) bleibt das volle Kamerabild sichtbar.
    /// </summary>
    public class BackgroundCutout : MonoBehaviour
    {
        /// <summary>Global an/aus (HUD-Schalter).</summary>
        public static bool Enabled = true;

        [SerializeField, Tooltip("Rand um das Spielfeld, der noch Kamerabild zeigt (m)")] float fieldMargin = 0.05f;
        [SerializeField, Tooltip("Breite des weichen Übergangs am Feldrand (m)")] float fieldFeather = 0.06f;
        [SerializeField, Tooltip("Hand-Umriss: Vergrößerung relativ zur Handgröße")] float handGrow = 0.35f;
        [SerializeField, Tooltip("Hand-Umriss: weicher Rand relativ zur Handgröße")] float handFeather = 0.3f;

        Material m_WindowWorld, m_WindowScreen, m_Fill, m_FeatherWorld, m_FeatherScreen;
        Mesh m_FieldWindowMesh, m_FieldFeatherMesh, m_HandWindowMesh, m_HandFeatherMesh, m_FullScreen;
        Vector3 m_Built = new(-1f, -1f, -1f);
        Vector3[] m_InnerPts = new Vector3[0], m_OuterPts = new Vector3[0];
        readonly List<Vector2> m_Points = new();
        readonly List<Vector2> m_Hull = new();
        readonly List<Vector3> m_V = new();
        readonly List<Color> m_C = new();
        readonly List<int> m_T = new();
        static readonly Bounds s_HugeBounds = new(Vector3.zero, Vector3.one * 10000f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindAnyObjectByType<HandProjector>() != null && FindAnyObjectByType<BackgroundCutout>() == null)
                new GameObject("BackgroundCutout").AddComponent<BackgroundCutout>();
        }

        void Awake()
        {
            m_WindowWorld = Load("FX_CutoutWindow");
            m_WindowScreen = new Material(m_WindowWorld);
            m_WindowScreen.SetFloat("_ScreenSpace", 1f);
            m_WindowScreen.SetFloat("_StencilRef", 2f); // Hand-Bit: dort spart die Platte aus
            m_Fill = Load("FX_VoidFill");
            m_FeatherScreen = Load("FX_VoidFeather");
            m_FeatherWorld = new Material(m_FeatherScreen);
            m_FeatherWorld.SetFloat("_ScreenSpace", 0f);

            m_FullScreen = new Mesh { name = "VoidFullScreen" };
            m_FullScreen.SetVertices(new List<Vector3> { new(-1, -1, 0), new(-1, 1, 0), new(1, 1, 0), new(1, -1, 0) });
            m_FullScreen.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            m_FullScreen.bounds = s_HugeBounds;
            m_FieldWindowMesh = new Mesh { name = "FieldWindow" };
            m_FieldFeatherMesh = new Mesh { name = "FieldFeather" };
            m_HandWindowMesh = new Mesh { name = "HandWindow" };
            m_HandFeatherMesh = new Mesh { name = "HandFeather" };
            m_HandWindowMesh.MarkDynamic();
            m_HandFeatherMesh.MarkDynamic();
        }

        static Material Load(string name)
        {
            var m = Resources.Load<Material>("FX/" + name);
            if (m == null)
                Debug.LogError($"[FX] Material Resources/FX/{name} fehlt");
            return m;
        }

        void LateUpdate()
        {
            var hand = HandProjector.Instance;
            var field = hand != null ? hand.Field : null;
            if (field == null || m_Fill == null)
                return;

            var cam = Camera.main;
            if (cam == null)
                return;
            var screenMatrix = Matrix4x4.TRS(cam.transform.position + cam.transform.forward, cam.transform.rotation, Vector3.one);
            if (!Enabled)
            {
                // Ohne Ausschnitt trotzdem die Hand markieren, sonst verdeckt die Platte sie.
                if (BuildHandMeshes(hand))
                    Graphics.DrawMesh(m_HandWindowMesh, screenMatrix, m_WindowScreen, 0, cam);
                return;
            }

            // 1. Feld-Fenster (Welt, am Feld ausgerichtet).
            var outer = field.halfExtents + Vector2.one * Mathf.Max(fieldMargin, Playfield.BoardMargin);
            var key = new Vector3(outer.x, outer.y, field.TableHeight);
            if ((key - m_Built).sqrMagnitude > 1e-6f)
                BuildFieldMeshes(outer, field.TableHeight);
            var fieldMatrix = Matrix4x4.TRS(field.transform.position + field.transform.up * 0.001f, field.transform.rotation, Vector3.one);
            Graphics.DrawMesh(m_FieldWindowMesh, fieldMatrix, m_WindowWorld, 0, cam);

            // 2. Hand-Fenster (Bildschirm).
            var hasHand = BuildHandMeshes(hand);
            if (hasHand)
                Graphics.DrawMesh(m_HandWindowMesh, screenMatrix, m_WindowScreen, 0, cam);

            // 3. Leere + weiche Ränder.
            Graphics.DrawMesh(m_FullScreen, screenMatrix, m_Fill, 0, cam);
            // Weicher Plattenrand nur ohne Seiten – sonst läge ein dunkles Band zwischen Platte und Tischseite.
            if (field.TableHeight < 0.02f)
                Graphics.DrawMesh(m_FieldFeatherMesh, fieldMatrix, m_FeatherWorld, 0, cam);
            if (hasHand)
                Graphics.DrawMesh(m_HandFeatherMesh, screenMatrix, m_FeatherScreen, 0, cam);
        }

        // ---------- Spielfeld ----------

        /// <summary>Fenster = Tisch-Box: Platte + vier Seiten bis zum Boden (dort klettern die Gegner hoch).</summary>
        void BuildFieldMeshes(Vector2 outer, float height)
        {
            m_Built = new Vector3(outer.x, outer.y, height);
            var inner = new Vector2(Mathf.Max(0.01f, outer.x - fieldFeather), Mathf.Max(0.01f, outer.y - fieldFeather));
            var o = Rect(outer);
            var i = Rect(inner);

            var verts = new List<Vector3>(o);
            var down = Vector3.down * Mathf.Max(0f, height);
            foreach (var v in o)
                verts.Add(v + down);
            var tris = new List<int> { 0, 1, 2, 0, 2, 3 };
            for (var k = 0; k < 4; k++)
            {
                var n = (k + 1) % 4;
                tris.AddRange(new[] { k, n, 4 + n, k, 4 + n, 4 + k });
            }
            m_FieldWindowMesh.Clear();
            m_FieldWindowMesh.SetVertices(verts);
            m_FieldWindowMesh.SetTriangles(tris, 0);
            m_FieldWindowMesh.bounds = s_HugeBounds;

            m_V.Clear(); m_C.Clear(); m_T.Clear();
            AddRing(i, o);
            m_FieldFeatherMesh.Clear();
            m_FieldFeatherMesh.SetVertices(m_V);
            m_FieldFeatherMesh.SetColors(m_C);
            m_FieldFeatherMesh.SetTriangles(m_T, 0);
        }

        static Vector3[] Rect(Vector2 h) => new[]
        {
            new Vector3(-h.x, 0f, -h.y), new Vector3(-h.x, 0f, h.y), new Vector3(h.x, 0f, h.y), new Vector3(h.x, 0f, -h.y),
        };

        /// <summary>Band zwischen innerem (Alpha 0) und äußerem (Alpha 1) Polygon gleicher Eckenzahl.</summary>
        void AddRing(IReadOnlyList<Vector3> inner, IReadOnlyList<Vector3> outer)
        {
            var n = inner.Count;
            var start = m_V.Count;
            for (var k = 0; k < n; k++)
            {
                m_V.Add(inner[k]); m_C.Add(new Color(1, 1, 1, 0));
                m_V.Add(outer[k]); m_C.Add(new Color(1, 1, 1, 1));
            }
            for (var k = 0; k < n; k++)
            {
                var a = start + k * 2;
                var b = start + ((k + 1) % n) * 2;
                m_T.Add(a); m_T.Add(a + 1); m_T.Add(b + 1);
                m_T.Add(a); m_T.Add(b + 1); m_T.Add(b);
            }
        }

        // ---------- Hand ----------

        /// <summary>Konvexe Hülle der Landmarks (+ Handgelenk-Verlängerung), vergrößert; ohne Landmarks ein Kreis um die Handfläche.</summary>
        bool BuildHandMeshes(HandProjector hand)
        {
            if (!hand.HandPresent)
                return false;
            var st = hand.State;
            m_Points.Clear();
            float size;
            if (st.HasLandmarks)
            {
                foreach (var p in st.landmarks)
                    m_Points.Add(p);
                var wrist = st.landmarks[HandLandmark.Wrist];
                var palmVec = wrist - st.landmarks[9];
                m_Points.Add(wrist + palmVec * 0.6f); // etwas Handgelenk/Unterarm mitnehmen
                size = palmVec.magnitude;
            }
            else
            {
                size = Screen.height * 0.06f;
                for (var k = 0; k < 12; k++)
                {
                    var a = k / 12f * Mathf.PI * 2f;
                    m_Points.Add(st.palmScreenPos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * size);
                }
            }

            ConvexHull(m_Points, m_Hull);
            if (m_Hull.Count < 3)
                return false;

            var c = Vector2.zero;
            foreach (var p in m_Hull)
                c += p;
            c /= m_Hull.Count;

            if (m_InnerPts.Length != m_Hull.Count)
            {
                m_InnerPts = new Vector3[m_Hull.Count];
                m_OuterPts = new Vector3[m_Hull.Count];
            }
            var innerPts = m_InnerPts;
            var outerPts = m_OuterPts;
            for (var k = 0; k < m_Hull.Count; k++)
            {
                var d = m_Hull[k] - c;
                var dir = d.sqrMagnitude > 1e-4f ? d.normalized : Vector2.up;
                var inner = m_Hull[k] + dir * size * handGrow;
                var outer = inner + dir * size * handFeather;
                innerPts[k] = ToClip(inner);
                outerPts[k] = ToClip(outer);
            }

            // Fenster = äußerer Umriss (Fächer), Rand = Band innen → außen.
            m_V.Clear(); m_C.Clear(); m_T.Clear();
            m_V.Add(ToClip(c)); m_C.Add(Color.white);
            foreach (var p in outerPts) { m_V.Add(p); m_C.Add(Color.white); }
            for (var k = 0; k < outerPts.Length; k++)
            {
                m_T.Add(0); m_T.Add(1 + k); m_T.Add(1 + (k + 1) % outerPts.Length);
            }
            Apply(m_HandWindowMesh);

            m_V.Clear(); m_C.Clear(); m_T.Clear();
            AddRing(innerPts, outerPts);
            Apply(m_HandFeatherMesh);
            return true;
        }

        void Apply(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(m_V);
            mesh.SetColors(m_C);
            mesh.SetTriangles(m_T, 0);
            mesh.bounds = s_HugeBounds;
        }

        static Vector3 ToClip(Vector2 screen) =>
            new(screen.x / Screen.width * 2f - 1f, screen.y / Screen.height * 2f - 1f, 0f);

        /// <summary>Andrew's Monotone Chain.</summary>
        static void ConvexHull(List<Vector2> pts, List<Vector2> hull)
        {
            hull.Clear();
            pts.Sort(s_ByXY);
            for (var pass = 0; pass < 2; pass++)
            {
                var start = hull.Count;
                for (var i = 0; i < pts.Count; i++)
                {
                    var p = pts[pass == 0 ? i : pts.Count - 1 - i];
                    while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], p) <= 0f)
                        hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
        }

        static readonly System.Comparison<Vector2> s_ByXY = (a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);

        static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
    }
}
