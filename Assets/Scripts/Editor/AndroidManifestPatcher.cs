using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace FunArKiller.EditorTools
{
    /// <summary>
    /// Ergänzt das Gradle-Manifest um HIGH_SAMPLING_RATE_SENSORS.
    /// ARCore läuft im App-Prozess und registriert Gyro/Accelerometer mit den Rechten der App –
    /// ohne diese Berechtigung lieferte Android 17 die IMU nur mit 160 ms (6 Hz) statt ~200 Hz.
    /// Folge: "IMU buffer is empty", kein stabiles Tracking, ARCore puffert Kameraframes → Speicher läuft voll.
    /// </summary>
    public class AndroidManifestPatcher : IPostGenerateGradleAndroidProject
    {
        const string k_AndroidNs = "http://schemas.android.com/apk/res/android";
        static readonly string[] k_Permissions = { "android.permission.HIGH_SAMPLING_RATE_SENSORS" };

        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            var path = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            var doc = new XmlDocument();
            doc.Load(path);
            var manifest = doc.DocumentElement;

            foreach (var perm in k_Permissions)
            {
                var exists = false;
                foreach (XmlNode n in manifest.SelectNodes("uses-permission"))
                    if (n.Attributes?["android:name"]?.Value == perm)
                        exists = true;
                if (exists)
                    continue;
                var el = doc.CreateElement("uses-permission");
                el.SetAttribute("name", k_AndroidNs, perm);
                manifest.PrependChild(el);
                Debug.Log($"[ManifestPatcher] + {perm}");
            }
            doc.Save(path);
        }
    }
}
