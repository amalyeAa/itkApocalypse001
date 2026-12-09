
using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class SurvivalCycleManager : MonoBehaviour
{
    [Header("Time Settings")]
    public float secondsPerDay = 600f;
    [Range(0f, 24f)]
    public float startingHour = 6f;

    [Header("Day Night Lighting")]
    public Light sun;
    public float dayLightIntensity = 1f;
    public float nightLightIntensity = 0.08f;

    [Header("HUD")]
    public TMP_Text dayText;
    public TMP_Text timeText;
    public TMP_Text phaseText;
    public TMP_Text survivalProgressText;
    public TMP_Text zombieKillProgressText;
    public GameObject completionPanel;
    public TMP_Text completionText;

    [Header("Ending")]
    public EvacuationEndingManager evacuationEndingManager;

    [Header("Survival Progress")]
    public string[] buildingNames =
    {
        "Gedung E",
        "Gedung F",
        "Gedung G"
    };

    public int[] requiredDays =
    {
        2,
        2,
        1
    };

    public int[] requiredKills =
    {
        5,
        8,
        12
    };

    public bool requireBothDaysAndKills = true;

    [Header("Stage Clear Mode")]
    public bool useKillTargetOnly = true;

    [Header("Survival Time Limit")]
    [Min(1)] public int maxSurvivalDays = 5;
    public GameOverManager gameOverManager;

    private GameObject runtimeCompletionBanner;
    private TMP_Text runtimeCompletionBannerText;

    private int currentBuildingIndex = 0;
    private int currentDay = 1;
    private int daysSurvivedInBuilding = 0;
    private int zombiesKilledInBuilding = 0;
    private int totalZombiesKilled = 0;

    private float currentHour;
    private float elapsedTime = 0f;

    private bool canAdvance = false;
    private bool gameCompleted = false;
    private bool timeLimitFailed = false;

    public int CurrentDay => currentDay;
    public int CurrentBuildingIndex => currentBuildingIndex;
    public int CurrentStageNumber => currentBuildingIndex + 1;
    public int DaysSurvivedInBuilding => daysSurvivedInBuilding;
    public int ZombiesKilledInBuilding => zombiesKilledInBuilding;
    public int TotalZombiesKilled => totalZombiesKilled;
    public bool CanAdvance => canAdvance;
    public bool GameCompleted => gameCompleted;
    public bool IsTimeLimitFailed => timeLimitFailed;
    public float CurrentHour => currentHour;
    public bool IsDaytime => currentHour >= 6f && currentHour < 18f;
    public string CurrentBuildingName =>
        (buildingNames != null && currentBuildingIndex >= 0 && currentBuildingIndex < buildingNames.Length)
            ? buildingNames[currentBuildingIndex]
            : string.Empty;
    public string CurrentStageLabel => $"Stage {CurrentStageNumber} - {CurrentBuildingName}";
    public int CurrentRequiredDays =>
        (requiredDays != null && currentBuildingIndex >= 0 && currentBuildingIndex < requiredDays.Length)
            ? requiredDays[currentBuildingIndex]
            : 0;
    public int CurrentRequiredKills =>
        (requiredKills != null && currentBuildingIndex >= 0 && currentBuildingIndex < requiredKills.Length)
            ? requiredKills[currentBuildingIndex]
            : 0;
    public bool HasMetDayTarget => daysSurvivedInBuilding >= CurrentRequiredDays;
    public bool HasMetKillTarget => zombiesKilledInBuilding >= CurrentRequiredKills;

    public event Action<int, string> OnBuildingAdvanced;
    public event Action<int, int> OnZombieKillProgressChanged;
    public event Action<int> OnGameCompleted;

    void Start()
    {
        currentHour = startingHour;

        if (gameOverManager == null)
            gameOverManager = FindAnyObjectByType<GameOverManager>();

        if (evacuationEndingManager == null)
            evacuationEndingManager = FindAnyObjectByType<EvacuationEndingManager>();

        if (completionPanel != null)
        {
            completionPanel.SetActive(false);
        }

        UpdateHUD();
        UpdateLighting();
    }

    void Update()
    {
        if (gameCompleted ||
            timeLimitFailed ||
            (gameOverManager != null && gameOverManager.IsGameOver()) ||
            (evacuationEndingManager != null && evacuationEndingManager.IsEndingActive))
        {
            return;
        }

        elapsedTime += Time.deltaTime;

        float safeSecondsPerDay = Mathf.Max(1f, secondsPerDay);
        float dayProgress = elapsedTime / safeSecondsPerDay;

        currentHour = (startingHour + dayProgress * 24f) % 24f;

        while (elapsedTime >= safeSecondsPerDay)
        {
            elapsedTime -= safeSecondsPerDay;
            CompleteOneDay();
            if (gameCompleted || timeLimitFailed)
                return;
        }

        UpdateHUD();
        UpdateLighting();
    }

    void CompleteOneDay()
    {
        if (gameCompleted || timeLimitFailed)
            return;

        daysSurvivedInBuilding++;

        // Batas maksimal survival adalah akhir Day 5 (jika Day 5 selesai tanpa Victory -> Game Over)
        if (maxSurvivalDays > 0 && currentDay >= maxSurvivalDays)
        {
            if (!gameCompleted)
            {
                TriggerSurvivalTimeLimitGameOver();
            }
            return;
        }

        currentDay++;

        Debug.Log("Day " + currentDay);

        EvaluateStageClearCondition();
    }

    private void TriggerSurvivalTimeLimitGameOver()
    {
        if (gameCompleted ||
            timeLimitFailed ||
            (evacuationEndingManager != null && evacuationEndingManager.IsEndingActive))
        {
            return;
        }

        timeLimitFailed = true;

        if (completionPanel != null)
            completionPanel.SetActive(false);
        if (runtimeCompletionBanner != null)
            runtimeCompletionBanner.SetActive(false);

        UpdateHUD();

        if (gameOverManager == null)
            gameOverManager = FindAnyObjectByType<GameOverManager>();

        if (gameOverManager != null)
        {
            gameOverManager.TriggerTimeLimitGameOver(
                $"Batas waktu survival {maxSurvivalDays} hari telah berakhir! Evakuasi gagal."
            );
        }
        else
        {
            Debug.LogWarning("[SurvivalCycleManager] GameOverManager tidak ditemukan saat batas Day 5 berakhir.");
        }
    }

    public void RegisterZombieKill(int zombieStage = 0)
    {
        if (gameCompleted || timeLimitFailed || (gameOverManager != null && gameOverManager.IsGameOver()))
            return;

        if (zombieStage > 0 && zombieStage != CurrentStageNumber)
            return;

        zombiesKilledInBuilding++;
        totalZombiesKilled++;

        OnZombieKillProgressChanged?.Invoke(zombiesKilledInBuilding, CurrentRequiredKills);
        EvaluateStageClearCondition();
        UpdateHUD();
    }

    private void EvaluateStageClearCondition()
    {
        if (gameCompleted || canAdvance)
            return;

        bool targetMet = (!useKillTargetOnly && requireBothDaysAndKills)
            ? (HasMetDayTarget && HasMetKillTarget)
            : HasMetKillTarget;

        if (targetMet)
        {
            canAdvance = true;
            ShowCompletionMessage();
            Debug.Log($"{CurrentStageLabel} target terpenuhi! ({zombiesKilledInBuilding}/{CurrentRequiredKills} Zombie Eliminated)");
        }
    }

    void UpdateHUD()
    {
        int hour = Mathf.FloorToInt(currentHour);
        int minute = Mathf.FloorToInt(
            (currentHour - hour) * 60f
        );

        if (dayText != null)
        {
            dayText.text = maxSurvivalDays > 0
                ? $"DAY {Mathf.Min(currentDay, maxSurvivalDays)}/{maxSurvivalDays}"
                : "DAY " + currentDay;
        }

        if (timeText != null)
            timeText.text = string.Format(
                "{0:00}:{1:00}", hour, minute
            );

        bool isDaytime = IsDaytime;

        if (phaseText != null)
        {
            phaseText.text = isDaytime
                ? "DAYTIME"
                : "NIGHTTIME";
        }

        string killProgressLabel = $"{zombiesKilledInBuilding}/{CurrentRequiredKills} Zombie Eliminated";

        if (zombieKillProgressText != null)
        {
            zombieKillProgressText.text = killProgressLabel;
        }

        if (survivalProgressText != null)
        {
            string baseProgress = useKillTargetOnly
                ? $"Stage {CurrentStageNumber} ({CurrentBuildingName})"
                : $"Stage {CurrentStageNumber} ({CurrentBuildingName}) - Survived: {daysSurvivedInBuilding}/{CurrentRequiredDays} Days";

            string statusSuffix = (canAdvance && !gameCompleted)
                ? "\n[STAGE CLEAR - Menuju Pintu Keluar!]"
                : string.Empty;

            survivalProgressText.text = zombieKillProgressText == null
                ? baseProgress + "\n" + killProgressLabel + statusSuffix
                : baseProgress + statusSuffix;
        }
    }

    void UpdateLighting()
    {
        if (sun == null)
            return;

        float sunAngle =
            (currentHour / 24f * 360f) - 90f;

        sun.transform.rotation =
            Quaternion.Euler(sunAngle, 170f, 0f);

        float daylight = Mathf.Clamp01(
            Mathf.Sin(
                (currentHour - 6f) / 12f * Mathf.PI
            )
        );

        sun.intensity = Mathf.Lerp(
            nightLightIntensity,
            dayLightIntensity,
            daylight
        );

        RenderSettings.ambientIntensity =
            Mathf.Lerp(0.25f, 1f, daylight);
    }

    void EnsureRuntimeCompletionBanner()
    {
        if (runtimeCompletionBanner != null)
            return;

        Canvas hostCanvas = null;
        GameObject sc = GameObject.Find("SurvivalCanvas");
        if (sc != null)
            hostCanvas = sc.GetComponent<Canvas>();

        if (hostCanvas == null)
        {
            GameObject canvasObj = new GameObject("StageClearBannerCanvas", typeof(Canvas), typeof(CanvasScaler));
            hostCanvas = canvasObj.GetComponent<Canvas>();
            hostCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            hostCanvas.sortingOrder = 25;
            CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
        }

        runtimeCompletionBanner = new GameObject("RuntimeStageClearBanner", typeof(RectTransform), typeof(Image), typeof(Outline));
        runtimeCompletionBanner.transform.SetParent(hostCanvas.transform, false);

        RectTransform rect = runtimeCompletionBanner.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -24f);
        rect.sizeDelta = new Vector2(680f, 84f);

        Image bg = runtimeCompletionBanner.GetComponent<Image>();
        bg.color = new Color(0.55f, 0.08f, 0.08f, 0.94f);
        bg.raycastTarget = false;

        Outline outline = runtimeCompletionBanner.GetComponent<Outline>();
        outline.effectColor = new Color(0.97f, 0.96f, 0.96f, 0.92f);
        outline.effectDistance = new Vector2(2f, -2f);

        GameObject txtObj = new GameObject("BannerText", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(runtimeCompletionBanner.transform, false);
        RectTransform txtRect = txtObj.GetComponent<RectTransform>();
        txtRect.anchorMin = Vector2.zero;
        txtRect.anchorMax = Vector2.one;
        txtRect.offsetMin = new Vector2(16f, 8f);
        txtRect.offsetMax = new Vector2(-16f, -8f);

        runtimeCompletionBannerText = txtObj.GetComponent<TextMeshProUGUI>();
        runtimeCompletionBannerText.fontSize = 21f;
        runtimeCompletionBannerText.fontStyle = FontStyles.Bold;
        runtimeCompletionBannerText.color = Color.white;
        runtimeCompletionBannerText.alignment = TextAlignmentOptions.Center;
        runtimeCompletionBannerText.raycastTarget = false;
    }

    void ShowCompletionMessage()
    {
        bool isFinalStage = buildingNames != null && currentBuildingIndex >= buildingNames.Length - 1;
        string msg;
        if (isFinalStage)
        {
            msg =
                $"SELAMAT! STAGE {CurrentStageNumber} ({CurrentBuildingName}) CLEAR!\n" +
                $"Seluruh stage berhasil diselesaikan! ({zombiesKilledInBuilding}/{CurrentRequiredKills} Zombie Eliminated)\n" +
                "Menuju akses evakuasi!";
        }
        else
        {
            string nextBuilding = (buildingNames != null && currentBuildingIndex + 1 < buildingNames.Length)
                ? buildingNames[currentBuildingIndex + 1]
                : "Gedung Berikutnya";

            msg =
                $"STAGE {CurrentStageNumber} ({CurrentBuildingName}) CLEAR! ({zombiesKilledInBuilding}/{CurrentRequiredKills} Zombie Eliminated)\n" +
                $"Akses ke Stage {CurrentStageNumber + 1} ({nextBuilding}) sudah terbuka!";
        }

        if (completionPanel != null && completionText != null)
        {
            completionPanel.SetActive(true);
            completionText.text = msg;
        }
        else
        {
            EnsureRuntimeCompletionBanner();
            if (runtimeCompletionBanner != null)
                runtimeCompletionBanner.SetActive(true);
            if (runtimeCompletionBannerText != null)
                runtimeCompletionBannerText.text = msg;
        }
    }

    public bool AdvanceToNextBuilding()
    {
        if (!canAdvance ||
            !HasMetKillTarget ||
            gameCompleted ||
            timeLimitFailed ||
            (gameOverManager != null && gameOverManager.IsGameOver()))
        {
            return false;
        }

        if (completionPanel != null)
        {
            completionPanel.SetActive(false);
        }

        if (runtimeCompletionBanner != null)
        {
            runtimeCompletionBanner.SetActive(false);
        }

        if (currentBuildingIndex >=
            buildingNames.Length - 1)
        {
            gameCompleted = true;

            Debug.Log("ALL STAGES COMPLETED!");

            OnGameCompleted?.Invoke(currentDay);

            if (evacuationEndingManager != null)
            {
                evacuationEndingManager.TriggerEvacuationEnding(currentDay, buildingNames.Length, totalZombiesKilled);
            }

            return true;
        }

        currentBuildingIndex++;
        daysSurvivedInBuilding = 0;
        zombiesKilledInBuilding = 0;
        canAdvance = false;

        UpdateHUD();
        OnZombieKillProgressChanged?.Invoke(zombiesKilledInBuilding, CurrentRequiredKills);

        OnBuildingAdvanced?.Invoke(currentBuildingIndex, CurrentBuildingName);

        Debug.Log(
            "Entering " +
            CurrentStageLabel
        );

        return true;
    }

    /// <summary>
    /// Memajukan progres sebanyak satu hari penuh (berguna untuk pengujian maupun skip waktu).
    /// </summary>
    public void ForceCompleteDay()
    {
        if (gameCompleted || timeLimitFailed || (gameOverManager != null && gameOverManager.IsGameOver()))
            return;

        CompleteOneDay();
        UpdateHUD();
    }
}
