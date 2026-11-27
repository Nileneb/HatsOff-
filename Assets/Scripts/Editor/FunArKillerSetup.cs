using System.Linq;
using FunArKiller.Ads;
using FunArKiller.AR;
using FunArKiller.Game;
using FunArKiller.Hand;
using FunArKiller.UI;
using Unity.InferenceEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;

namespace FunArKiller.EditorTools
{
    /// <summary>
    /// Ein-Klick-Setup: Menü "FunArKiller/…". Baut die Spielszene aus der Template-Szene,
    /// legt Materialien/Volume an und setzt die Android-Player-Settings. Idempotent.
    /// </summary>
    public static class FunArKillerSetup
    {
        const string k_MainScene = "Assets/Scenes/Main.unity";
        const string k_MatDir = "Assets/Materials";
        const string k_PlanePrefab = "Assets/Samples/XR Interaction Toolkit/3.5.1/AR Starter Assets/Prefabs/AR Feathered Plane.prefab";
        const string k_PackageName = "games.linn.hutab";
        const string k_AdMobTestAppId = "ca-app-pub-3940256099942544~3347511713"; // Google-Test-App-ID

        static readonly string[] k_KeepRoots = { "AR Session", "XR Origin", "Directional Light", "EventSystem" };

        [MenuItem("FunArKiller/1. Spielszene bauen")]
        public static void BuildScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (!System.IO.File.Exists(k_MainScene))
            {
                Debug.LogError("[Setup] " + k_MainScene + " fehlt (die Template-Szene als Vorlage wurde entfernt).");
                return;
            }
            var scene = EditorSceneManager.OpenScene(k_MainScene, OpenSceneMode.Single);

            // Alles außer AR-Grundgerüst und Spiel entfernen (Template-UI, Coaching, Menüs …).
            foreach (var root in scene.GetRootGameObjects())
            {
                var keep = k_KeepRoots.Any(k => root.name.StartsWith(k)) || root.name == "Game";
                if (!keep)
                    Object.DestroyImmediate(root);
            }

            // Template-Tap-to-Spawn im XR Origin entfernen (würde sonst bei jedem Tap Würfel setzen).
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t != null && (t.name == "Object Spawner" || t.name == "Screen Space Ray Interactor"))
                    Object.DestroyImmediate(t.gameObject);

            var cam = Camera.main;
            var raycast = Object.FindAnyObjectByType<ARRaycastManager>(FindObjectsInactive.Include);
            var planes = Object.FindAnyObjectByType<ARPlaneManager>(FindObjectsInactive.Include);
            if (cam == null || raycast == null || planes == null)
            {
                Debug.LogError("[Setup] XR Origin mit Kamera/ARRaycastManager/ARPlaneManager nicht gefunden.");
                return;
            }
            var anchors = Get<ARAnchorManager>(planes.gameObject);

            // Sichtbare Ebenen (Template-Prefab ist ein unsichtbarer Schatten-/Occlusion-Empfänger) und nur Tische/Böden.
            var visiblePlane = AssetDatabase.LoadAssetAtPath<GameObject>(k_PlanePrefab);
            if (visiblePlane != null)
                planes.planePrefab = visiblePlane;
            else
                Debug.LogError("[Setup] Plane-Prefab nicht gefunden: " + k_PlanePrefab);
            planes.requestedDetectionMode = UnityEngine.XR.ARSubsystems.PlaneDetectionMode.Horizontal;
            EditorUtility.SetDirty(planes);
            var camBg = cam.GetComponent<ARCameraBackground>();

            var game = GameObject.Find("Game") ?? new GameObject("Game");

            var placer = Get<PlayfieldPlacer>(game);
            var spawner = Get<WaveSpawner>(game);
            var time = Get<TimeController>(game);
            var touch = Get<TouchHandInput>(game);
            var ai = Get<BlazePalmHandInput>(game);
            var projector = Get<HandProjector>(game);
            var ads = Get<AdsManager>(game);
            var manager = Get<GameManager>(game);
            var hud = Get<GameHud>(game);

            Set(placer, "raycastManager", raycast);
            Set(placer, "planeManager", planes);
            Set(placer, "anchorManager", anchors);
            Set(placer, "arCamera", cam);
            Set(placer, "boardMaterial", Mat("Board", new Color(0.1f, 0.12f, 0.2f, 0.55f), transparent: true));
            Set(placer, "baseMaterial", Mat("Base", new Color(1f, 0.45f, 0.1f)));
            Set(placer, "previewMaterial", Mat("Preview", new Color(0.3f, 1f, 0.6f, 0.35f), transparent: true));

            Set(spawner, "enemyMaterial", Mat("Enemy", Color.white));
            Set(spawner, "defaultModel", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Enemies/StrawHatWanderer.glb"));

            Set(time, "frozenVolume", EnsureFrozenVolume(game));

            Set(ai, "handDetector", AssetDatabase.LoadAssetAtPath<ModelAsset>("Assets/Models/hand_detector.onnx"));
            Set(ai, "handLandmarker", AssetDatabase.LoadAssetAtPath<ModelAsset>("Assets/Models/hand_landmarks_detector.onnx"));
            Set(ai, "anchorsCsv", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Models/anchors.csv"));
            Set(ai, "cameraBackground", camBg);

            Set(projector, "arCamera", cam);
            Set(projector, "aiInput", ai);
            Set(projector, "touchInput", touch);

            Set(manager, "placer", placer);
            Set(manager, "spawner", spawner);
            Set(manager, "timeController", time);
            Set(manager, "hand", projector);
            Set(manager, "ads", ads);

            Set(hud, "game", manager);
            Set(hud, "placer", placer);
            Set(hud, "hand", projector);
            Set(hud, "timeController", time);

            // Post-Processing für das Volume aktivieren.
            var camData = cam.GetComponent<UniversalAdditionalCameraData>();
            if (camData != null)
                camData.renderPostProcessing = true;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(k_MainScene, true) };
            Debug.Log("[Setup] Spielszene gebaut: " + k_MainScene);
        }

        [MenuItem("FunArKiller/2. Android-Player-Settings setzen")]
        public static void ApplyPlayerSettings()
        {
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.productName = "Hut ab!";
            PlayerSettings.companyName = "linn.games";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, k_PackageName);
            SetAdMobAppId(k_AdMobTestAppId);
            EditorUserBuildSettings.buildAppBundle = true;
            Debug.Log($"[Setup] Android: {k_PackageName}, IL2CPP, ARM64, minSdk 26, targetSdk auto, AAB, Portrait, AdMob-Test-App-ID.\n" +
                      "Vor Release: echte AdMob-App-ID, Icon, Keystore.");
        }

        // ---------- Helfer ----------

        /// <summary>GoogleMobileAdsSettings ist internal → per Reflection setzen.</summary>
        static void SetAdMobAppId(string appId)
        {
            var type = System.AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("GoogleMobileAds.Editor.GoogleMobileAdsSettings"))
                .FirstOrDefault(t => t != null);
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            var settings = type?.GetMethod("LoadInstance", flags)?.Invoke(null, null) as Object;
            if (settings == null)
            {
                Debug.LogError("[Setup] GoogleMobileAdsSettings nicht gefunden – App-ID manuell setzen (Assets > Google Mobile Ads > Settings).");
                return;
            }
            type.GetProperty("GoogleMobileAdsAndroidAppId", flags).SetValue(settings, appId);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
        }

        static T Get<T>(GameObject go) where T : Component => go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[Setup] Feld '{field}' auf {target.GetType().Name} nicht gefunden.");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Material Mat(string name, Color color, bool transparent = false)
        {
            if (!AssetDatabase.IsValidFolder(k_MatDir))
                AssetDatabase.CreateFolder("Assets", "Materials");
            var path = $"{k_MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.3f);
            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.SetOverrideTag("RenderType", "Transparent");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Volume EnsureFrozenVolume(GameObject parent)
        {
            var t = parent.transform.Find("FrozenVolume");
            var go = t != null ? t.gameObject : new GameObject("FrozenVolume");
            go.transform.SetParent(parent.transform, false);
            var volume = Get<Volume>(go);
            volume.isGlobal = true;
            volume.priority = 10;
            volume.weight = 0f;

            const string profilePath = "Assets/Settings/FrozenTimeProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
                var color = profile.Add<ColorAdjustments>(true);
                color.saturation.Override(-85f);
                color.postExposure.Override(-0.3f);
                color.colorFilter.Override(new Color(0.75f, 0.85f, 1f));
                var vignette = profile.Add<Vignette>(true);
                vignette.intensity.Override(0.45f);
                vignette.smoothness.Override(0.6f);
                foreach (var comp in profile.components)
                {
                    comp.name = comp.GetType().Name;
                    AssetDatabase.AddObjectToAsset(comp, profile);
                }
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
            }
            volume.sharedProfile = profile;
            return volume;
        }
    }
}
