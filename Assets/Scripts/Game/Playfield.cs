using FunArKiller.FX;
using UnityEngine;

namespace FunArKiller.Game
{
    /// <summary>
    /// Das auf dem Tisch platzierte Spielfeld. Baut seine Visuals selbst (Platte + Basis),
    /// damit das MVP ohne Prefab-Arbeit auskommt. Lokale XZ-Ebene = Tischfläche.
    /// Die Basis ist ein Loch in der Tischplatte: Eine unsichtbare Tiefenmaske auf Tischhöhe verdeckt
    /// alles unter der Platte (das Kamerabild bleibt sichtbar) – nur durch die Lochöffnung sieht man hinein.
    /// </summary>
    public class Playfield : MonoBehaviour
    {
        public Vector2 halfExtents = new(0.2f, 0.2f);
        public HomeBase BaseInstance { get; private set; }

        /// <summary>Halbe Kantenlänge der quadratischen Lochöffnung (Meter).</summary>
        public float PitHalfSize { get; private set; }
        /// <summary>Lochtiefe unter der Tischebene (Meter).</summary>
        public float PitDepth { get; private set; }

        const float k_BoardThickness = 0.004f;

        public static Playfield Create(Vector3 position, Quaternion rotation, Vector2 halfExtents, Material boardMaterial, Material baseMaterial,
            float pitHalfSize = 0.045f, float pitDepth = 0.3f)
        {
            var go = new GameObject("Playfield");
            go.transform.SetPositionAndRotation(position, rotation);
            var field = go.AddComponent<Playfield>();
            field.halfExtents = halfExtents;
            field.PitHalfSize = pitHalfSize;
            field.PitDepth = pitDepth;

            // Halbtransparente Platte – als Rahmen um das Loch (4 Streifen).
            field.m_BoardMaterial = boardMaterial;
            field.m_Board = new GameObject("Board").transform;
            field.m_Board.SetParent(go.transform, false);
            field.BuildBoard();

            // Tiefenmaske (unsichtbar) knapp unter der Plattenoberfläche, mit Loch.
            var mask = new GameObject("TableMask").transform;
            mask.SetParent(go.transform, false);
            // Nur so groß wie das Feld: Kletterer an der Tisch-Front (unterhalb der Platte, außerhalb des Felds) bleiben sichtbar.
            AddMesh(mask.gameObject, FrameMesh(halfExtents, pitHalfSize, k_BoardThickness * 0.75f), FxMaterials.DepthMask);
            field.m_Mask = mask.GetComponent<MeshFilter>();

            // Loch-Innenraum: Wände glühen oben, werden nach unten schwarz.
            var pit = new GameObject("Pit");
            pit.transform.SetParent(go.transform, false);
            AddMesh(pit, PitMesh(pitHalfSize, pitDepth, k_BoardThickness * 0.75f), FxMaterials.VertexColor);

            // Glühender Rand = die Basis (HomeBase wackelt bei Treffern, färbt sich mit sinkenden HP).
            var rim = new GameObject("Base");
            rim.transform.SetParent(go.transform, false);
            rim.transform.localPosition = new Vector3(0f, k_BoardThickness + 0.0005f, 0f);
            var rimMat = new Material(FxMaterials.VertexColor);
            AddMesh(rim, RimMesh(pitHalfSize, 0.008f, 0.006f), rimMat);
            field.BaseInstance = rim.AddComponent<HomeBase>();
            field.BaseInstance.radius = pitHalfSize;
            field.BaseInstance.SetRimMaterial(rimMat);

            return field;
        }

        float m_QuakeUntil, m_QuakeDuration, m_QuakeAmp;
        Vector3 m_QuakeRest;
        bool m_Quaking;

        /// <summary>
        /// Boden bebt: das ganze Feld (Platte, Loch, Gegner) zittert kurz, abklingend.
        /// Läuft in unskalierter Zeit. origin ist für spätere lokale Effekte reserviert.
        /// </summary>
        public void Quake(Vector3 origin, float duration, float amplitude)
        {
            if (!m_Quaking)
                m_QuakeRest = transform.localPosition;
            m_Quaking = true;
            m_QuakeDuration = duration;
            m_QuakeUntil = Time.unscaledTime + duration;
            m_QuakeAmp = amplitude;
        }

        void LateUpdate()
        {
            if (!m_Quaking)
                return;
            var left = m_QuakeUntil - Time.unscaledTime;
            if (left <= 0f)
            {
                m_Quaking = false;
                transform.localPosition = m_QuakeRest;
                return;
            }
            var k = left / m_QuakeDuration; // 1 → 0
            var t = Time.unscaledTime * 55f;
            var offset = new Vector3(Mathf.Sin(t * 1.3f) * 0.4f, Mathf.Abs(Mathf.Sin(t)), Mathf.Cos(t * 1.7f) * 0.4f) * (m_QuakeAmp * k * k);
            transform.localPosition = m_QuakeRest + transform.localRotation * offset; // Offset in Feld-Achsen (y = Tisch-oben)
        }

        Transform m_Board;
        Material m_BoardMaterial;
        MeshFilter m_Mask;

        /// <summary>Kante des Felds (lokal): 0 = +Z (hinten), 1 = −Z (vorne), 2 = +X, 3 = −X.</summary>
        public enum EdgeKind { Open, Climb, Wall }

        /// <summary>Was an jeder Kante liegt: offen, Tisch-Front (Gegner klettern hoch) oder Wand (kein Spawn).</summary>
        public readonly EdgeKind[] Edges = { EdgeKind.Open, EdgeKind.Open, EdgeKind.Open, EdgeKind.Open };
        /// <summary>Kletterhöhe je Kante (m, wie weit die Front unter die Platte reicht).</summary>
        public readonly float[] EdgeDepth = new float[4];

        public static Vector3 EdgeNormal(int edge) => edge switch
        {
            0 => Vector3.forward,
            1 => Vector3.back,
            2 => Vector3.right,
            _ => Vector3.left,
        };

        public void SetEdges(EdgeKind[] kinds, float[] depths)
        {
            for (var i = 0; i < 4; i++)
            {
                Edges[i] = kinds[i];
                EdgeDepth[i] = depths[i];
            }
        }

        public struct SpawnPoint
        {
            public Vector3 local;     // Feld-Lokalraum (beim Klettern: Füße unterhalb der Platte)
            public bool climb;
            public Vector3 outward;   // Kanten-Normale nach außen (lokal)
        }

        /// <summary>
        /// Spawnpunkt: Gibt es eine Tisch-Front, klettern die meisten Gegner dort hoch; Wände sind tabu.
        /// </summary>
        public SpawnPoint RandomSpawn(float bodyRadius, float climbShare = 0.65f)
        {
            int climbCount = 0, openCount = 0;
            for (var i = 0; i < 4; i++)
            {
                if (Edges[i] == EdgeKind.Climb) climbCount++;
                else if (Edges[i] == EdgeKind.Open) openCount++;
            }
            var wantClimb = climbCount > 0 && (openCount == 0 || Random.value < climbShare);
            var pick = Random.Range(0, wantClimb ? climbCount : Mathf.Max(1, openCount));
            var edge = 1;
            for (var i = 0; i < 4; i++)
            {
                var ok = wantClimb ? Edges[i] == EdgeKind.Climb : Edges[i] != EdgeKind.Wall;
                if (ok && pick-- == 0) { edge = i; break; }
            }

            var n = EdgeNormal(edge);
            var along = edge < 2 ? Vector3.right * halfExtents.x : Vector3.forward * halfExtents.y;
            var onEdge = new Vector3(n.x * halfExtents.x, 0f, n.z * halfExtents.y) + along * Random.Range(-0.85f, 0.85f);
            if (wantClimb)
                return new SpawnPoint { local = onEdge + n * bodyRadius - Vector3.up * EdgeDepth[edge], climb = true, outward = n };
            onEdge.y = 0.02f;
            return new SpawnPoint { local = onEdge, climb = false, outward = n };
        }

        /// <summary>Feldgröße ändern (z. B. wenn die erkannte Tischfläche noch wächst). Loch und Maske bleiben.</summary>
        public void Resize(Vector2 newHalfExtents)
        {
            halfExtents = newHalfExtents;
            if (m_Mask != null)
            {
                var old = m_Mask.sharedMesh;
                m_Mask.sharedMesh = FrameMesh(halfExtents, PitHalfSize, k_BoardThickness * 0.75f);
                if (old != null)
                    Destroy(old);
            }
            for (var i = m_Board.childCount - 1; i >= 0; i--)
                Destroy(m_Board.GetChild(i).gameObject);
            BuildBoard();
        }

        void BuildBoard()
        {
            BuildFrame(m_Board, halfExtents, PitHalfSize, k_BoardThickness * 0.5f, (name, centre, size) =>
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name = name;
                Destroy(piece.GetComponent<Collider>());
                piece.transform.SetParent(m_Board, false);
                piece.transform.localPosition = centre;
                piece.transform.localScale = new Vector3(size.x, k_BoardThickness, size.y);
                if (m_BoardMaterial != null)
                    piece.GetComponent<Renderer>().sharedMaterial = m_BoardMaterial;
            });
        }

        /// <summary>Basis-Position in Feld-Lokalkoordinaten (auf Plattenhöhe, y = 0).</summary>
        public Vector3 BaseLocalPosition
        {
            get
            {
                var p = BaseInstance != null ? BaseInstance.transform.localPosition : Vector3.zero;
                p.y = 0f;
                return p;
            }
        }

        public bool Contains(Vector3 worldPos, float margin = 0f)
        {
            var local = transform.InverseTransformPoint(worldPos);
            return Mathf.Abs(local.x) <= halfExtents.x + margin && Mathf.Abs(local.z) <= halfExtents.y + margin;
        }

        /// <summary>Zufälliger Punkt auf dem Feldrand (Welt), knapp über der Platte.</summary>
        public Vector3 RandomEdgePoint()
        {
            var t = Random.Range(-1f, 1f);
            var local = Random.Range(0, 4) switch
            {
                0 => new Vector3(t * halfExtents.x, 0f, halfExtents.y),
                1 => new Vector3(t * halfExtents.x, 0f, -halfExtents.y),
                2 => new Vector3(halfExtents.x, 0f, t * halfExtents.y),
                _ => new Vector3(-halfExtents.x, 0f, t * halfExtents.y),
            };
            local.y = 0.02f;
            return transform.TransformPoint(local);
        }

        // ---------- Geometrie ----------

        /// <summary>Zerlegt ein Rechteck (outer) mit quadratischem Loch (hole) in 4 Streifen: (Name, Mitte, Größe XZ).</summary>
        static void BuildFrame(Transform parent, Vector2 outer, float hole, float y, System.Action<string, Vector3, Vector2> make)
        {
            var stripDepth = outer.y - hole;
            make("North", new Vector3(0f, y, hole + stripDepth * 0.5f), new Vector2(outer.x * 2f, stripDepth));
            make("South", new Vector3(0f, y, -(hole + stripDepth * 0.5f)), new Vector2(outer.x * 2f, stripDepth));
            var stripWidth = outer.x - hole;
            make("East", new Vector3(hole + stripWidth * 0.5f, y, 0f), new Vector2(stripWidth, hole * 2f));
            make("West", new Vector3(-(hole + stripWidth * 0.5f), y, 0f), new Vector2(stripWidth, hole * 2f));
        }

        /// <summary>Flacher Rahmen (Quadrat outer mit Loch hole) als ein Mesh auf Höhe y.</summary>
        static Mesh FrameMesh(Vector2 outer, float hole, float y)
        {
            var b = new MeshBuilder();
            BuildFrame(null, outer, hole, y, (_, c, s) =>
            {
                var hx = s.x * 0.5f; var hz = s.y * 0.5f;
                b.Quad(c + new Vector3(-hx, 0, -hz), c + new Vector3(-hx, 0, hz), c + new Vector3(hx, 0, hz), c + new Vector3(hx, 0, -hz), Color.black, Color.black);
            });
            return b.ToMesh("TableMask");
        }

        static Mesh PitMesh(float h, float depth, float top)
        {
            var glow = new Color(0.55f, 0.18f, 0.02f);
            var mid = new Color(0.12f, 0.03f, 0.01f);
            var b = new MeshBuilder();
            var corners = new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) };
            for (var i = 0; i < 4; i++)
            {
                var a = corners[i]; var c = corners[(i + 1) % 4];
                // Oberes Drittel: Glut → dunkel, darunter: dunkel → schwarz.
                var y0 = top; var y1 = top - depth * 0.3f; var y2 = top - depth;
                b.Quad(a + Vector3.up * y1, a + Vector3.up * y0, c + Vector3.up * y0, c + Vector3.up * y1, mid, glow);
                b.Quad(a + Vector3.up * y2, a + Vector3.up * y1, c + Vector3.up * y1, c + Vector3.up * y2, Color.black, mid);
            }
            b.Quad(corners[0] + Vector3.up * (top - depth), corners[1] + Vector3.up * (top - depth),
                corners[2] + Vector3.up * (top - depth), corners[3] + Vector3.up * (top - depth), Color.black, Color.black);
            return b.ToMesh("Pit");
        }

        /// <summary>Leicht erhöhter, glühender Rahmen um die Öffnung (innen hell, außen dunkler).</summary>
        static Mesh RimMesh(float hole, float width, float height)
        {
            var inner = new Color(1f, 0.75f, 0.3f);
            var outer = new Color(1f, 0.35f, 0.05f);
            var b = new MeshBuilder();
            var o = hole + width;
            var ci = new[] { new Vector3(-hole, height, -hole), new Vector3(-hole, height, hole), new Vector3(hole, height, hole), new Vector3(hole, height, -hole) };
            var co = new[] { new Vector3(-o, 0, -o), new Vector3(-o, 0, o), new Vector3(o, 0, o), new Vector3(o, 0, -o) };
            for (var i = 0; i < 4; i++)
            {
                var j = (i + 1) % 4;
                b.Quad(co[i], ci[i], ci[j], co[j], outer, inner, inner, outer);
                // Innenkante (kurz nach unten), damit der Rand von schräg oben Volumen hat.
                b.Quad(ci[i] + Vector3.down * height * 1.5f, ci[i], ci[j], ci[j] + Vector3.down * height * 1.5f, outer, inner, inner, outer);
            }
            return b.ToMesh("Rim");
        }

        static void AddMesh(GameObject go, Mesh mesh, Material mat)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        class MeshBuilder
        {
            readonly System.Collections.Generic.List<Vector3> m_V = new();
            readonly System.Collections.Generic.List<Color> m_C = new();
            readonly System.Collections.Generic.List<int> m_T = new();

            /// <summary>Quad a-b-c-d; Farben: a/d = bottom, b/c = top (oder einzeln).</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color bottom, Color top) => Quad(a, b, c, d, bottom, top, top, bottom);

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
            {
                var i = m_V.Count;
                m_V.Add(a); m_V.Add(b); m_V.Add(c); m_V.Add(d);
                m_C.Add(ca); m_C.Add(cb); m_C.Add(cc); m_C.Add(cd);
                m_T.Add(i); m_T.Add(i + 1); m_T.Add(i + 2);
                m_T.Add(i); m_T.Add(i + 2); m_T.Add(i + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(m_V);
                m.SetColors(m_C);
                m.SetTriangles(m_T, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
