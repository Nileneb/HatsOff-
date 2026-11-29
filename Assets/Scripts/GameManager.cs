using System;
using FunArKiller.Ads;
using FunArKiller.AR;
using FunArKiller.FX;
using FunArKiller.Game;
using FunArKiller.Hand;
using UnityEngine;

/// <summary>
/// Spielablauf: Placing → Ready (Hand ins Feld halten startet die Welle) → Wave → Ready … → GameOver.
/// </summary>
public class GameManager : MonoBehaviour
{
    public enum State { Placing, Ready, Wave, GameOver }

    public static GameManager Instance { get; private set; }

    [SerializeField] PlayfieldPlacer placer;
    [SerializeField] WaveSpawner spawner;
    [SerializeField] TimeController timeController;
    [SerializeField] HandProjector hand;
    [SerializeField] AdsManager ads;

    [SerializeField, Tooltip("So lange (s) muss die Hand im Feld sein, um die nächste Welle zu starten")] float readyHoldTime = 0.8f;
    [SerializeField, Tooltip("Interstitial nach jeder n-ten geschafften Welle (0 = nie)")] int interstitialEveryNWaves = 3;
    [SerializeField] int waveClearBonus = 50;
    [SerializeField, Tooltip("Faust-Granaten, die pro Welle dazukommen (sammelbar)")] int grenadesPerWave = 3;

    const string k_HighscoreKey = "highscore";

    public State Current { get; private set; } = State.Placing;
    public int Wave { get; private set; } = 1;
    public int Score { get; private set; }
    public int Highscore { get; private set; }
    public bool ReviveAvailable => !m_ReviveUsed && ads != null && ads.RewardedReady;
    public float ReadyProgress => Mathf.Clamp01(m_ReadyHold / readyHoldTime);
    public HomeBase Base => placer.Current != null ? placer.Current.BaseInstance : null;
    public int Grenades { get; private set; }

    public event Action<State> StateChanged;
    public event Action ScoreChanged;
    public event Action<int, int> BaseHpChanged;
    public event Action GrenadesChanged;

    bool m_ReviveUsed;
    float m_ReadyHold;

    void Awake()
    {
        Instance = this;
        Highscore = PlayerPrefs.GetInt(k_HighscoreKey, 0);
    }

    void OnEnable()
    {
        placer.Placed += OnPlaced;
        spawner.EnemyKilled += OnEnemyKilled;
    }

    void OnDisable()
    {
        placer.Placed -= OnPlaced;
        spawner.EnemyKilled -= OnEnemyKilled;
    }

    void Start() => Replace();

    void Update()
    {
        switch (Current)
        {
            case State.Ready:
                // Erste Welle: Start-Geste = Hand flach aufs Feld → misst gleichzeitig die echte Handgröße.
                // Mit laufender Hand-KI startet nur die echte Hand (nicht der Finger auf dem Display, z. B. direkt nach dem Platzieren).
                var startHand = hand.InField && !(hand.FromTouch && hand.UsingAi && !Application.isEditor);
                if (Wave == 1 && startHand)
                    hand.SampleFlatHand();
                m_ReadyHold = startHand
                    ? m_ReadyHold + Time.unscaledDeltaTime
                    : Mathf.Max(0f, m_ReadyHold - Time.unscaledDeltaTime * 2f);
                if (m_ReadyHold >= readyHoldTime)
                    BeginWave();
                break;

            case State.Wave:
                if (!spawner.Spawning && spawner.AliveCount == 0)
                    CompleteWave();
                break;
        }
    }

    // ---------- Aktionen (UI) ----------

    /// <summary>Spielfeld (neu) platzieren.</summary>
    public void Replace()
    {
        spawner.ClearAll();
        timeController.Active = false;
        hand.Field = null;
        ResetRun();
        SetState(State.Placing);
        placer.BeginPlacement();
    }

    public void Restart()
    {
        spawner.ClearAll();
        ResetRun();
        if (Base != null)
            Base.HealFull();
        SetState(State.Ready);
    }

    public void RequestRevive()
    {
        if (!ReviveAvailable)
            return;
        ads.ShowRewarded(() =>
        {
            m_ReviveUsed = true;
            Sfx.Play("revive");
            spawner.ClearAll();
            Base.HealFull();
            SetState(State.Ready); // gleiche Welle nochmal
        });
    }

    /// <summary>Faust-Granate verbrauchen (nur während einer Welle).</summary>
    public bool TryUseGrenade()
    {
        if (Current != State.Wave || Grenades <= 0)
            return false;
        Grenades--;
        GrenadesChanged?.Invoke();
        return true;
    }

    // ---------- Ablauf ----------

    void OnPlaced(Playfield field)
    {
        hand.Field = field;
        spawner.Bind(field);
        field.BaseInstance.HpChanged += (hp, max) => BaseHpChanged?.Invoke(hp, max);
        field.BaseInstance.Died += OnBaseDied;
        BaseHpChanged?.Invoke(field.BaseInstance.Hp, field.BaseInstance.maxHp);
        Sfx.Play("field_place");
        SetState(State.Ready);
    }

    void BeginWave()
    {
        placer.Lock(); // Feld wächst ab jetzt nicht mehr mit
        if (Wave == 1)
            hand.FinishCalibration();
        spawner.StartWave(Wave);
        Grenades += grenadesPerWave;
        GrenadesChanged?.Invoke();
        Sfx.Play("wave_start");
        Sfx.Play("grenade_unlock", 0.8f);
        SetState(State.Wave);
    }

    void CompleteWave()
    {
        AddScore(waveClearBonus * Wave);
        var cleared = Wave;
        Wave++;
        Sfx.Play("wave_clear");
        SetState(State.Ready);
        if (interstitialEveryNWaves > 0 && cleared % interstitialEveryNWaves == 0 && ads != null)
            ads.ShowInterstitial();
    }

    void OnBaseDied()
    {
        spawner.Celebrate(); // Überlebende tanzen auf den Trümmern
        Sfx.Play("game_over");
        if (Score > Highscore)
        {
            Highscore = Score;
            PlayerPrefs.SetInt(k_HighscoreKey, Highscore);
            PlayerPrefs.Save();
        }
        SetState(State.GameOver);
    }

    void OnEnemyKilled(Enemy enemy) => AddScore(enemy.Type.score);

    void AddScore(int amount)
    {
        Score += amount;
        ScoreChanged?.Invoke();
    }

    void ResetRun()
    {
        Score = 0;
        Wave = 1;
        m_ReviveUsed = false;
        Grenades = 0;
        GrenadesChanged?.Invoke();
        ScoreChanged?.Invoke();
    }

    void SetState(State s)
    {
        Current = s;
        m_ReadyHold = 0f;
        timeController.Active = s == State.Wave;
        // Hand-KI braucht niemand beim Platzieren – ARCore bekommt dann die volle Leistung zum Flächen-Finden.
        if (hand.Ai != null)
            hand.Ai.Paused = s == State.Placing;
        Sfx.Music(s switch
        {
            State.Wave => "music_wave",
            State.Ready => "music_calm",
            State.GameOver => "music_gameover",
            _ => "music_menu", // fehlende IDs → Haupt-Loop music_main

        });
        StateChanged?.Invoke(s);
    }
}
