using System;
using Unity.InferenceEngine;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace FunArKiller.Hand
{
    /// <summary>
    /// Zweistufige Hand-Erkennung (BlazeHand/MediaPipe, Apache 2.0) mit Unity Inference Engine:
    /// 1. Palm-Detector (192²) findet die Hand, 2. Landmark-Modell (224², rotierter Ausschnitt) liefert 21 Punkte.
    /// Das AR-Kamerabild wird auf eine kleine RenderTexture im Bildschirm-Seitenverhältnis kopiert,
    /// daher entsprechen Bildkoordinaten direkt Screen-Koordinaten.
    /// </summary>
    public class BlazePalmHandInput : MonoBehaviour, IHandInput
    {
        [SerializeField] ModelAsset handDetector;
        [SerializeField] ModelAsset handLandmarker;
        [SerializeField] TextAsset anchorsCsv;
        [SerializeField] ARCameraBackground cameraBackground;

        [SerializeField, Range(0f, 1f)] float scoreThreshold = 0.5f;
        [SerializeField, Range(0f, 1f), Tooltip("Mindest-Präsenz des Landmark-Modells")] float landmarkThreshold = 0.5f;
        [SerializeField, Range(0f, 1f), Tooltip("Neue Detektion nur annehmen, wenn das Landmark-Modell mindestens so sicher ist (filtert Fehltreffer, z. B. Haltefinger am Bildrand)")]
        float confirmThreshold = 0.3f;
        [SerializeField, Range(0f, 1f), Tooltip("Tracking-Modus: so lange weiterverfolgen, wie die Präsenz darüber liegt")] float trackThreshold = 0.35f;
        [SerializeField, Tooltip("Ausschnitt im Tracking-Modus = Handgröße × Faktor")] float trackCropScale = 2.0f;
        [SerializeField, Tooltip("Inferenzen pro Sekunde (unskalierte Zeit)")] float inferenceHz = 15f;
        [SerializeField, Tooltip("Höhe der Zwischen-Textur in Pixeln")] int captureHeight = 320;
        [SerializeField, Tooltip("So viele Fehl-Frames in Folge, bevor die Hand als weg gilt")] int lostAfterMisses = 2;
        [SerializeField, Tooltip("Glättung der Positionen (höher = direkter)")] float smoothing = 18f;
        [SerializeField, Tooltip("Zwischen zwei KI-Ergebnissen mit der gemessenen Geschwindigkeit weiterrechnen (max. s)")] float maxPrediction = 0.12f;
        [SerializeField, Tooltip("Debug: Modell-Eingabebilder als PNG speichern (ReadPixels → ruckelt!)")] bool dumpDebugFrames;

        const int k_NumAnchors = 2016;
        const int k_DetectorSize = 192;
        const int k_LandmarkerSize = 224;

        float[,] m_Anchors;
        Worker m_Detector;
        Worker m_Landmarker;
        Tensor<float> m_DetectorInput;
        Tensor<float> m_LandmarkerInput;
        RenderTexture m_Capture;
        bool m_Running;

        HandState m_State;
        Vector2 m_TargetPalm;
        readonly Vector2[] m_TargetLandmarks = new Vector2[HandLandmark.Count];
        readonly Vector2[] m_Landmarks = new Vector2[HandLandmark.Count];
        bool m_HaveLandmarks;
        Vector2[] m_LastLandmarksImage;
        Vector2 m_LastCentre, m_PrevCentre;
        bool m_HasPrevCentre;
        int m_Misses;
        // Geschwindigkeit (Screen-Pixel/s) zwischen den letzten beiden Ergebnissen → Vorhersage zwischen den Inferenzen.
        readonly Vector2[] m_LandmarkVel = new Vector2[HandLandmark.Count];
        Vector2 m_PalmVel;
        float m_PublishTime;
        bool m_HasVel;

        public HandState Current => m_State;
        public bool IsAvailable => m_Running;

        /// <summary>Pausiert die Inferenz (z. B. während der Platzierung – ARCore braucht dann die volle Leistung).</summary>
        public bool Paused { get; set; }

        /// <summary>True, wenn der letzte Durchlauf den Palm-Detektor übersprungen hat (Tracking aus Landmarks).</summary>
        public bool LastWasTracking { get; private set; }

        /// <summary>Dauer der letzten kompletten Erkennung (ms) – fürs Profiling auf dem Gerät.</summary>
        public float LastInferenceMs { get; private set; }
        /// <summary>Score der besten Palm-Detektion im letzten Durchlauf (auch unter Schwelle).</summary>
        public float LastScore { get; private set; }
        /// <summary>Präsenz-Score des Landmark-Modells im letzten Durchlauf.</summary>
        public float LastLandmarkScore { get; private set; }

        void Start()
        {
            if (!SystemInfo.supportsComputeShaders || handDetector == null || anchorsCsv == null || cameraBackground == null)
            {
                Debug.LogWarning("[Hand] KI-Handerkennung nicht verfügbar (Compute Shader/Modell/Kamera fehlt) – Touch-Fallback.");
                enabled = false;
                return;
            }

            m_Anchors = BlazeUtils.LoadAnchors(anchorsCsv.text, k_NumAnchors);

            var model = ModelLoader.Load(handDetector);
            var graph = new FunctionalGraph();
            var input = graph.AddInput(model, 0);
            var outputs = Functional.Forward(model, input);
            var filtered = BlazeUtils.ArgMaxFiltering(outputs[0], outputs[1]);
            model = graph.Compile(filtered.Item1, filtered.Item2, filtered.Item3);
            m_Detector = new Worker(model, BackendType.GPUCompute);
            m_DetectorInput = new Tensor<float>(new TensorShape(1, k_DetectorSize, k_DetectorSize, 3));

            if (handLandmarker != null)
            {
                m_Landmarker = new Worker(ModelLoader.Load(handLandmarker), BackendType.GPUCompute);
                m_LandmarkerInput = new Tensor<float>(new TensorShape(1, k_LandmarkerSize, k_LandmarkerSize, 3));
            }

            m_Running = true;
            _ = RunLoop();
        }

        void Update()
        {
            if (!m_State.present)
                return;
            var t = 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime);
            var ahead = m_HasVel ? Mathf.Min(Time.unscaledTime - m_PublishTime, maxPrediction) : 0f;
            m_State.palmScreenPos = Vector2.Lerp(m_State.palmScreenPos, m_TargetPalm + m_PalmVel * ahead, t);
            if (m_HaveLandmarks)
            {
                for (var i = 0; i < HandLandmark.Count; i++)
                    m_Landmarks[i] = Vector2.Lerp(m_Landmarks[i], m_TargetLandmarks[i] + m_LandmarkVel[i] * ahead, t);
                m_State.landmarks = m_Landmarks;
                m_State.screenPos = m_Landmarks[HandLandmark.IndexTip];
            }
            else
            {
                m_State.landmarks = null;
                m_State.screenPos = m_State.palmScreenPos;
            }
        }

        async Awaitable RunLoop()
        {
            var interval = 1f / Mathf.Max(1f, inferenceHz);
            var next = 0f;
            try
            {
                while (m_Running)
                {
                    // Bewusst unskalierte Zeit: Time.timeScale steht ~0, wenn keine Hand im Feld ist.
                    while (Time.unscaledTime < next)
                        await Awaitable.NextFrameAsync(destroyCancellationToken);
                    next = Time.unscaledTime + interval;
                    if (Paused)
                    {
                        if (m_State.present)
                            ResetState();
                        continue;
                    }
                    await DetectOnce();
                }
            }
            catch (OperationCanceledException) { }
        }

        async Awaitable DetectOnce()
        {
            var material = cameraBackground.material;
            if (material == null || Screen.height == 0)
            {
                await Awaitable.NextFrameAsync(destroyCancellationToken);
                return;
            }

            EnsureCaptureTexture();
            Graphics.Blit(null, m_Capture, material);
            var w = m_Capture.width;
            var h = m_Capture.height;
            var size = Mathf.Max(w, h);
            var start = Time.realtimeSinceStartup;

            // ---- Tracking-Modus: Hand aus dem letzten Durchlauf bekannt → Ausschnitt direkt aus den Landmarks
            //      (wie MediaPipe), Palm-Detektor überspringen. Schlägt das fehl, normaler Durchlauf.
            if (m_Landmarker != null && m_LastLandmarksImage != null)
            {
                // Bewegung zwischen den letzten zwei Ergebnissen fortschreiben (Hand ist ~100–200 ms weiter).
                var predict = m_HasPrevCentre ? m_LastCentre - m_PrevCentre : Vector2.zero;
                var tracked = await RunLandmarker(CropFromLandmarks(m_LastLandmarksImage, predict, trackCropScale), trackThreshold);
                if (tracked != null)
                {
                    LastWasTracking = true;
                    LastInferenceMs = (Time.realtimeSinceStartup - start) * 1000f;
                    Publish(PalmFromLandmarks(tracked), tracked, w, h, LastScore);
                    return;
                }
                m_LastLandmarksImage = null;
                m_HasPrevCentre = false;
            }
            LastWasTracking = false;

            // ---- Stufe 1: Palm-Detektor. Tensor-Pixel (y nach unten) → Bild-Pixel (y nach oben), zentriert gelettert.
            var scale = size / (float)k_DetectorSize;
            var M = BlazeUtils.mul(
                BlazeUtils.TranslationMatrix(0.5f * (new float2(w, h) + new float2(-size, size))),
                BlazeUtils.ScaleMatrix(new float2(scale, -scale)));
            BlazeUtils.SampleImageAffine(m_Capture, m_DetectorInput, M);
            m_Detector.Schedule(m_DetectorInput);

            var idxTask = (m_Detector.PeekOutput(0) as Tensor<int>).ReadbackAndCloneAsync();
            var scoreTask = (m_Detector.PeekOutput(1) as Tensor<float>).ReadbackAndCloneAsync();
            var boxTask = (m_Detector.PeekOutput(2) as Tensor<float>).ReadbackAndCloneAsync();
            using var idx = await idxTask;
            using var score = await scoreTask;
            using var box = await boxTask;
            LastScore = score[0];

            if (score[0] < scoreThreshold)
            {
                LastInferenceMs = (Time.realtimeSinceStartup - start) * 1000f;
                if (++m_Misses >= lostAfterMisses && m_State.present)
                {
                    ResetState();
                    DebugLog($"[Hand] verloren (score {score[0]:F2})");
                }
                MaybeDumpDebugFrame(null, null);
                return;
            }

            var i0 = idx[0];
            var anchor = k_DetectorSize * new float2(m_Anchors[i0, 0], m_Anchors[i0, 1]);
            var palmTensor = anchor + new float2(box[0, 0, 0], box[0, 0, 1]);
            var palmImage = BlazeUtils.mul(M, palmTensor);

            // ---- Stufe 2: Landmarks im rotierten Hand-Ausschnitt (Handgelenk→Mittelfinger nach oben).
            Vector2[] landmarksImage = null;
            if (m_Landmarker != null)
            {
                var boxSize = math.max(box[0, 0, 2], box[0, 0, 3]);
                var kp0 = anchor + new float2(box[0, 0, 4], box[0, 0, 5]);
                var kp2 = anchor + new float2(box[0, 0, 8], box[0, 0, 9]);
                var delta = kp2 - kp0;
                var up = delta / math.max(math.length(delta), 1e-4f);
                var rotation = 0.5f * Mathf.PI - math.atan2(delta.y, delta.x);
                var cropCentre = palmTensor + 0.5f * boxSize * up;
                var cropSize = boxSize * 2.6f;

                var origin2 = new float2(0.5f * k_LandmarkerSize, 0.5f * k_LandmarkerSize);
                var scale2 = cropSize / k_LandmarkerSize;
                var M2 = BlazeUtils.mul(M, BlazeUtils.mul(BlazeUtils.mul(BlazeUtils.mul(
                    BlazeUtils.TranslationMatrix(cropCentre),
                    BlazeUtils.ScaleMatrix(new float2(scale2, -scale2))),
                    BlazeUtils.RotationMatrix(rotation)),
                    BlazeUtils.TranslationMatrix(-origin2)));
                landmarksImage = await RunLandmarker(M2, landmarkThreshold);
                // Palm-Treffer ohne erkennbare Hand (Präsenz fast 0) = Fehltreffer → verwerfen.
                if (landmarksImage == null && LastLandmarkScore < confirmThreshold)
                {
                    LastInferenceMs = (Time.realtimeSinceStartup - start) * 1000f;
                    if (++m_Misses >= lostAfterMisses && m_State.present)
                    {
                        ResetState();
                        DebugLog($"[Hand] verloren (Fehltreffer: palm {score[0]:F2}, lm {LastLandmarkScore:F2})");
                    }
                    return;
                }
            }
            LastInferenceMs = (Time.realtimeSinceStartup - start) * 1000f;
            Publish(new Vector2(palmImage.x, palmImage.y), landmarksImage, w, h, score[0]);
        }

        /// <summary>Landmark-Modell auf dem Ausschnitt M2 (Tensor-Pixel → Bild-Pixel). Null, wenn keine Hand.</summary>
        async Awaitable<Vector2[]> RunLandmarker(float2x3 M2, float threshold)
        {
            BlazeUtils.SampleImageAffine(m_Capture, m_LandmarkerInput, M2);
            m_Landmarker.Schedule(m_LandmarkerInput);
            var lmTask = (m_Landmarker.PeekOutput("Identity") as Tensor<float>).ReadbackAndCloneAsync();
            var presenceTask = (m_Landmarker.PeekOutput("Identity_1") as Tensor<float>).ReadbackAndCloneAsync();
            using var lm = await lmTask;
            using var presence = await presenceTask;
            LastLandmarkScore = presence[0];
            if (presence[0] < threshold)
                return null;

            var result = new Vector2[HandLandmark.Count];
            for (var k = 0; k < HandLandmark.Count; k++)
            {
                var p = BlazeUtils.mul(M2, new float2(lm[3 * k + 0], lm[3 * k + 1]));
                result[k] = new Vector2(p.x, p.y);
            }
            return result;
        }

        /// <summary>
        /// Ausschnitt aus vorherigen Landmarks (Bild-Pixel, y nach oben): Mitte = Bounding-Box-Mitte,
        /// Größe = größte Ausdehnung × 1.7, Rotation Handgelenk → Mittelfinger-Grundgelenk nach oben.
        /// </summary>
        static float2x3 CropFromLandmarks(Vector2[] lms, Vector2 predict, float cropScale)
        {
            Vector2 min = lms[0], max = lms[0];
            foreach (var p in lms)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            var centre = (min + max) * 0.5f + predict;
            var extent = Mathf.Max(max.x - min.x, max.y - min.y) * cropScale;
            var d = lms[9] - lms[0];
            var rotation = 0.5f * Mathf.PI + Mathf.Atan2(d.y, d.x);
            var origin = new float2(0.5f * k_LandmarkerSize, 0.5f * k_LandmarkerSize);
            var s = extent / k_LandmarkerSize;
            return BlazeUtils.mul(BlazeUtils.mul(BlazeUtils.mul(
                BlazeUtils.TranslationMatrix(new float2(centre.x, centre.y)),
                BlazeUtils.ScaleMatrix(new float2(s, s))),
                BlazeUtils.RotationMatrix(rotation)),
                BlazeUtils.TranslationMatrix(-origin));
        }

        /// <summary>Handflächenmitte ≈ Mittel aus Handgelenk und den vier Fingergrundgelenken.</summary>
        static Vector2 PalmFromLandmarks(Vector2[] lms) => (lms[0] + lms[5] + lms[9] + lms[13] + lms[17]) / 5f;

        /// <summary>Ergebnis (Bild-Pixel) in Screen-Pixel umrechnen und als Zustand veröffentlichen.</summary>
        void Publish(Vector2 palmImage, Vector2[] landmarksImage, int w, int h, float confidence)
        {
            var sx = Screen.width / (float)w;
            var sy = Screen.height / (float)h;
            var now = Time.unscaledTime;
            var dt = now - m_PublishTime;
            var newPalm = new Vector2(palmImage.x * sx, palmImage.y * sy);
            var hadLandmarks = m_HaveLandmarks;
            // Geschwindigkeit nur aus zwei aufeinanderfolgenden, vollständigen Ergebnissen (sonst springt die Vorhersage).
            var velOk = m_State.present && hadLandmarks && landmarksImage != null && dt > 0.01f && dt < 0.3f;
            if (velOk)
            {
                const float blend = 0.6f; // leicht glätten, Ausreißer dämpfen
                m_PalmVel = Vector2.Lerp(m_PalmVel, (newPalm - m_TargetPalm) / dt, blend);
                for (var k = 0; k < HandLandmark.Count; k++)
                {
                    var p = new Vector2(landmarksImage[k].x * sx, landmarksImage[k].y * sy);
                    m_LandmarkVel[k] = Vector2.Lerp(m_LandmarkVel[k], (p - m_TargetLandmarks[k]) / dt, blend);
                }
            }
            else
            {
                m_PalmVel = Vector2.zero;
                Array.Clear(m_LandmarkVel, 0, m_LandmarkVel.Length);
            }
            m_HasVel = velOk;
            m_PublishTime = now;
            m_TargetPalm = newPalm;
            m_HaveLandmarks = landmarksImage != null;
            m_LastLandmarksImage = landmarksImage;
            if (landmarksImage != null)
            {
                Vector2 mn = landmarksImage[0], mx = landmarksImage[0];
                foreach (var p in landmarksImage) { mn = Vector2.Min(mn, p); mx = Vector2.Max(mx, p); }
                m_PrevCentre = m_LastCentre;
                m_LastCentre = (mn + mx) * 0.5f;
                m_HasPrevCentre = hadLandmarks;
            }
            else
                m_HasPrevCentre = false;
            if (m_HaveLandmarks)
                for (var k = 0; k < HandLandmark.Count; k++)
                    m_TargetLandmarks[k] = new Vector2(landmarksImage[k].x * sx, landmarksImage[k].y * sy);

            if (!m_State.present || (m_HaveLandmarks && !hadLandmarks))
            {
                // Kein Hineingleiten beim ersten Erkennen.
                m_State.palmScreenPos = m_TargetPalm;
                Array.Copy(m_TargetLandmarks, m_Landmarks, HandLandmark.Count);
                if (!m_State.present)
                    DebugLog($"[Hand] erkannt score {confidence:F2} landmarks {LastLandmarkScore:F2} screen {m_TargetPalm} {LastInferenceMs:F0} ms");
            }
            m_Misses = 0;
            m_State.present = true;
            m_State.confidence = confidence;
            MaybeDumpDebugFrame(palmImage, landmarksImage);
        }

        void ResetState()
        {
            m_State = HandState.None;
            m_HaveLandmarks = false;
            m_LastLandmarksImage = null;
            m_HasPrevCentre = false;
            m_HasVel = false;
        }

        // ---------- Debug (nur Development-Builds / Editor) ----------

        static void DebugLog(string msg)
        {
            if (Debug.isDebugBuild)
                Debug.Log(msg);
        }

        float m_NextDumpHand, m_NextDumpNone;
        int m_DumpHand, m_DumpNone;

        /// <summary>
        /// Speichert das Bild, das das Modell sieht (rot = Handfläche, grün = Landmarks), nach
        /// persistentDataPath: hand_N.png (Ring 10, alle 2 s) und none_N.png (Ring 3, alle 5 s).
        /// So bleiben Beispiele mit Hand erhalten. Holen: adb pull /sdcard/Android/data/games.linn.hutab/files/
        /// </summary>
        void MaybeDumpDebugFrame(Vector2? palm, Vector2[] landmarks)
        {
            if (!dumpDebugFrames || !Debug.isDebugBuild)
                return;
            var isHand = palm.HasValue;
            if (Time.unscaledTime < (isHand ? m_NextDumpHand : m_NextDumpNone))
                return;
            if (isHand) m_NextDumpHand = Time.unscaledTime + 2f;
            else m_NextDumpNone = Time.unscaledTime + 5f;

            var prev = RenderTexture.active;
            RenderTexture.active = m_Capture;
            var tex = new Texture2D(m_Capture.width, m_Capture.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, m_Capture.width, m_Capture.height), 0, 0);
            RenderTexture.active = prev;

            if (landmarks != null)
                foreach (var p in landmarks)
                    Mark(tex, p, Color.green, 2);
            if (palm.HasValue)
                Mark(tex, palm.Value, Color.red, 5);

            var name = isHand ? $"hand_{m_DumpHand++ % 10}.png" : $"none_{m_DumpNone++ % 3}.png";
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(Application.persistentDataPath, name), tex.EncodeToPNG());
            Destroy(tex);
        }

        static void Mark(Texture2D tex, Vector2 c, Color color, int r)
        {
            for (var dx = -r; dx <= r; dx++)
            for (var dy = -r; dy <= r; dy++)
                if (Mathf.Abs(dx) <= 1 || Mathf.Abs(dy) <= 1)
                    tex.SetPixel((int)c.x + dx, (int)c.y + dy, color);
        }

        void EnsureCaptureTexture()
        {
            var aspect = Screen.width / (float)Screen.height;
            var h = captureHeight;
            var w = Mathf.Max(8, Mathf.RoundToInt(captureHeight * aspect));
            if (m_Capture != null && m_Capture.width == w && m_Capture.height == h)
                return;
            if (m_Capture != null)
                m_Capture.Release();
            m_Capture = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = "HandCapture" };
            m_Capture.Create();
        }

        void OnDestroy()
        {
            m_Running = false;
            m_Detector?.Dispose();
            m_Landmarker?.Dispose();
            m_DetectorInput?.Dispose();
            m_LandmarkerInput?.Dispose();
            if (m_Capture != null)
                m_Capture.Release();
        }
    }
}
