using System;
using System.Collections.Generic;
using FunArKiller.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace FunArKiller.AR
{
    /// <summary>
    /// 1. Flächen erkennen – nur Tisch-Kandidaten werden angezeigt (Boden wird per Höhe ausgefiltert).
    /// 2. Tisch antippen → das Spielfeld deckt die ganze Fläche ab (Mitte, Ausrichtung, Größe der Fläche).
    /// 3. Bis zur ersten Welle wächst das Feld mit der Fläche mit (ARCore erkennt den Tisch nach und nach), dann Lock().
    /// </summary>
    public class PlayfieldPlacer : MonoBehaviour
    {
        [SerializeField] ARRaycastManager raycastManager;
        [SerializeField] ARPlaneManager planeManager;
        [SerializeField] ARAnchorManager anchorManager;
        [SerializeField] Camera arCamera;

        [SerializeField, Tooltip("Ungenutzt seit Flächen-Abdeckung (nur noch Fallback-Vorschau)")] Vector2 fieldHalfExtents = new(0.3f, 0.3f);
        [Header("An den Tisch anpassen")]
        [SerializeField, Tooltip("Feld an Ausrichtung und Größe der erkannten Fläche anpassen")] bool fitToPlane = true;
        [SerializeField, Tooltip("Kleinste halbe Kantenlänge (m)")] float minHalfExtent = 0.15f;
        [SerializeField, Tooltip("Größte halbe Kantenlänge (m)")] float maxHalfExtent = 0.6f;
        [SerializeField, Tooltip("Abstand zur Tischkante (m)")] float edgeMargin = 0.02f;
        [SerializeField, Tooltip("Mitwachsen: so oft (s) wird das Feld an die wachsende Fläche angepasst")] float refitInterval = 0.4f;

        [Header("Boden ausfiltern")]
        [SerializeField, Tooltip("Fläche liegt mehr als so viel (m) unter der Kamera → Boden")] float floorBelowCamera = 1.0f;
        [SerializeField, Tooltip("Fläche liegt mehr als so viel (m) unter der höchsten Fläche → Boden")] float floorGap = 0.3f;
        [SerializeField, Tooltip("Höhe der Box (m), solange keine senkrechte Tisch-Front erkannt wurde")] float defaultBoxHeight = 0.05f;

        [Header("Senkrechte Flächen (Tisch-Front / Wand)")]
        [SerializeField, Tooltip("Senkrechte Fläche gilt als Feldkante, wenn sie so nah (m) an einer Kante liegt")] float borderSnapDistance = 0.15f;
        [SerializeField, Tooltip("Max. Winkel (°) zwischen Feldkante und senkrechter Fläche")] float borderMaxAngle = 20f;

        [SerializeField] Material boardMaterial;
        [SerializeField] Material baseMaterial;
        [SerializeField, Tooltip("Halbtransparenter Rahmen als Platzierungs-Vorschau")] Material previewMaterial;

        public event Action<Playfield> Placed;

        public bool HasTarget { get; private set; }
        /// <summary>ARCore trackt (sonst keine Platzierung möglich).</summary>
        public bool IsTracking { get; private set; }
        /// <summary>Es gibt Flächen, aber alle sind Boden.</summary>
        public bool OnlyFloorFound { get; private set; }
        /// <summary>Feld wächst noch mit der Tischfläche mit (bis Lock()).</summary>
        public bool Following => m_FollowPlane != null;
        public Playfield Current { get; private set; }

        static readonly List<ARRaycastHit> s_Hits = new();
        static readonly TrackableType[] s_HitOrder = { TrackableType.PlaneWithinPolygon, TrackableType.PlaneEstimated };

        Transform m_Preview;
        Transform m_PreviewBoard;
        bool m_Placing;
        bool m_PressArmed;
        Vector2 m_LastPressPos;
        ARPlane m_FollowPlane;
        Vector3 m_FollowForward;
        float m_NextRefit;
        float m_TableMaxY;
        float m_FloorY = float.PositiveInfinity;
        float m_NextDiagLog;
        bool m_PlanesHidden;
        int m_HiddenPlaneCount;

        readonly Playfield.EdgeKind[] m_EdgeKinds = new Playfield.EdgeKind[4];
        readonly float[] m_EdgeDepths = new float[4];

        void Awake()
        {
            if (arCamera == null)
                arCamera = Camera.main;
            // Auch senkrechte Flächen: Tisch-Front (Zarge) und Wände begrenzen das Feld.
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
        }

        public void BeginPlacement()
        {
            if (Current != null)
            {
                var anchor = Current.GetComponentInParent<ARAnchor>();
                Destroy(anchor != null ? anchor.gameObject : Current.gameObject);
                Current = null;
            }
            m_FollowPlane = null;
            SetPlaneDetection(true);
            EnsurePreview();
            m_Placing = true;
            m_PressArmed = false;
        }

        /// <summary>Feld fixieren (Wellenstart): nicht mehr mitwachsen, Flächenerkennung aus.</summary>
        public void Lock()
        {
            if (m_FollowPlane == null && !planeManager.enabled)
                return;
            m_FollowPlane = null;
            SetPlaneDetection(false);
            if (Current != null)
                Debug.Log($"[Placer] Feld fixiert: {Current.halfExtents.x * 200f:F0}×{Current.halfExtents.y * 200f:F0} cm, Box-Höhe {Current.TableHeight * 100f:F0} cm");
        }

        void Update()
        {
            UpdateFloorEstimate();
            UpdatePlaneVisibility();
            if (m_Placing)
                UpdatePlacing();
            else if (m_FollowPlane != null)
                UpdateFollow();
        }

        // ---------- Platzieren ----------

        void UpdatePlacing()
        {
            if (Debug.isDebugBuild && Time.unscaledTime >= m_NextDiagLog)
            {
                m_NextDiagLog = Time.unscaledTime + 2f;
                Debug.Log($"[Placer] AR {ARSession.state} ({ARSession.notTrackingReason}) | {PlaneSummary()} | Ziel {LastHitType} {LastFit} | Tap {LastTapResult} | {1f / Mathf.Max(Time.unscaledDeltaTime, 0.001f):F0} fps");
            }

            // Zielpunkt: solange ein Finger liegt, dessen Position – sonst Bildmitte.
            var pointer = Pointer.current;
            var pressing = pointer != null && pointer.press.isPressed;
            var screenPoint = pressing
                ? pointer.position.ReadValue()
                : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (pointer != null && pointer.press.wasReleasedThisFrame)
                screenPoint = m_LastPressPos;
            else if (pressing)
                m_LastPressPos = screenPoint;

            // Nur Taps zählen, die während der Platzierung begonnen haben. VOR dem Treffer-Check armieren.
            var pressed = pointer != null && pointer.press.wasPressedThisFrame;
            var released = pointer != null && pointer.press.wasReleasedThisFrame;
            if (pressed)
                m_PressArmed = true;

            IsTracking = ARSession.state == ARSessionState.SessionTracking;
            ARPlane target = null;
            HasTarget = IsTracking && TryFindTable(screenPoint, out target);
            m_Preview.gameObject.SetActive(HasTarget);

            Vector3 pos = default;
            Quaternion rot = default;
            Vector2 half = default;
            if (HasTarget)
                FitToPlane(target, Vector3.zero, out pos, out rot, out half);

            if (released && m_PressArmed)
            {
                m_PressArmed = false;
                LastTapResult = HasTarget ? "Treffer" : !IsTracking ? "kein Tracking" : OnlyFloorFound ? "nur Boden" : "kein Tisch";
                Debug.Log($"[Placer] Tap bei {screenPoint}: {LastTapResult}, {PlaneSummary()}");
                if (HasTarget)
                {
                    Place(target, pos, rot, half);
                    return;
                }
            }

            if (HasTarget)
            {
                m_Preview.SetPositionAndRotation(pos, rot);
                m_PreviewBoard.localScale = new Vector3(half.x * 2f, 0.002f, half.y * 2f);
            }
        }

        /// <summary>Getroffene Tisch-Fläche unter dem Bildschirmpunkt (Boden wird übersprungen).</summary>
        bool TryFindTable(Vector2 screenPoint, out ARPlane plane)
        {
            plane = null;
            foreach (var types in s_HitOrder)
            {
                if (!raycastManager.Raycast(screenPoint, s_Hits, types))
                    continue;
                foreach (var h in s_Hits) // nach Entfernung sortiert → Tisch vor Boden
                {
                    var p = planeManager.GetPlane(h.trackableId);
                    if (p == null || !IsTable(p))
                        continue;
                    plane = Resolve(p);
                    LastHitType = types.ToString();
                    return true;
                }
            }
            LastHitType = "-";
            return false;
        }

        void Place(ARPlane plane, Vector3 position, Quaternion rotation, Vector2 halfExtents)
        {
            m_Placing = false;
            m_Preview.gameObject.SetActive(false);

            Current = Playfield.Create(position, rotation, halfExtents, boardMaterial, baseMaterial);
            Current.SetEdges(m_EdgeKinds, m_EdgeDepths);
            Current.TableHeight = EstimateTableHeight(position, rotation * Vector3.up);
            var anchor = anchorManager != null ? anchorManager.AttachAnchor(plane, new Pose(position, rotation)) : null;
            if (anchor != null)
                Current.transform.SetParent(anchor.transform, true);
            else
                Current.gameObject.AddComponent<ARAnchor>();

            // Flächenerkennung läuft weiter, damit das Feld bis zur ersten Welle mitwachsen kann.
            m_FollowPlane = plane;
            m_FollowForward = rotation * Vector3.forward;
            m_NextRefit = Time.unscaledTime + refitInterval;
            Debug.Log($"[Placer] Spielfeld platziert bei {position}, {halfExtents.x * 200f:F0}×{halfExtents.y * 200f:F0} cm (Anker: {(anchor != null ? "Plane" : "frei")})");
            Placed?.Invoke(Current);
        }

        // ---------- Mitwachsen ----------

        void UpdateFollow()
        {
            if (Time.unscaledTime < m_NextRefit || Current == null)
                return;
            m_NextRefit = Time.unscaledTime + refitInterval;

            var plane = Resolve(m_FollowPlane);
            if (plane == null || plane.trackingState != TrackingState.Tracking)
                return;
            m_FollowPlane = plane;

            FitToPlane(plane, m_FollowForward, out var pos, out var rot, out var half);
            var grew = (half - Current.halfExtents).sqrMagnitude > 0.01f * 0.01f;
            var moved = (pos - Current.transform.position).sqrMagnitude > 0.01f * 0.01f;
            if (!grew && !moved)
                return;
            if (grew)
                Current.Resize(half);
            Current.transform.SetPositionAndRotation(pos, rot);
            Current.SetEdges(m_EdgeKinds, m_EdgeDepths);
            Current.TableHeight = EstimateTableHeight(pos, rot * Vector3.up);
            m_FollowForward = rot * Vector3.forward;
            LastFit = $"{half.x * 200f:F0}×{half.y * 200f:F0} cm";
        }

        /// <summary>Zusammengeführte Flächen: der übernehmenden folgen.</summary>
        static ARPlane Resolve(ARPlane p)
        {
            var guard = 0;
            while (p != null && p.subsumedBy != null && guard++ < 8)
                p = p.subsumedBy;
            return p;
        }

        // ---------- Anpassen ----------

        /// <summary>
        /// Feld deckt die Fläche ab: Mitte = Flächenmitte, Achsen = Kanten des umschließenden Rechtecks
        /// (ARCore richtet die Plane-Achsen daran aus), Größe = Fläche minus Rand.
        /// preferredForward: bisherige Feld-Vorwärtsrichtung (verhindert 90°-Sprünge beim Mitwachsen);
        /// zero = "vorne" (lokal -Z) zeigt zur Kamera.
        /// </summary>
        void FitToPlane(ARPlane plane, Vector3 preferredForward, out Vector3 pos, out Quaternion rot, out Vector2 half)
        {
            var up = plane.transform.up;
            pos = plane.center;
            var away = preferredForward.sqrMagnitude > 0.5f
                ? preferredForward
                : Vector3.ProjectOnPlane(pos - arCamera.transform.position, up).normalized;
            half = fieldHalfExtents;
            rot = Quaternion.LookRotation(away.sqrMagnitude > 1e-4f ? away : Vector3.forward, up);
            if (!fitToPlane)
                return;

            // Kleinstes umschließendes Rechteck des Flächen-Umrisses (Plane-Raum) → Mitte, Achsen, halbe Kanten.
            Vector3 ax, az;
            Vector2 ext;
            if (MinAreaRect(plane, out var centreLocal, out var axisU, out var halfU, out var halfV))
            {
                pos = plane.transform.TransformPoint(new Vector3(centreLocal.x, 0f, centreLocal.y));
                ax = Vector3.ProjectOnPlane(plane.transform.TransformDirection(new Vector3(axisU.x, 0f, axisU.y)), up).normalized;
                az = Vector3.Cross(ax, up).normalized;
                ext = new Vector2(halfU, halfV);
            }
            else
            {
                ax = Vector3.ProjectOnPlane(plane.transform.right, up).normalized;
                az = Vector3.ProjectOnPlane(plane.transform.forward, up).normalized;
                ext = plane.extents;
            }

            // Tisch-Box: Steht eine senkrechte Fläche (Tisch-Front/Seite, Wand) an der Platte, gibt SIE die Achsen vor –
            // die ist gerade, der Umriss der Platte ist ausgefranst. Die Gegenkanten laufen parallel; ihre Lage
            // kommt aus der Ausdehnung der Platte entlang dieser Achsen.
            if (TryVerticalAxis(pos, up, Mathf.Max(ext.x, ext.y), out var wallNormal))
            {
                ax = wallNormal;
                az = Vector3.Cross(ax, up).normalized;
                if (ExtentsAlong(plane, pos, ax, az, out var centreOffset, out var e2))
                {
                    pos += centreOffset;
                    ext = e2;
                }
            }

            var candidates = new[] { az, -az, ax, -ax };
            var best = 0;
            for (var i = 1; i < 4; i++)
                if (Vector3.Dot(candidates[i], away) > Vector3.Dot(candidates[best], away))
                    best = i;
            var forward = candidates[best];
            var swap = best >= 2; // Feld-Z liegt auf der U-Achse

            var right = Vector3.Cross(up, forward);
            var hx = (swap ? ext.y : ext.x) - edgeMargin;
            var hz = (swap ? ext.x : ext.y) - edgeMargin;

            // Kanten als Positionen relativ zur Mitte: [+Z, −Z, +X, −X]; senkrechte Flächen rasten Kanten ein.
            var edgePos = new[] { hz, -hz, hx, -hx };
            var dirs = new[] { forward, -forward, right, -right };
            SnapToVerticalPlanes(pos, up, dirs, edgePos, hx, hz);

            // Größe begrenzen – eingerastete Kanten bleiben dabei stehen ("von dort aus wird skaliert").
            var cz = AxisFit(ref edgePos[0], ref edgePos[1], m_EdgeKinds[0] != Playfield.EdgeKind.Open, m_EdgeKinds[1] != Playfield.EdgeKind.Open, out var halfZ);
            var cx = AxisFit(ref edgePos[2], ref edgePos[3], m_EdgeKinds[2] != Playfield.EdgeKind.Open, m_EdgeKinds[3] != Playfield.EdgeKind.Open, out var halfX);
            pos += forward * cz + right * cx;
            half = new Vector2(halfX, halfZ);
            rot = Quaternion.LookRotation(forward, up);
            LastFit = $"{half.x * 200f:F0}×{half.y * 200f:F0} cm{EdgeSummary()}";
        }

        /// <summary>
        /// Senkrechte Fläche an der Tischplatte (nicht nur oben hängend, nah an der Platte) → ihre Normale (horizontal).
        /// Bei mehreren gewinnt die breiteste; eine zweite, rechtwinklige ergibt sich daraus von selbst.
        /// </summary>
        bool TryVerticalAxis(Vector3 pos, Vector3 up, float reach, out Vector3 normal)
        {
            normal = default;
            var tableY = Vector3.Dot(pos, up);
            var bestWidth = 0.1f; // mindestens 10 cm breit, sonst zu wackelig
            foreach (var vp in planeManager.trackables)
            {
                if (vp.alignment != PlaneAlignment.Vertical || vp.trackingState != TrackingState.Tracking || vp.subsumedBy != null)
                    continue;
                var n = Vector3.ProjectOnPlane(vp.transform.up, up);
                if (n.sqrMagnitude < 0.25f)
                    continue;
                n.Normalize();
                var toPlane = Vector3.ProjectOnPlane(vp.center - pos, up);
                if (Mathf.Abs(Vector3.Dot(toPlane, n)) > reach + borderSnapDistance)
                    continue;
                var b = vp.boundary;
                if (!b.IsCreated || b.Length < 3)
                    continue;
                float minY = float.MaxValue, maxY = float.MinValue, minT = float.MaxValue, maxT = float.MinValue;
                var tangent = Vector3.Cross(up, n);
                for (var k = 0; k < b.Length; k++)
                {
                    var w = vp.transform.TransformPoint(new Vector3(b[k].x, 0f, b[k].y));
                    var y = Vector3.Dot(w, up);
                    minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                    var t = Vector3.Dot(w, tangent);
                    minT = Mathf.Min(minT, t); maxT = Mathf.Max(maxT, t);
                }
                if (minY > tableY - 0.02f && maxY > tableY + 0.3f)
                    continue; // hängt nur oben (Bild, Regal)
                if (maxY < tableY - 1.2f)
                    continue;
                var width = maxT - minT;
                if (width <= bestWidth)
                    continue;
                bestWidth = width;
                normal = n;
            }
            return bestWidth > 0.1f;
        }

        /// <summary>Ausdehnung des Platten-Umrisses entlang zweier Achsen (Welt): Mittenversatz und halbe Kanten.</summary>
        static bool ExtentsAlong(ARPlane plane, Vector3 pos, Vector3 ax, Vector3 az, out Vector3 centreOffset, out Vector2 half)
        {
            centreOffset = default;
            half = default;
            var b = plane.boundary;
            if (!b.IsCreated || b.Length < 3)
                return false;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (var k = 0; k < b.Length; k++)
            {
                var d = plane.transform.TransformPoint(new Vector3(b[k].x, 0f, b[k].y)) - pos;
                var x = Vector3.Dot(d, ax);
                var z = Vector3.Dot(d, az);
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z);
            }
            centreOffset = ax * ((minX + maxX) * 0.5f) + az * ((minZ + maxZ) * 0.5f);
            half = new Vector2((maxX - minX) * 0.5f, (maxZ - minZ) * 0.5f);
            return true;
        }

        /// <summary>
        /// Höhe der Tisch-Box: so weit, wie die erkannte senkrechte Fläche (Tisch-Front/Zarge) unter die Platte reicht.
        /// Länge/Breite kommen aus der waagrechten Fläche. Ohne Front: flache Platte (defaultBoxHeight) –
        /// nicht bis zum Boden, sonst verdecken die Seiten Arm und Hand vor dem Tisch.
        /// </summary>
        float EstimateTableHeight(Vector3 pos, Vector3 up)
        {
            var depth = 0f;
            foreach (var d in m_EdgeDepths)
                depth = Mathf.Max(depth, d);
            return depth > 0f ? depth : defaultBoxHeight;
        }

        /// <summary>Achse begrenzen: liefert neue Mitte (Versatz) und halbe Länge; eingerastete Kanten haben Vorrang.</summary>
        float AxisFit(ref float maxEdge, ref float minEdge, bool maxFixed, bool minFixed, out float halfLen)
        {
            halfLen = Mathf.Clamp((maxEdge - minEdge) * 0.5f, minHalfExtent, maxHalfExtent);
            if (maxFixed && !minFixed)
                return maxEdge - halfLen;
            if (minFixed && !maxFixed)
                return minEdge + halfLen;
            return (maxEdge + minEdge) * 0.5f;
        }

        /// <summary>
        /// Senkrechte Flächen parallel und nahe einer Feldkante → Kante auf die Schnittlinie mit der Tischebene setzen.
        /// Reicht die Fläche nur unter die Platte → Tisch-Front (Klettern), reicht sie darüber → Wand.
        /// </summary>
        void SnapToVerticalPlanes(Vector3 pos, Vector3 up, Vector3[] dirs, float[] edgePos, float hx, float hz)
        {
            for (var i = 0; i < 4; i++)
            {
                m_EdgeKinds[i] = Playfield.EdgeKind.Open;
                m_EdgeDepths[i] = 0f;
            }
            var tableY = Vector3.Dot(pos, up);
            var cosMax = Mathf.Cos(borderMaxAngle * Mathf.Deg2Rad);
            var bestDist = new[] { float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue };

            foreach (var vp in planeManager.trackables)
            {
                if (vp.alignment != PlaneAlignment.Vertical || vp.trackingState != TrackingState.Tracking || vp.subsumedBy != null)
                    continue;
                var n = Vector3.ProjectOnPlane(vp.transform.up, up);
                if (n.sqrMagnitude < 0.25f)
                    continue;
                n.Normalize();

                // Höhen- und Seitenausdehnung aus dem Umriss (Welt).
                var b = vp.boundary;
                if (!b.IsCreated || b.Length < 3)
                    continue;
                float minY = float.MaxValue, maxY = float.MinValue;
                var pts = new Vector3[b.Length];
                for (var k = 0; k < b.Length; k++)
                {
                    pts[k] = vp.transform.TransformPoint(new Vector3(b[k].x, 0f, b[k].y));
                    var y = Vector3.Dot(pts[k], up);
                    minY = Mathf.Min(minY, y);
                    maxY = Mathf.Max(maxY, y);
                }
                if (minY > tableY - 0.02f && maxY > tableY + 0.3f)
                    continue; // hängt nur oben (z. B. Bild an der Wand) – keine Kante

                for (var e = 0; e < 4; e++)
                {
                    if (Mathf.Abs(Vector3.Dot(n, dirs[e])) < cosMax)
                        continue;
                    var sPos = Vector3.Dot(vp.center - pos, dirs[e]); // Lage der Fläche entlang der Kanten-Normalen
                    var edge = e % 2 == 0 ? edgePos[e] : -edgePos[e];
                    var dist = Mathf.Abs(sPos - edge);
                    if (dist > borderSnapDistance || sPos < 0.05f || dist >= bestDist[e])
                        continue;

                    // Überlappt die Fläche die Kante seitlich?
                    var tangent = e < 2 ? dirs[2] : dirs[0];
                    var span = e < 2 ? hx : hz;
                    float tMin = float.MaxValue, tMax = float.MinValue;
                    foreach (var p in pts)
                    {
                        var t = Vector3.Dot(p - pos, tangent);
                        tMin = Mathf.Min(tMin, t);
                        tMax = Mathf.Max(tMax, t);
                    }
                    if (tMax < -span || tMin > span)
                        continue;

                    bestDist[e] = dist;
                    edgePos[e] = e % 2 == 0 ? sPos : -sPos;
                    var isFront = minY < tableY - 0.03f && maxY < tableY + 0.06f;
                    m_EdgeKinds[e] = isFront ? Playfield.EdgeKind.Climb : Playfield.EdgeKind.Wall;
                    m_EdgeDepths[e] = isFront ? Mathf.Clamp(tableY - minY, 0.04f, 0.3f) : 0f;
                }
            }
        }

        string EdgeSummary()
        {
            var climb = 0;
            var wall = 0;
            foreach (var k in m_EdgeKinds)
            {
                if (k == Playfield.EdgeKind.Climb) climb++;
                else if (k == Playfield.EdgeKind.Wall) wall++;
            }
            return climb + wall == 0 ? "" : $" | Front {climb}, Wand {wall}";
        }

        /// <summary>
        /// Minimal-Rechteck um das Flächenpolygon (Plane-Raum, x/y = lokal X/Z): Eine Seite liegt immer
        /// auf einer Polygonkante → alle Kantenrichtungen durchprobieren.
        /// </summary>
        static bool MinAreaRect(ARPlane plane, out Vector2 centre, out Vector2 axisU, out float halfU, out float halfV)
        {
            centre = axisU = default;
            halfU = halfV = 0f;
            var b = plane.boundary;
            if (!b.IsCreated || b.Length < 3)
                return false;
            var bestArea = float.MaxValue;
            for (var i = 0; i < b.Length; i++)
            {
                var e = b[(i + 1) % b.Length] - b[i];
                if (e.sqrMagnitude < 1e-8f)
                    continue;
                e.Normalize();
                var n = new Vector2(-e.y, e.x);
                float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
                for (var k = 0; k < b.Length; k++)
                {
                    var u = Vector2.Dot(b[k], e);
                    var v = Vector2.Dot(b[k], n);
                    minU = Mathf.Min(minU, u); maxU = Mathf.Max(maxU, u);
                    minV = Mathf.Min(minV, v); maxV = Mathf.Max(maxV, v);
                }
                var area = (maxU - minU) * (maxV - minV);
                if (area >= bestArea)
                    continue;
                bestArea = area;
                axisU = e;
                halfU = (maxU - minU) * 0.5f;
                halfV = (maxV - minV) * 0.5f;
                centre = e * ((minU + maxU) * 0.5f) + n * ((minV + maxV) * 0.5f);
            }
            return bestArea < float.MaxValue;
        }

        // ---------- Boden vs. Tisch ----------

        void UpdateFloorEstimate()
        {
            m_TableMaxY = float.NegativeInfinity;
            var lowest = float.PositiveInfinity;
            foreach (var p in planeManager.trackables)
                if (p.alignment == PlaneAlignment.HorizontalUp && p.subsumedBy == null)
                {
                    m_TableMaxY = Mathf.Max(m_TableMaxY, p.center.y);
                    lowest = Mathf.Min(lowest, p.center.y);
                }
            // Boden = tiefste Fläche, deutlich unter dem Tisch (bleibt gemerkt, auch wenn die Erkennung aus ist).
            if (!float.IsInfinity(lowest) && m_TableMaxY - lowest > floorGap)
                m_FloorY = float.IsInfinity(m_FloorY) ? lowest : Mathf.Min(m_FloorY, lowest);
        }

        /// <summary>Tisch-Kandidat: horizontal nach oben, wird getrackt, und liegt nicht auf Bodenhöhe.</summary>
        bool IsTable(ARPlane p)
        {
            if (p.alignment != PlaneAlignment.HorizontalUp || p.trackingState != TrackingState.Tracking)
                return false;
            var y = p.center.y;
            if (arCamera.transform.position.y - y > floorBelowCamera)
                return false;
            return m_TableMaxY - y <= floorGap;
        }

        /// <summary>Beim Platzieren nur Tisch-Kandidaten zeigen, danach gar nichts (das Feld deckt den Tisch ab).</summary>
        void UpdatePlaneVisibility()
        {
            // Nach dem Platzieren einmal alles ausblenden, danach nichts mehr tun (GetComponentsInChildren kostet).
            // Neue Flächen (Erkennung läuft bis Lock() weiter) werden über die Anzahl bemerkt.
            var count = planeManager.trackables.count;
            if (!m_Placing && m_PlanesHidden && count == m_HiddenPlaneCount)
                return;
            m_PlanesHidden = !m_Placing;
            m_HiddenPlaneCount = count;
            var any = false;
            var anyTable = false;
            foreach (var p in planeManager.trackables)
            {
                var table = IsTable(p);
                any |= p.alignment == PlaneAlignment.HorizontalUp;
                anyTable |= table;
                var vertical = p.alignment == PlaneAlignment.Vertical && p.trackingState == TrackingState.Tracking;
                SetPlaneVisible(p, m_Placing && (table || vertical) && p.subsumedBy == null);
            }
            OnlyFloorFound = any && !anyTable;
        }

        static void SetPlaneVisible(ARPlane p, bool visible)
        {
            if (p.TryGetComponent<ARPlaneMeshVisualizer>(out var vis) && vis.enabled != visible)
                vis.enabled = visible;
            foreach (var r in p.GetComponentsInChildren<Renderer>())
                if (r.enabled != visible)
                    r.enabled = visible;
        }

        // ---------- Diagnose (Debug-Zeile im HUD) ----------
        public int PlaneCount => planeManager != null ? planeManager.trackables.count : 0;
        public string LastHitType { get; private set; } = "-";
        public string LastTapResult { get; private set; } = "-";
        public string LastFit { get; private set; } = "-";

        string PlaneSummary()
        {
            var tables = 0;
            var floors = 0;
            foreach (var p in planeManager.trackables)
            {
                if (p.alignment != PlaneAlignment.HorizontalUp || p.subsumedBy != null)
                    continue;
                if (IsTable(p)) tables++; else floors++;
            }
            var verticals = 0;
            foreach (var p in planeManager.trackables)
                if (p.alignment == PlaneAlignment.Vertical && p.subsumedBy == null)
                    verticals++;
            return $"Planes {PlaneCount} (Tisch {tables}, Boden {floors}, senkrecht {verticals})";
        }

        void SetPlaneDetection(bool on)
        {
            planeManager.enabled = on;
            foreach (var plane in planeManager.trackables)
                plane.gameObject.SetActive(on);
        }

        void EnsurePreview()
        {
            if (m_Preview != null)
                return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "PlacementPreview";
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(fieldHalfExtents.x * 2f, 0.002f, fieldHalfExtents.y * 2f);
            if (previewMaterial != null)
                go.GetComponent<Renderer>().sharedMaterial = previewMaterial;
            var root = new GameObject("PlacementPreviewRoot");
            go.transform.SetParent(root.transform, false);
            m_Preview = root.transform;
            m_PreviewBoard = go.transform;
        }
    }
}
