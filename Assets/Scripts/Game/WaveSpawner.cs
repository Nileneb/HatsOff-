using System;
using System.Collections.Generic;
using FunArKiller.FX;
using UnityEngine;

namespace FunArKiller.Game
{
    [Serializable]
    public class HitTuning
    {
        [Tooltip("Trefferradius um die Hand (Meter)")] public float hitRadius = 0.04f;
        [Tooltip("Mindest-Handgeschwindigkeit (m/s), damit Ruhighalten nicht trifft")] public float minHitSpeed = 0.12f;
        public float hitCooldown = 0.2f;
        public float knockback = 0.5f;
        [Tooltip("Fingerspitze höchstens so hoch über dem Tisch (m), damit ein Wisch trifft")] public float maxHitHeight = 0.08f;
    }

    /// <summary>
    /// Prozedurale Wellen: Anzahl, Tempo und Gegnermix steigen pro Welle. Gegner sind gepoolte Primitive.
    /// </summary>
    public class WaveSpawner : MonoBehaviour
    {
        [SerializeField] Material enemyMaterial;
        public HitTuning Tuning = new();

        [Header("Wellenkurve")]
        [SerializeField] int baseCount = 5;
        [SerializeField] int countPerWave = 2;
        [SerializeField] float baseInterval = 1.4f;
        [SerializeField] float minInterval = 0.45f;
        [SerializeField] float speedGrowthPerWave = 0.06f;

        [SerializeField, Tooltip("Standard-Modell für alle Typen ohne eigenes Modell (z. B. Strohhut-Wanderer)")] GameObject defaultModel;
        [SerializeField, Tooltip("Globaler Größenfaktor für alle Gegnertypen")] float sizeScale = 1.6f;
        public float SizeScale => sizeScale;

        // Modell-Größen = Körperhöhe in Metern (Tisch-Maßstab: ~6 cm Figuren).
        [SerializeField] List<EnemyType> enemyTypes = new()
        {
            new EnemyType { name = "Wanderer", shape = PrimitiveType.Sphere, color = Color.white, size = 0.06f, speed = 0.04f, hp = 1, score = 10, minWave = 1, weight = 3f },
            new EnemyType { name = "Sprinter", shape = PrimitiveType.Capsule, color = new Color(1f, 0.75f, 0.45f), size = 0.05f, speed = 0.08f, hp = 1, score = 15, minWave = 2, weight = 2f, moveAnim = "Running" },
            new EnemyType { name = "Brocken", shape = PrimitiveType.Cube, color = new Color(0.7f, 0.6f, 1f), size = 0.09f, speed = 0.028f, hp = 3, damage = 2, score = 30, minWave = 3, weight = 1f },
            new EnemyType { name = "Teiler", shape = PrimitiveType.Sphere, color = new Color(0.6f, 1f, 0.7f), size = 0.075f, speed = 0.035f, hp = 2, score = 20, minWave = 4, weight = 1f, splitIntoIndex = 4, splitCount = 3 },
            new EnemyType { name = "Mini", shape = PrimitiveType.Sphere, color = new Color(0.6f, 1f, 0.7f), size = 0.035f, speed = 0.07f, hp = 1, score = 5, minWave = 999, weight = 0f, moveAnim = "Running", spawnAnim = "" },
        };

        public event Action<Enemy> EnemyKilled;

        public bool Spawning { get; private set; }
        public int AliveCount => m_Alive.Count;

        readonly List<Enemy> m_Alive = new();
        readonly List<Enemy> m_Leaving = new(); // sterbend / tanzend – zählt nicht mehr als Gegner
        readonly Dictionary<int, Stack<Enemy>> m_Pool = new();
        Playfield m_Field;
        int m_Remaining;
        float m_Interval;
        float m_SpeedMul;
        float m_NextSpawn;
        int m_Wave;

        public void Bind(Playfield field) => m_Field = field;

        public void StartWave(int wave)
        {
            m_Wave = wave;
            m_Remaining = baseCount + countPerWave * (wave - 1);
            m_Interval = Mathf.Max(minInterval, baseInterval * Mathf.Pow(0.92f, wave - 1));
            m_SpeedMul = 1f + speedGrowthPerWave * (wave - 1);
            m_NextSpawn = 0.3f;
            Spawning = true;
        }

        void Update()
        {
            if (!Spawning || m_Field == null)
                return;

            m_NextSpawn -= Time.deltaTime; // Spielzeit: steht still ohne Hand im Feld
            if (m_NextSpawn > 0f)
                return;

            var typeIndex = PickType();
            var type = enemyTypes[typeIndex];
            var spawn = m_Field.RandomSpawn(type.size * sizeScale * 0.35f);
            Spawn(typeIndex, spawn);
            m_NextSpawn = m_Interval * UnityEngine.Random.Range(0.7f, 1.3f);
            if (--m_Remaining <= 0)
                Spawning = false;
        }

        int PickType()
        {
            var total = 0f;
            for (var i = 0; i < enemyTypes.Count; i++)
                if (enemyTypes[i].minWave <= m_Wave)
                    total += enemyTypes[i].weight;
            var r = UnityEngine.Random.value * total;
            for (var i = 0; i < enemyTypes.Count; i++)
            {
                if (enemyTypes[i].minWave > m_Wave)
                    continue;
                r -= enemyTypes[i].weight;
                if (r <= 0f)
                    return i;
            }
            return 0;
        }

        Enemy Spawn(int typeIndex, Vector3 worldPos) =>
            Spawn(typeIndex, new Playfield.SpawnPoint { local = m_Field.transform.InverseTransformPoint(worldPos) });

        Enemy Spawn(int typeIndex, Playfield.SpawnPoint spawnPoint)
        {
            var type = enemyTypes[typeIndex];
            if (!m_Pool.TryGetValue(typeIndex, out var stack))
                m_Pool[typeIndex] = stack = new Stack<Enemy>();

            Enemy enemy;
            if (stack.Count > 0)
                enemy = stack.Pop();
            else
                enemy = Create(type);

            enemy.Init(this, m_Field, type, typeIndex, m_SpeedMul, spawnPoint);
            m_Alive.Add(enemy);
            Sfx.Play("enemy_spawn", 0.5f, followTime: true);
            return enemy;
        }

        Enemy Create(EnemyType type)
        {
            var model = type.model != null ? type.model : defaultModel;
            GameObject go;
            if (model != null)
            {
                go = new GameObject(type.name);
                var inst = Instantiate(model, go.transform, false);
                // Modellhöhe auf type.size normieren.
                var height = MeasureHeight(inst);
                inst.transform.localScale = Vector3.one * (height > 1e-4f ? type.size * sizeScale / height : 1f);
            }
            else
            {
                go = GameObject.CreatePrimitive(type.shape);
                go.name = type.name;
                Destroy(go.GetComponent<Collider>());
                if (enemyMaterial != null)
                    go.GetComponent<Renderer>().sharedMaterial = enemyMaterial;
            }
            var enemy = go.AddComponent<Enemy>();
            enemy.Setup();
            return enemy;
        }

        static float MeasureHeight(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return 0f;
            var b = renderers[0].bounds;
            foreach (var r in renderers)
                b.Encapsulate(r.bounds);
            return b.size.y;
        }

        public void Kill(Enemy enemy)
        {
            if (!enemy.Alive)
                return;
            var pos = enemy.transform.position;
            var type = enemy.Type;
            m_Alive.Remove(enemy);
            m_Leaving.Add(enemy);
            EnemyKilled?.Invoke(enemy);
            enemy.BeginDeath();
            Sfx.Play("enemy_death", 0.9f, followTime: true);
            if (type.splitIntoIndex >= 0 && type.splitCount > 0)
                Sfx.Play("enemy_split", 0.8f, followTime: true);

            if (type.splitIntoIndex >= 0 && type.splitCount > 0)
            {
                for (var i = 0; i < type.splitCount; i++)
                {
                    var offset = Quaternion.AngleAxis(360f / type.splitCount * i, m_Field.transform.up) * m_Field.transform.forward * type.size * sizeScale * 0.5f;
                    Spawn(type.splitIntoIndex, pos + offset);
                }
            }
        }

        /// <summary>
        /// Faust-Granate: alle lebenden Gegner im killRadius sterben (egal wie viel HP),
        /// bis pushRadius werden sie weggeschleudert. Gibt die Zahl der Kills zurück.
        /// </summary>
        public int Explode(Vector3 worldPos, float killRadius, float pushRadius)
        {
            if (m_Field == null)
                return 0;
            var centre = m_Field.transform.InverseTransformPoint(worldPos);
            var killed = 0;
            foreach (var e in m_Alive.ToArray())
            {
                if (!e.Alive)
                    continue;
                var local = m_Field.transform.InverseTransformPoint(e.transform.position);
                var d = new Vector3(local.x - centre.x, 0f, local.z - centre.z);
                var dist = d.magnitude;
                if (dist <= killRadius)
                {
                    Kill(e);
                    killed++;
                }
                else if (dist <= pushRadius)
                {
                    var strength = Mathf.Lerp(0.5f, 0.1f, (dist - killRadius) / Mathf.Max(pushRadius - killRadius, 1e-4f));
                    e.Blast(d / dist * strength);
                }
            }
            return killed;
        }

        /// <summary>Gegner verschwindet (Pool). Für lebende, sterbende und tanzende.</summary>
        public void Despawn(Enemy enemy)
        {
            if (!m_Alive.Remove(enemy) && !m_Leaving.Remove(enemy))
                return;
            enemy.Hide();
            m_Pool[enemy.TypeIndex].Push(enemy);
        }

        /// <summary>Game Over: keine neuen Gegner, Überlebende tanzen.</summary>
        public void Celebrate()
        {
            Spawning = false;
            foreach (var e in m_Alive)
            {
                e.Dance();
                m_Leaving.Add(e);
            }
            m_Alive.Clear();
        }

        public void ClearAll()
        {
            Spawning = false;
            for (var i = m_Alive.Count - 1; i >= 0; i--)
                Despawn(m_Alive[i]);
            for (var i = m_Leaving.Count - 1; i >= 0; i--)
                Despawn(m_Leaving[i]);
        }
    }
}
