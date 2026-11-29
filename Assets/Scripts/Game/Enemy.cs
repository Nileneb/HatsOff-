using System;
using FunArKiller.FX;
using FunArKiller.Hand;
using UnityEngine;

namespace FunArKiller.Game
{
    [Serializable]
    public class EnemyType
    {
        public string name = "Grunt";
        [Tooltip("Optional: animiertes Modell (glTF, Legacy-Animation). Leer = Primitive")] public GameObject model;
        public PrimitiveType shape = PrimitiveType.Sphere;
        public Color color = Color.red;
        [Tooltip("Größe in Metern (Modell: Körperhöhe)")] public float size = 0.03f;
        [Tooltip("Meter pro Sekunde (Spielzeit)")] public float speed = 0.05f;
        public int hp = 1;
        public int damage = 1;
        public int score = 10;
        [Tooltip("Ab dieser Welle (1-basiert) im Pool")] public int minWave = 1;
        public float weight = 1f;
        [Tooltip("Index eines EnemyType, in den er beim Tod zerfällt (-1 = keiner)")] public int splitIntoIndex = -1;
        public int splitCount = 0;

        [Header("Animationen (nur mit Modell)")]
        public string spawnAnim = "Arise";
        public string moveAnim = "Walking";
        public string attackAnim = "Angry_Ground_Stomp";
        [Tooltip("Sprung ins Loch (Basis)")] public string fallAnim = "Backflip_and_Rise";
        [Tooltip("Hochklettern an der Tisch-Front (nur der Anfang des Clips wird geloopt)")] public string climbAnim = "Climb_Attempt_and_Fall";
        [Range(0.1f, 1f), Tooltip("Anteil des Kletter-Clips, der geloopt wird (vor dem 'Fall')")] public float climbLoopPortion = 0.4f;
        [Tooltip("Klettertempo (m/s Spielzeit)")] public float climbSpeed = 0.05f;
        public string hitAnim = "";
        public string deathAnim = "Climb_Attempt_and_Fall";
        public string danceAnim = "FunnyDancing_01";
    }

    /// <summary>
    /// Läuft (in Spielzeit) auf die Basis zu. Wird getroffen, wenn die Hand im Feld schnell genug
    /// über ihn wischt. Treffer-Check läuft in unskalierter Zeit, damit er auch beim Zeitstopp reagiert.
    /// Mit Modell: Arise → Laufen → Salto ins Loch (Basis-Schaden) / Umfallen + in den Tisch versinken beim Tod / Tanzen bei Game Over.
    /// </summary>
    public class Enemy : MonoBehaviour
    {
        enum Phase { Climbing, Spawning, Moving, Falling, Dying, Sinking, Dancing }

        public EnemyType Type { get; private set; }
        public int TypeIndex { get; private set; }
        /// <summary>Lebt und ist treffbar (nicht sterbend/tanzend).</summary>
        public bool Alive => gameObject.activeSelf && (m_Phase == Phase.Climbing || m_Phase == Phase.Spawning || m_Phase == Phase.Moving);

        WaveSpawner m_Spawner;
        Playfield m_Field;
        Phase m_Phase;
        float m_PhaseTimer;
        int m_Hp;
        float m_SpeedMul;
        float m_HitCooldownUntil;
        Vector3 m_Knockback;
        float m_FlashUntil;
        float m_Bob;
        Vector3 m_Local;      // Position im Feld-Lokalraum (Fallen/Versinken)
        float m_VerticalVel;
        bool m_DamageDealt;
        Vector3 m_ClimbOut;   // Kanten-Normale nach außen (Feld-Lokalraum)

        /// <summary>Tatsächliche Größe (Typgröße × globaler Faktor des Spawners).</summary>
        float Size => Type.size * m_Spawner.SizeScale;

        Renderer[] m_Renderers;
        Animation m_Anim;
        MaterialPropertyBlock m_Mpb;

        static readonly int s_BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int s_GltfBaseColor = Shader.PropertyToID("baseColorFactor");
        static readonly int s_GltfEmissive = Shader.PropertyToID("emissiveFactor");

        bool HasModel => m_Anim != null;

        /// <summary>Einmalig nach dem Erzeugen (Pool): Renderer/Animation cachen.</summary>
        public void Setup()
        {
            m_Renderers = GetComponentsInChildren<Renderer>(true);
            m_Anim = GetComponentInChildren<Animation>(true);
            m_Mpb = new MaterialPropertyBlock();
            if (m_Anim != null)
            {
                m_Anim.playAutomatically = false;
                m_Anim.cullingType = AnimationCullingType.AlwaysAnimate;
            }
        }

        public void Init(WaveSpawner spawner, Playfield field, EnemyType type, int typeIndex, float speedMul, Playfield.SpawnPoint spawn)
        {
            var worldPos = field.transform.TransformPoint(spawn.local);
            m_Spawner = spawner;
            m_Field = field;
            Type = type;
            TypeIndex = typeIndex;
            m_Hp = type.hp;
            m_SpeedMul = speedMul;
            m_Knockback = Vector3.zero;
            m_HitCooldownUntil = 0f;
            m_FlashUntil = 0f;
            m_Bob = UnityEngine.Random.value * 10f;
            transform.SetParent(field.transform, true);
            transform.position = worldPos;
            if (!HasModel)
                transform.localScale = Vector3.one * Size;
            FaceBase();
            SetTint(type.color, 0f);
            gameObject.SetActive(true);

            if (spawn.climb)
            {
                // An der Tisch-Front hochklettern: Gesicht zur Kante, Füße unter der Platte.
                m_Local = spawn.local;
                m_ClimbOut = spawn.outward;
                transform.rotation = Quaternion.LookRotation(field.transform.TransformDirection(-spawn.outward), field.transform.up);
                if (HasModel)
                    Play(type.climbAnim, WrapMode.Loop);
                EnterPhase(Phase.Climbing, 0f);
            }
            else if (HasModel && Play(type.spawnAnim, WrapMode.ClampForever))
                EnterPhase(Phase.Spawning, ClipLength(type.spawnAnim));
            else
                StartMoving();
        }

        void Update()
        {
            m_PhaseTimer -= Time.deltaTime;
            switch (m_Phase)
            {
                case Phase.Climbing:
                    CheckHandHit();
                    if (m_Phase == Phase.Climbing)
                        Climb();
                    break;
                case Phase.Spawning:
                    CheckHandHit();
                    if (m_PhaseTimer <= 0f && m_Phase == Phase.Spawning)
                        StartMoving();
                    break;
                case Phase.Moving:
                    CheckHandHit();
                    if (m_Phase == Phase.Moving)
                        Move();
                    break;
                case Phase.Falling:
                    Fall();
                    break;
                case Phase.Dying:
                    if (m_PhaseTimer <= 0f)
                    {
                        m_Local = m_Field.transform.InverseTransformPoint(transform.position);
                        EnterPhase(Phase.Sinking, 0f);
                    }
                    break;
                case Phase.Sinking:
                    // Versinkt in der Tischplatte – die Tiefenmaske verdeckt alles unterhalb.
                    m_Local.y -= 0.07f * Time.deltaTime;
                    transform.position = m_Field.transform.TransformPoint(m_Local);
                    if (m_Local.y < -Size * 1.2f)
                        m_Spawner.Despawn(this);
                    break;
            }

            if (m_FlashUntil > 0f && Time.unscaledTime > m_FlashUntil)
            {
                m_FlashUntil = 0f;
                SetTint(Type.color, 0f);
            }
        }

        void StartMoving()
        {
            if (HasModel)
            {
                Play(Type.moveAnim, WrapMode.Loop);
                m_Anim[Type.moveAnim].speed = m_SpeedMul;
            }
            EnterPhase(Phase.Moving, 0f);
        }

        void Move()
        {
            // Bewegungsvektor = von der eigenen Position zur Basis (Feld-Lokalraum, auf der Tischebene).
            var baseComp = m_Field.BaseInstance;
            var local = m_Field.transform.InverseTransformPoint(transform.position);
            var baseLocal = m_Field.BaseLocalPosition;
            var toBase = new Vector3(baseLocal.x - local.x, 0f, baseLocal.z - local.z);
            var dist = toBase.magnitude;
            var reach = m_Field.PitHalfSize + (HasModel ? Size * 0.1f : Size * 0.5f);

            if (dist <= reach)
            {
                StartFalling(local);
                return;
            }

            var step = Type.speed * m_SpeedMul * Time.deltaTime;
            local += toBase / dist * Mathf.Min(step, dist);
            local += m_Knockback * Time.deltaTime;
            m_Knockback = Vector3.Lerp(m_Knockback, Vector3.zero, 1f - Mathf.Exp(-6f * Time.deltaTime));

            local.x = Mathf.Clamp(local.x, -m_Field.halfExtents.x, m_Field.halfExtents.x);
            local.z = Mathf.Clamp(local.z, -m_Field.halfExtents.y, m_Field.halfExtents.y);
            if (HasModel)
            {
                local.y = 0.004f;
            }
            else
            {
                m_Bob += Time.deltaTime * 8f;
                local.y = Size * 0.5f + 0.004f + Mathf.Abs(Mathf.Sin(m_Bob)) * Size * 0.3f;
            }
            transform.position = m_Field.transform.TransformPoint(local);
            FaceBase();
        }

        void Climb()
        {
            m_Local.y += Type.climbSpeed * m_SpeedMul * Time.deltaTime;
            if (HasModel && m_Anim[Type.climbAnim] != null)
            {
                var st = m_Anim[Type.climbAnim];
                if (st.time > st.length * Type.climbLoopPortion)
                    st.time = 0f;
            }
            if (m_Local.y >= 0.004f)
            {
                // Oben angekommen: über die Kante aufs Feld ziehen.
                m_Local.y = 0.004f;
                m_Local -= m_ClimbOut * (Size * 0.45f);
                transform.position = m_Field.transform.TransformPoint(m_Local);
                StartMoving();
                return;
            }
            transform.position = m_Field.transform.TransformPoint(m_Local);
        }

        /// <summary>Am Lochrand: kleiner Hüpfer (Salto), dann mit Schwerkraft ins Loch.</summary>
        void StartFalling(Vector3 local)
        {
            m_Local = local;
            m_VerticalVel = 0.35f;
            m_DamageDealt = false;
            if (HasModel)
                Play(Type.fallAnim, WrapMode.ClampForever);
            Sfx.Play("enemy_fall", 0.9f, followTime: true);
            EnterPhase(Phase.Falling, 0f);
        }

        void Fall()
        {
            const float gravity = 1.6f; // Tischmaßstab: langsamer als 9.81, damit der Sturz lesbar bleibt
            var dt = Time.deltaTime;
            var centre = m_Field.BaseLocalPosition;
            var toCentre = new Vector3(centre.x - m_Local.x, 0f, centre.z - m_Local.z);
            m_Local += Vector3.ClampMagnitude(toCentre, 0.25f * dt);
            m_VerticalVel -= gravity * dt;
            m_Local.y += m_VerticalVel * dt;
            transform.position = m_Field.transform.TransformPoint(m_Local);

            if (!m_DamageDealt && m_Local.y < -Size * 0.5f)
            {
                m_DamageDealt = true;
                m_Field.BaseInstance.Damage(Type.damage);
            }
            if (m_Local.y < -Mathf.Min(m_Field.PitDepth * 0.8f, Size * 2.5f))
                m_Spawner.Despawn(this);
        }

        void FaceBase()
        {
            var dir = m_Field.transform.TransformPoint(m_Field.BaseLocalPosition) - transform.position;
            dir = Vector3.ProjectOnPlane(dir, m_Field.transform.up);
            if (dir.sqrMagnitude > 1e-8f)
                transform.rotation = Quaternion.LookRotation(dir.normalized, m_Field.transform.up);
        }

        void CheckHandHit()
        {
            var hand = HandProjector.Instance;
            if (hand == null || !hand.InField || Time.unscaledTime < m_HitCooldownUntil)
                return;

            var tuning = m_Spawner.Tuning;
            // Ganze Wischstrecke seit dem letzten Frame prüfen – schnelle Wische springen sonst über Gegner hinweg.
            var handLocal = m_Field.transform.InverseTransformPoint(hand.WorldPos);
            var prevLocal = m_Field.transform.InverseTransformPoint(hand.PrevWorldPos);
            var myLocal = m_Field.transform.InverseTransformPoint(transform.position);
            var a = new Vector2(prevLocal.x, prevLocal.z);
            var b = new Vector2(handLocal.x, handLocal.z);
            var me = new Vector2(myLocal.x, myLocal.z);
            var ab = b - a;
            var t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(me - a, ab) / ab.sqrMagnitude) : 1f;
            var bodyRadius = HasModel ? Size * 0.3f : Size * 0.5f;
            if ((me - (a + ab * t)).magnitude > tuning.hitRadius + bodyRadius)
                return;
            if (hand.Velocity.magnitude < tuning.minHitSpeed || hand.Height > tuning.maxHitHeight)
                return;

            m_HitCooldownUntil = Time.unscaledTime + tuning.hitCooldown;
            var handVelLocal = m_Field.transform.InverseTransformDirection(hand.Velocity);
            var push = new Vector3(handVelLocal.x, 0f, handVelLocal.z);
            m_Knockback = Vector3.ClampMagnitude(push, 0.6f) * tuning.knockback;
            TakeHit();
        }

        /// <summary>Druckwelle: Rückstoß im Feld-Lokalraum (m/s).</summary>
        public void Blast(Vector3 localPush)
        {
            m_Knockback = localPush;
            m_FlashUntil = Time.unscaledTime + 0.15f;
            SetTint(Color.white, 0.5f);
        }

        void TakeHit()
        {
            m_Hp--;
            Haptics.Pulse(20);
            m_FlashUntil = Time.unscaledTime + 0.1f;
            SetTint(Color.white, 0.8f);
            if (m_Hp <= 0)
            {
                m_Spawner.Kill(this);
                return;
            }
            Sfx.Play("enemy_hit", 0.9f, followTime: true);
        }

        /// <summary>Vom Spawner beim Kill: Todesanimation, danach zurück in den Pool.</summary>
        public void BeginDeath()
        {
            if (HasModel && Play(Type.deathAnim, WrapMode.ClampForever))
                EnterPhase(Phase.Dying, ClipLength(Type.deathAnim) + 0.3f);
            else
                EnterPhase(Phase.Dying, 0f);
        }

        /// <summary>Game Over: Überlebende feiern auf den Trümmern.</summary>
        public void Dance()
        {
            if (!Alive)
                return;
            if (HasModel)
                Play(Type.danceAnim, WrapMode.Loop);
            EnterPhase(Phase.Dancing, 0f);
        }

        public void Hide()
        {
            if (m_Anim != null)
                m_Anim.Stop();
            gameObject.SetActive(false);
        }

        void EnterPhase(Phase p, float duration)
        {
            m_Phase = p;
            m_PhaseTimer = duration;
        }

        bool Play(string clip, WrapMode wrap)
        {
            if (m_Anim == null || string.IsNullOrEmpty(clip) || m_Anim[clip] == null)
                return false;
            m_Anim[clip].wrapMode = wrap;
            m_Anim[clip].speed = 1f;
            m_Anim.CrossFade(clip, 0.15f);
            return true;
        }

        float ClipLength(string clip) => m_Anim != null && m_Anim[clip] != null ? m_Anim[clip].length : 0f;

        void SetTint(Color c, float emissive)
        {
            foreach (var r in m_Renderers)
            {
                r.GetPropertyBlock(m_Mpb);
                if (HasModel)
                {
                    m_Mpb.SetColor(s_GltfBaseColor, c);
                    m_Mpb.SetColor(s_GltfEmissive, Color.white * emissive);
                }
                else
                {
                    m_Mpb.SetColor(s_BaseColor, emissive > 0f ? Color.white : c);
                }
                r.SetPropertyBlock(m_Mpb);
            }
        }
    }
}
