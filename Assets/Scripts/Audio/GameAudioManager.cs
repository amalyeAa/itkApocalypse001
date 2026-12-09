using System.Collections.Generic;
using UnityEngine;

public class GameAudioManager : MonoBehaviour
{
    public static GameAudioManager Instance { get; private set; }

    [Header("Ambience Clips (2D Loop)")]
    public AudioClip dayAmbienceClip;
    public AudioClip nightAmbienceClip;

    [Header("Door Clips (3D)")]
    public AudioClip doorOpenClip;
    public AudioClip doorCloseClip;

    [Header("Item Clips (2D)")]
    public AudioClip foodEatClip;
    public AudioClip bandageUseClip;

    [Header("Player Movement & Weapon Clips (2D)")]
    public AudioClip walkClip;
    public AudioClip runClip;
    public AudioClip woodSwingClip;

    [Header("Zombie Clips (3D)")]
    public AudioClip zombieGrowlClip;

    [Header("Ambience Settings")]
    public SurvivalCycleManager survivalCycleManager;
    public EvacuationEndingManager evacuationEndingManager;
    [Range(0f, 1f)] public float dayAmbienceVolume = 0.35f;
    [Range(0f, 1f)] public float nightAmbienceVolume = 0.42f;
    [Range(0f, 1f)] public float pausedAmbienceMultiplier = 0.3f;
    public float ambienceCrossfadeSpeed = 1.2f;

    [Header("Background Music (BGM - Local AudioClip)")]
    [Tooltip("Musik latar suasana horror/tension saat menjelajah (isi dengan file audio lokal berlisensi).")]
    public AudioClip explorationBgmClip;
    [Tooltip("Musik menegangkan saat dikejar atau diserang zombie (isi dengan file audio lokal berlisensi).")]
    public AudioClip chaseBgmClip;
    [Tooltip("Musik latar saat Cutscene / Ending Evakuasi.")]
    public AudioClip cutsceneBgmClip;
    [Tooltip("Opsional: musik singkat saat Game Over. Jika kosong, musik gameplay akan berhenti.")]
    public AudioClip gameOverBgmClip;

    [Header("BGM Settings")]
    [Range(0f, 1f)] public float bgmVolume = 0.28f;
    [Range(0f, 1f)] public float explorationRelativeVolume = 0.75f;
    [Range(0f, 1f)] public float pausedBgmMultiplier = 0.35f;
    public float bgmCrossfadeSpeed = 1.6f;
    public float chaseHoldDuration = 2.5f;
    public float dangerCheckInterval = 0.2f;

    private const string PrefBgmVolumeKey = "ITK_BGM_Volume";
    private const string PrefBgmMutedKey = "ITK_BGM_Muted";

    public float BgmVolume => bgmVolume;
    public bool IsBgmMuted => isBgmMuted;
    public bool IsChaseMusicActive => isChaseActive;
    public bool IsCutsceneMusicActive => isCutsceneActive;

    public event System.Action<float, bool> OnBgmSettingsChanged;

    private AudioSource dayAmbienceSource;
    private AudioSource nightAmbienceSource;
    private AudioSource explorationBgmSource;
    private AudioSource chaseBgmSource;
    private AudioSource cutsceneBgmSource;
    private AudioSource gameOverBgmSource;

    private readonly HashSet<AudioSource> pausedBgmSources = new HashSet<AudioSource>();

    private SurvivalStats survivalStats;
    private GameOverManager gameOverManager;
    private bool isBgmMuted = false;
    private bool isChaseActive = false;
    private bool isCutsceneActive = false;
    private float chaseHoldTimer = 0f;
    private float nextDangerCheckTime = 0f;
    private int lastKnownStage = -1;
    private float stageDipMultiplier = 1f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        LoadBgmPreferences();
    }

    void OnDestroy()
    {
        if (survivalStats != null)
        {
            survivalStats.OnDamageTaken -= HandlePlayerDamaged;
            survivalStats.OnPlayerRevived -= HandlePlayerRevived;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    void Start()
    {
        if (survivalCycleManager == null)
        {
            survivalCycleManager = FindAnyObjectByType<SurvivalCycleManager>();
        }

        if (evacuationEndingManager == null)
        {
            evacuationEndingManager = FindAnyObjectByType<EvacuationEndingManager>();
        }

        survivalStats = FindAnyObjectByType<SurvivalStats>();
        if (survivalStats != null)
        {
            survivalStats.OnDamageTaken += HandlePlayerDamaged;
            survivalStats.OnPlayerRevived += HandlePlayerRevived;
        }

        gameOverManager = FindAnyObjectByType<GameOverManager>();
        lastKnownStage = survivalCycleManager != null ? survivalCycleManager.CurrentStageNumber : -1;

        dayAmbienceSource = CreateAudioSource("DayAmbienceSource", dayAmbienceClip, priority: 180);
        nightAmbienceSource = CreateAudioSource("NightAmbienceSource", nightAmbienceClip, priority: 180);
        explorationBgmSource = CreateAudioSource("ExplorationBgmSource", explorationBgmClip, priority: 200);
        chaseBgmSource = CreateAudioSource("ChaseBgmSource", chaseBgmClip, priority: 200);
        cutsceneBgmSource = CreateAudioSource("CutsceneBgmSource", cutsceneBgmClip, priority: 200);
        gameOverBgmSource = CreateAudioSource("GameOverBgmSource", gameOverBgmClip, priority: 200);

        bool isDaytime = survivalCycleManager == null || survivalCycleManager.IsDaytime;
        float pauseMul = Time.timeScale == 0f ? pausedAmbienceMultiplier : 1f;

        if (dayAmbienceSource != null)
        {
            dayAmbienceSource.volume = isDaytime ? dayAmbienceVolume * pauseMul : 0f;
            if (dayAmbienceSource.clip != null)
                dayAmbienceSource.Play();
        }

        if (nightAmbienceSource != null)
        {
            nightAmbienceSource.volume = !isDaytime ? nightAmbienceVolume * pauseMul : 0f;
            if (nightAmbienceSource.clip != null)
                nightAmbienceSource.Play();
        }

        EnsureClipReady(explorationBgmClip);
        EnsureClipReady(chaseBgmClip);
        EnsureClipReady(cutsceneBgmClip);
        EnsureClipReady(gameOverBgmClip);

        if (explorationBgmSource != null &&
            !isBgmMuted &&
            !IsCutsceneActive() &&
            !IsPlayerGameOver() &&
            EnsureClipReady(explorationBgmClip))
        {
            explorationBgmSource.volume = bgmVolume * explorationRelativeVolume;
            explorationBgmSource.Play();
        }
    }

    void Update()
    {
        bool isCutscene = IsCutsceneActive();
        bool isDaytime = survivalCycleManager == null || survivalCycleManager.IsDaytime;
        float pauseMul = Time.timeScale == 0f ? pausedAmbienceMultiplier : 1f;

        float targetDayVol = (!isCutscene && isDaytime) ? dayAmbienceVolume * pauseMul : 0f;
        float targetNightVol = (!isCutscene && !isDaytime) ? nightAmbienceVolume * pauseMul : 0f;
        float step = Time.unscaledDeltaTime * ambienceCrossfadeSpeed;

        if (dayAmbienceSource != null)
        {
            if (dayAmbienceSource.clip != dayAmbienceClip)
            {
                dayAmbienceSource.clip = dayAmbienceClip;
                if (dayAmbienceClip != null && !dayAmbienceSource.isPlaying)
                    dayAmbienceSource.Play();
            }

            dayAmbienceSource.volume = Mathf.MoveTowards(dayAmbienceSource.volume, targetDayVol, step);
        }

        if (nightAmbienceSource != null)
        {
            if (nightAmbienceSource.clip != nightAmbienceClip)
            {
                nightAmbienceSource.clip = nightAmbienceClip;
                if (nightAmbienceClip != null && !nightAmbienceSource.isPlaying)
                    nightAmbienceSource.Play();
            }

            nightAmbienceSource.volume = Mathf.MoveTowards(nightAmbienceSource.volume, targetNightVol, step);
        }

        UpdateBgm();
    }

    public void SetBgmVolume(float volume)
    {
        bgmVolume = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(PrefBgmVolumeKey, bgmVolume);
        PlayerPrefs.Save();
        OnBgmSettingsChanged?.Invoke(bgmVolume, isBgmMuted);
    }

    public void SetBgmMuted(bool muted)
    {
        if (isBgmMuted == muted)
            return;

        isBgmMuted = muted;
        PlayerPrefs.SetInt(PrefBgmMutedKey, isBgmMuted ? 1 : 0);
        PlayerPrefs.Save();
        OnBgmSettingsChanged?.Invoke(bgmVolume, isBgmMuted);
    }

    public void ToggleBgmMute()
    {
        SetBgmMuted(!isBgmMuted);
    }

    private void LoadBgmPreferences()
    {
        if (PlayerPrefs.HasKey(PrefBgmVolumeKey))
        {
            bgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgmVolumeKey, bgmVolume));
        }

        isBgmMuted = PlayerPrefs.GetInt(PrefBgmMutedKey, 0) == 1;
    }

    private void HandlePlayerDamaged(float actualDamage, float normalizedDamage)
    {
        // Hanya perpanjang Chase Music jika memang ada zombie yang sedang mengejar/menyerang
        // (agar FallDamage atau damage non-chase tidak memicu Chase Music secara palsu)
        if (actualDamage > 0f && !IsPlayerGameOver() && !IsCutsceneActive() && HasAnyZombieChasing())
        {
            chaseHoldTimer = Mathf.Max(chaseHoldTimer, chaseHoldDuration);
            isChaseActive = true;
        }
    }

    private void HandlePlayerRevived()
    {
        chaseHoldTimer = 0f;
        isChaseActive = false;

        StopAndClearSource(gameOverBgmSource);
        StopAndClearSource(cutsceneBgmSource);
    }

    private bool IsCutsceneActive()
    {
        return evacuationEndingManager != null && evacuationEndingManager.IsEndingActive;
    }

    private bool IsPlayerGameOver()
    {
        if (survivalStats != null && survivalStats.IsGameOver)
            return true;

        if (gameOverManager != null && gameOverManager.IsGameOver())
            return true;

        return false;
    }

    private void UpdateBgm()
    {
        // Pantau perpindahan stage agar transisi musik berjalan mulus tanpa bertumpuk
        if (survivalCycleManager != null && survivalCycleManager.CurrentStageNumber != lastKnownStage)
        {
            lastKnownStage = survivalCycleManager.CurrentStageNumber;
            stageDipMultiplier = 0.25f;
            isChaseActive = false;
            chaseHoldTimer = 0f;
            StopAndClearSource(chaseBgmSource);
        }

        stageDipMultiplier = Mathf.MoveTowards(stageDipMultiplier, 1f, Time.unscaledDeltaTime * 0.9f);

        bool isCutscene = IsCutsceneActive();
        bool isGameOver = !isCutscene && IsPlayerGameOver();
        isCutsceneActive = isCutscene;

        if (!isCutscene && !isGameOver)
        {
            UpdateDangerState();
        }
        else
        {
            isChaseActive = false;
            chaseHoldTimer = 0f;
        }

        float effectiveBgmMaster = isBgmMuted ? 0f : bgmVolume;
        float pauseMul = (!isCutscene && !isGameOver && Time.timeScale == 0f) ? pausedBgmMultiplier : 1f;
        float gameplayMul = (isCutscene || isGameOver) ? 0f : effectiveBgmMaster * pauseMul * stageDipMultiplier;

        bool hasChaseClip = chaseBgmClip != null;
        float targetExplorationVol = (!isCutscene && !isGameOver && (!isChaseActive || !hasChaseClip))
            ? gameplayMul * (isChaseActive ? 1f : explorationRelativeVolume)
            : 0f;
        float targetChaseVol = (!isCutscene && !isGameOver && isChaseActive && hasChaseClip)
            ? gameplayMul
            : 0f;
        float targetCutsceneVol = (isCutscene && cutsceneBgmClip != null)
            ? effectiveBgmMaster
            : 0f;
        float targetGameOverVol = (isGameOver && gameOverBgmClip != null)
            ? effectiveBgmMaster
            : 0f;

        float bgmStep = Time.unscaledDeltaTime * ((isGameOver || isCutscene) ? bgmCrossfadeSpeed * 1.8f : bgmCrossfadeSpeed);
        bool stopGameplayTracks = isCutscene || isGameOver;

        UpdateBgmTrack(explorationBgmSource, explorationBgmClip, targetExplorationVol, bgmStep, stopWhenSilent: stopGameplayTracks);
        UpdateBgmTrack(chaseBgmSource, chaseBgmClip, targetChaseVol, bgmStep, stopWhenSilent: stopGameplayTracks);
        UpdateBgmTrack(cutsceneBgmSource, cutsceneBgmClip, targetCutsceneVol, bgmStep, stopWhenSilent: true);
        UpdateBgmTrack(gameOverBgmSource, gameOverBgmClip, targetGameOverVol, bgmStep, stopWhenSilent: true);
    }

    private void UpdateDangerState()
    {
        if (chaseHoldTimer > 0f)
        {
            chaseHoldTimer = Mathf.Max(0f, chaseHoldTimer - Time.deltaTime);
        }

        if (Time.unscaledTime >= nextDangerCheckTime)
        {
            nextDangerCheckTime = Time.unscaledTime + Mathf.Max(0.1f, dangerCheckInterval);

            if (HasAnyZombieChasing())
            {
                chaseHoldTimer = Mathf.Max(chaseHoldTimer, chaseHoldDuration);
            }
        }

        isChaseActive = chaseHoldTimer > 0f;
    }

    private static bool HasAnyZombieChasing()
    {
        foreach (ZombieAI zombie in ZombieAI.ActiveZombies)
        {
            if (zombie != null && zombie.IsChasingPlayer)
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateBgmTrack(AudioSource source, AudioClip clip, float targetVolume, float step, bool stopWhenSilent)
    {
        if (source == null)
            return;

        if (source.clip != clip)
        {
            source.clip = clip;
            StopAndClearSource(source);
        }

        if (clip == null)
        {
            source.volume = 0f;
            if (source.isPlaying || source.clip != null)
            {
                StopAndClearSource(source);
            }
            else
            {
                pausedBgmSources.Remove(source);
            }
            return;
        }

        if (targetVolume > 0.001f && !source.isPlaying)
        {
            if (EnsureClipReady(clip))
            {
                if (pausedBgmSources.Remove(source) && source.time > 0.01f)
                {
                    source.UnPause();
                }
                else
                {
                    source.Play();
                }
            }
        }

        source.volume = Mathf.MoveTowards(source.volume, targetVolume, step);

        if (targetVolume <= 0.001f && source.volume <= 0.001f && source.isPlaying)
        {
            source.volume = 0f;
            if (stopWhenSilent)
            {
                StopAndClearSource(source);
            }
            else
            {
                source.Pause();
                pausedBgmSources.Add(source);
            }
        }
    }

    private void StopAndClearSource(AudioSource source)
    {
        if (source == null)
            return;

        pausedBgmSources.Remove(source);
        if (source.isPlaying || (source.clip != null && source.time > 0f))
        {
            source.Stop();
        }
    }

    private static bool EnsureClipReady(AudioClip clip)
    {
        if (clip == null)
            return false;

        if (clip.loadType == AudioClipLoadType.Streaming)
            return true;

        if (clip.loadState == AudioDataLoadState.Unloaded)
            clip.LoadAudioData();

        return clip.loadState == AudioDataLoadState.Loaded;
    }

    private AudioSource CreateAudioSource(string childName, AudioClip clip, int priority)
    {
        GameObject child = new GameObject(childName);
        child.transform.SetParent(transform, false);

        AudioSource source = child.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.priority = priority;
        source.volume = 0f;
        return source;
    }
}
