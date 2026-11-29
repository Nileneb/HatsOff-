using UnityEngine;

namespace FunArKiller
{
    /// <summary>
    /// Aufnahme-Modus für Werbevideos: Start per
    ///   adb shell am start -n games.linn.hutab/com.unity3d.player.UnityPlayerGameActivity --ez promo true
    /// Blendet Debug-Zeile und Bedien-Buttons aus und schreibt jedes Spiel-Ereignis (Sfx-ID) als
    /// "[Promo] &lt;id&gt;" ins Log – der Schnitt legt Sounds/Akzente über die Logcat-Zeitstempel bildgenau an.
    /// </summary>
    public static class Promo
    {
        static bool? s_Capture;

        public static bool Capture
        {
            get
            {
                if (s_Capture == null)
                    s_Capture = ReadFlag();
                return s_Capture.Value;
            }
        }

        static bool ReadFlag()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = activity.Call<AndroidJavaObject>("getIntent");
                var on = intent.Call<bool>("getBooleanExtra", "promo", false);
                if (on)
                    Debug.Log("[Promo] Aufnahme-Modus an");
                return on;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Promo] Intent nicht lesbar: {e.Message}");
                return false;
            }
#else
            return false;
#endif
        }

        public static void Event(string id)
        {
            if (Capture)
                Debug.Log($"[Promo] {id}");
        }
    }
}
