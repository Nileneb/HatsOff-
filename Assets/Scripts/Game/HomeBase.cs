using System;
using FunArKiller.FX;
using UnityEngine;

namespace FunArKiller.Game
{
    /// <summary>Die zu verteidigende Basis in der Feldmitte (glühender Rand des Lochs).</summary>
    public class HomeBase : MonoBehaviour
    {
        public int maxHp = 10;
        [Tooltip("Angriffsradius um die Basis (Meter, auf der Tischebene)")] public float radius = 0.035f;

        public int Hp { get; private set; }
        public bool IsDead => Hp <= 0;

        public event Action<int, int> HpChanged; // (hp, max)
        public event Action Died;

        Vector3 m_BaseScale;
        float m_ShakeUntil;
        Material m_Rim;
        static readonly int s_Color = Shader.PropertyToID("_Color");

        /// <summary>Material des Rands: Tint wandert mit sinkenden HP von Glut zu Rot, Treffer blitzen auf.</summary>
        public void SetRimMaterial(Material m) => m_Rim = m;

        void Awake()
        {
            Hp = maxHp;
            m_BaseScale = transform.localScale;
        }

        public void Damage(int amount)
        {
            if (IsDead)
                return;
            Hp = Mathf.Max(0, Hp - amount);
            m_ShakeUntil = Time.unscaledTime + 0.25f;
            HpChanged?.Invoke(Hp, maxHp);
            Haptics.Pulse(60);
            Sfx.Play("base_hit", 1f);
            if (Hp > 0 && Hp <= Mathf.CeilToInt(maxHp * 0.3f))
                Sfx.Play("base_alarm", 0.7f, pitchJitter: 0f);
            if (IsDead)
                Died?.Invoke();
        }

        public void HealFull()
        {
            Hp = maxHp;
            HpChanged?.Invoke(Hp, maxHp);
        }

        void Update()
        {
            // Kurzes "Wackeln" bei Treffer, unabhängig von der Zeitlupe.
            var shaking = Time.unscaledTime < m_ShakeUntil;
            transform.localScale = shaking
                ? m_BaseScale * (1f + 0.15f * Mathf.Sin(Time.unscaledTime * 60f))
                : m_BaseScale;

            if (m_Rim != null)
            {
                var health = maxHp > 0 ? (float)Hp / maxHp : 0f;
                var tint = Color.Lerp(new Color(1f, 0.15f, 0.1f), Color.white, health);
                var pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * (health < 0.35f ? 9f : 3f));
                m_Rim.SetColor(s_Color, shaking ? Color.white * 1.5f : tint * pulse);
            }
        }
    }
}
