using UnityEngine;

namespace FunArKiller.Game
{
    /// <summary>Kurze Vibrationsimpulse auf Android (Handheld.Vibrate ist zu lang für Treffer-Feedback).</summary>
    public static class Haptics
    {
        public static bool Enabled = true;

        // Nie aufgerufen: sorgt nur dafür, dass Unity die VIBRATE-Permission ins Android-Manifest schreibt.
        static void ForceVibratePermission() => Handheld.Vibrate();

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject s_Vibrator;

        public static void Pulse(long ms)
        {
            if (!Enabled)
                return;
            try
            {
                if (s_Vibrator == null)
                {
                    using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    s_Vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                s_Vibrator?.Call("vibrate", ms);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Haptics] Vibration fehlgeschlagen: {e.Message}");
                Enabled = false;
            }
        }
#else
        public static void Pulse(long ms) { }
#endif
    }
}
