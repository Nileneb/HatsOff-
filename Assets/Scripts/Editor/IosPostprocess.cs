#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
using UnityEngine;

namespace FunArKiller.EditorTools
{
    /// <summary>
    /// Info.plist-Ergänzungen für TestFlight/App Store:
    /// - Export-Compliance: keine eigene Verschlüsselung (nur HTTPS des Systems) → keine Rückfrage bei jedem Upload.
    /// - Kamera-Begründung muss gesetzt sein (sonst lehnt Apple ab bzw. die App stürzt beim Kamerazugriff ab).
    /// - Gerätefähigkeit „arkit“ ist Pflicht (App Store zeigt das Spiel nur ARKit-fähigen Geräten).
    /// </summary>
    static class IosPostprocess
    {
        [PostProcessBuild(100)]
        static void OnPostprocessBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS)
                return;

            var plistPath = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            var root = plist.root;

            root.SetBoolean("ITSAppUsesNonExemptEncryption", false);

            if (!root.values.ContainsKey("NSCameraUsageDescription") || string.IsNullOrEmpty(root["NSCameraUsageDescription"].AsString()))
            {
                Debug.LogError("[IosPostprocess] NSCameraUsageDescription fehlt – PlayerSettings.iOS.cameraUsageDescription setzen!");
                root.SetString("NSCameraUsageDescription", PlayerSettings.iOS.cameraUsageDescription);
            }

            var caps = root.values.TryGetValue("UIRequiredDeviceCapabilities", out var c) ? c.AsArray() : root.CreateArray("UIRequiredDeviceCapabilities");
            var hasArkit = false;
            foreach (var v in caps.values)
                hasArkit |= v.AsString() == "arkit";
            if (!hasArkit)
                caps.AddString("arkit");

            plist.WriteToFile(plistPath);
            Debug.Log("[IosPostprocess] Info.plist ergänzt (Export-Compliance, Kamera, ARKit)");
        }
    }
}
#endif
