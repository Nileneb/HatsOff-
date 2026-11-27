using UnityEngine;
using UnityEngine.InputSystem;

namespace FunArKiller.Hand
{
    /// <summary>
    /// Fallback/Debug: Finger (oder Maus im Editor) auf dem Bildschirm = Hand im Bild.
    /// </summary>
    public class TouchHandInput : MonoBehaviour, IHandInput
    {
        HandState m_State;

        public HandState Current => m_State;
        public bool IsAvailable => Pointer.current != null;

        void Update()
        {
            var pointer = Pointer.current;
            if (pointer == null || !pointer.press.isPressed)
            {
                m_State = HandState.None;
                return;
            }

            var pos = pointer.position.ReadValue();
            m_State = new HandState
            {
                present = true,
                screenPos = pos,
                palmScreenPos = pos,
                confidence = 1f,
            };
        }
    }
}
