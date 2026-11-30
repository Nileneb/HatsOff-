using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FunArKiller.EditorTools
{
    /// <summary>
    /// Signierte Play-Store-Builds (AAB, Release, IL2CPP/ARM64).
    /// - Beta: werbefrei (HUTAB_ADFREE) – für Tester-Tracks und eigene Geräte.
    /// - Release: mit Werbung – für Produktion (vorher echte AdMob-IDs eintragen!).
    /// Jeder Build zählt den versionCode hoch (Play verlangt steigende Codes).
    ///
    /// Signatur-Daten liegen bewusst NICHT im Repo, sondern in ~/.config/hutab/keystore.properties:
    ///   storeFile=/pfad/zur/hutab-upload.keystore
    ///   storePassword=…
    ///   keyAlias=upload
    ///   keyPassword=…
    /// </summary>
    public static class StoreBuilder
    {
        const string k_AdFreeDefine = "HUTAB_ADFREE";
        static readonly string s_PropsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "hutab", "keystore.properties");

        [MenuItem("FunArKiller/Store/Beta-AAB bauen (werbefrei)")]
        public static void BuildBeta() => Build(adFree: true, "beta");

        [MenuItem("FunArKiller/Store/Release-AAB bauen (mit Werbung)")]
        public static void BuildRelease()
        {
            if (!EditorUtility.DisplayDialog("Release mit Werbung",
                    "Sind echte AdMob-IDs eingetragen (App-ID + Anzeigenblöcke statt Google-Test-IDs)?\n\nMit Test-IDs verdient die App nichts.",
                    "Ja, bauen", "Abbrechen"))
                return;
            Build(adFree: false, "release");
        }

        [MenuItem("FunArKiller/Store/Werbefreie Test-APK aufs Handy")]
        public static void BuildAdFreeApk()
        {
            var options = BaseOptions(adFree: true, development: true);
            options.locationPathName = "Builds/HutAb-adfree.apk";
            options.options |= BuildOptions.AutoRunPlayer;
            EditorUserBuildSettings.buildAppBundle = false;
            Report(BuildPipeline.BuildPlayer(options), options.locationPathName);
        }

        /// <summary>
        /// Werbefreies iOS-Xcode-Projekt (Beta/TestFlight). Läuft auch ohne Mac – signiert und kompiliert
        /// wird danach in Xcode bzw. in CI (.github/workflows/ios-testflight.yml).
        /// CI: -executeMethod FunArKiller.EditorTools.StoreBuilder.BuildIosXcode [-customBuildPath pfad]
        /// Build-Nummer: Umgebungsvariable HUTAB_IOS_BUILD (z. B. GitHub-Run-Nummer), sonst Android-versionCode.
        /// </summary>
        [MenuItem("FunArKiller/Store/iOS-Xcode-Projekt exportieren (werbefrei)")]
        public static void BuildIosXcode()
        {
            var args = Environment.GetCommandLineArgs();
            var outPath = "Builds/iOS";
            for (var i = 0; i < args.Length - 1; i++)
                if (args[i] == "-customBuildPath")
                    outPath = args[i + 1];

            var build = Environment.GetEnvironmentVariable("HUTAB_IOS_BUILD");
            PlayerSettings.iOS.buildNumber = string.IsNullOrEmpty(build) ? PlayerSettings.Android.bundleVersionCode.ToString() : build;
            AssetDatabase.SaveAssets();

            var options = BaseOptions(adFree: true, development: false);
            options.target = BuildTarget.iOS;
            options.targetGroup = BuildTargetGroup.iOS;
            options.locationPathName = outPath;
            var report = BuildPipeline.BuildPlayer(options);
            // Unity meldet „Succeeded“ auch dann, wenn das iOS-Postprocessing scheitert (z. B. Modul frisch
            // installiert, Editor nicht neu gestartet) – dann fehlt das Xcode-Projekt. Deshalb selbst prüfen.
            var ok = report.summary.result == BuildResult.Succeeded && File.Exists(Path.Combine(outPath, "Info.plist"));
            if (ok)
                Debug.Log($"[StoreBuilder] {outPath}\nXcode-Projekt, iOS-Build {PlayerSettings.iOS.buildNumber}, Version {PlayerSettings.bundleVersion}");
            else
                Debug.LogError($"[StoreBuilder] iOS-Export fehlgeschlagen ({report.summary.result}, Info.plist fehlt: {!File.Exists(Path.Combine(outPath, "Info.plist"))})");
            if (Application.isBatchMode && !ok)
                EditorApplication.Exit(1);
        }

        static void Build(bool adFree, string flavor)
        {
            if (!ApplyKeystore())
                return;

            PlayerSettings.Android.bundleVersionCode++;
            var code = PlayerSettings.Android.bundleVersionCode;
            PlayerSettings.bundleVersion = $"0.1.{code}";
            AssetDatabase.SaveAssets();

            var options = BaseOptions(adFree, development: false);
            options.locationPathName = $"Builds/HutAb-{flavor}-{code}.aab";
            EditorUserBuildSettings.buildAppBundle = true;
            try
            {
                Report(BuildPipeline.BuildPlayer(options), options.locationPathName);
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = false; // Dev-Builds wieder als APK
            }
        }

        static BuildPlayerOptions BaseOptions(bool adFree, bool development)
        {
            var scenes = new List<string>();
            foreach (var s in EditorBuildSettings.scenes)
                if (s.enabled)
                    scenes.Add(s.path);

            var defines = new List<string>();
            if (adFree)
                defines.Add(k_AdFreeDefine);

            return new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = development ? BuildOptions.Development : BuildOptions.None,
                extraScriptingDefines = defines.ToArray(),
            };
        }

        static bool ApplyKeystore()
        {
            if (!File.Exists(s_PropsPath))
            {
                EditorUtility.DisplayDialog("Keystore fehlt", $"Signatur-Daten nicht gefunden:\n{s_PropsPath}", "OK");
                return false;
            }
            var props = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(s_PropsPath))
            {
                var i = line.IndexOf('=');
                if (i > 0 && !line.TrimStart().StartsWith("#"))
                    props[line[..i].Trim()] = line[(i + 1)..].Trim();
            }
            if (!props.TryGetValue("storeFile", out var store) || !File.Exists(store))
            {
                EditorUtility.DisplayDialog("Keystore fehlt", $"storeFile in {s_PropsPath} zeigt auf keine Datei.", "OK");
                return false;
            }
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = store;
            PlayerSettings.Android.keystorePass = props.GetValueOrDefault("storePassword", "");
            PlayerSettings.Android.keyaliasName = props.GetValueOrDefault("keyAlias", "upload");
            PlayerSettings.Android.keyaliasPass = props.GetValueOrDefault("keyPassword", "");
            return true;
        }

        static void Report(BuildReport report, string path)
        {
            var ok = report.summary.result == BuildResult.Succeeded;
            var msg = ok
                ? $"{path}\n{report.summary.totalSize / (1024f * 1024f):F1} MB, versionCode {PlayerSettings.Android.bundleVersionCode}"
                : $"Build fehlgeschlagen: {report.summary.result} ({report.summary.totalErrors} Fehler)";
            if (ok)
                Debug.Log($"[StoreBuilder] {msg}");
            else
                Debug.LogError($"[StoreBuilder] {msg}");
        }
    }
}
