using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FunArKiller.FX
{
    /// <summary>
    /// Sound-Zentrale: lädt alle Clips aus Assets/Resources/Audio (auch Unterordner).
    /// Dateiname = Sound-ID, Varianten mit Suffix _01, _02 … werden zufällig gewählt
    /// (enemy_hit_01.wav, enemy_hit_02.wav → Sfx.Play("enemy_hit")). Fehlende Sounds sind stumm – kein Fehler.
    /// Liste aller IDs: Docs/SOUNDS.md
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        static Sfx s_Instance;
        static readonly Regex s_Variant = new(@"_\d+$");
        const string k_MainMusic = "music_main";

        readonly Dictionary<string, List<AudioClip>> m_Clips = new();
        readonly Dictionary<string, AudioSource> m_Loops = new();
        readonly List<AudioSource> m_OneShots = new();
        AudioSource m_Music;
        AudioLowPassFilter m_MusicFilter;
        string m_MusicId;
        const float k_MusicVolume = 0.45f;

        /// <summary>Musikquelle.</summary>
        public static AudioSource MusicSource => Instance.m_Music;

        /// <summary>Musik dumpf + leiser, wenn die Zeit steht (0 = klar, 1 = eingefroren). Tonhöhe bleibt unverändert.</summary>
        public static void MusicMuffle(float amount)
        {
            var self = Instance;
            amount = Mathf.Clamp01(amount);
            self.m_MusicFilter.cutoffFrequency = Mathf.Lerp(22000f, 900f, amount * amount);
            self.m_Music.volume = k_MusicVolume * Mathf.Lerp(1f, 0.6f, amount);
        }

        static Sfx Instance
        {
            get
            {
                if (s_Instance == null)
                {
                    var go = new GameObject("Sfx");
                    DontDestroyOnLoad(go);
                    s_Instance = go.AddComponent<Sfx>();
                }
                return s_Instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap() => _ = Instance;

        void Awake()
        {
            foreach (var clip in Resources.LoadAll<AudioClip>("Audio"))
            {
                var id = s_Variant.Replace(clip.name, "");
                if (!m_Clips.TryGetValue(id, out var list))
                    m_Clips[id] = list = new List<AudioClip>();
                list.Add(clip);
            }
            // Musik auf eigenem Kind-Objekt, damit der Tiefpass nur sie trifft und nicht die Effekte.
            var musicGo = new GameObject("Music");
            musicGo.transform.SetParent(transform, false);
            m_Music = musicGo.AddComponent<AudioSource>();
            m_Music.loop = true;
            m_Music.playOnAwake = false;
            m_Music.volume = k_MusicVolume;
            m_MusicFilter = musicGo.AddComponent<AudioLowPassFilter>();
            m_MusicFilter.cutoffFrequency = 22000f;
            if (Debug.isDebugBuild)
                Debug.Log($"[Sfx] {m_Clips.Count} Sound-IDs geladen");
        }

        public static bool Has(string id) => Instance.m_Clips.ContainsKey(id);

        /// <summary>Einmaliger Sound. followTime: Tonhöhe folgt der Spielzeit (Zeitlupe klingt tief).</summary>
        public static void Play(string id, float volume = 1f, bool followTime = false, float pitchJitter = 0.06f)
        {
            Promo.Event(id);
            var self = Instance;
            if (!self.m_Clips.TryGetValue(id, out var list) || list.Count == 0)
                return;
            var src = self.FreeSource();
            src.clip = list[Random.Range(0, list.Count)];
            src.volume = volume;
            var pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            if (followTime)
                pitch *= Mathf.Clamp(Time.timeScale, 0.45f, 1.3f);
            src.pitch = pitch;
            src.Play();
        }

        /// <summary>Endlos-Sound ein-/ausblenden (volume 0 = aus). Mehrfach pro Frame aufrufbar.</summary>
        public static void Loop(string id, float volume, float pitch = 1f)
        {
            var self = Instance;
            if (!self.m_Loops.TryGetValue(id, out var src))
            {
                if (!self.m_Clips.TryGetValue(id, out var list) || list.Count == 0)
                    return;
                src = self.gameObject.AddComponent<AudioSource>();
                src.clip = list[0];
                src.loop = true;
                src.playOnAwake = false;
                src.volume = 0f;
                self.m_Loops[id] = src;
            }
            src.volume = Mathf.MoveTowards(src.volume, volume, Time.unscaledDeltaTime * 4f);
            src.pitch = pitch;
            if (src.volume > 0.001f && !src.isPlaying)
                src.Play();
            else if (src.volume <= 0.001f && src.isPlaying)
                src.Stop();
        }

        /// <summary>Musik wechseln (null = aus). Gleiche ID läuft einfach weiter.</summary>
        public static void Music(string id)
        {
            var self = Instance;
            if (id == self.m_MusicId)
                return;
            self.m_MusicId = id;
            // Fehlt die Musik für diesen Zustand, läuft der Haupt-Loop (music_main) – ohne Neustart.
            List<AudioClip> list = null;
            if (id != null && !(self.m_Clips.TryGetValue(id, out list) && list.Count > 0))
                self.m_Clips.TryGetValue(k_MainMusic, out list);
            if (list == null || list.Count == 0)
            {
                self.m_Music.Stop();
                return;
            }
            if (self.m_Music.clip == list[0] && self.m_Music.isPlaying)
                return;
            self.m_Music.clip = list[0];
            self.m_Music.Play();
        }

        AudioSource FreeSource()
        {
            foreach (var s in m_OneShots)
                if (!s.isPlaying)
                    return s;
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            m_OneShots.Add(src);
            return src;
        }
    }
}
