using UnityEngine;

namespace FunArKiller.Hand
{
    /// <summary>Ergebnis einer Hand-Erkennung in Bildschirmkoordinaten (Pixel, Ursprung unten links).</summary>
    public struct HandState
    {
        public bool present;
        /// <summary>Schlagpunkt: Zeigefingerspitze, falls Landmarks da sind – sonst Handflächenmitte.</summary>
        public Vector2 screenPos;
        public Vector2 palmScreenPos;
        public float confidence;
        /// <summary>21 MediaPipe-Landmarks in Screen-Pixeln, oder null.</summary>
        public Vector2[] landmarks;

        public bool HasLandmarks => landmarks != null;

        public static readonly HandState None = default;
    }

    /// <summary>MediaPipe-Landmark-Indizes (Auszug).</summary>
    public static class HandLandmark
    {
        public const int Wrist = 0;
        public const int ThumbTip = 4;
        public const int IndexTip = 8;
        public const int MiddleTip = 12;
        public const int RingTip = 16;
        public const int PinkyTip = 20;
        public const int Count = 21;

        /// <summary>Knochen-Verbindungen fürs Debug-Zeichnen.</summary>
        public static readonly int[] Bones =
        {
            0, 1, 1, 2, 2, 3, 3, 4,
            0, 5, 5, 6, 6, 7, 7, 8,
            5, 9, 9, 10, 10, 11, 11, 12,
            9, 13, 13, 14, 14, 15, 15, 16,
            13, 17, 0, 17, 17, 18, 18, 19, 19, 20,
        };
    }

    /// <summary>Quelle für die Spielhand: KI-Erkennung oder Touch-Fallback.</summary>
    public interface IHandInput
    {
        HandState Current { get; }
        bool IsAvailable { get; }
    }
}
