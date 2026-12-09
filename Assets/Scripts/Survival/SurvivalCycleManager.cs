
using System;
using UnityEngine;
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

    private int currentBuildingIndex = 0;
    private int currentDay = 1;
    private int daysSurvivedInBuilding = 0;
    private int zombiesKilledInBuilding = 0;
    private int totalZombiesKilled = 0;

    private float currentHour;
    private float elapsedTime = 0f;

    private bool canAdvance = false;
    private bool gameCompleted = false;

    public int CurrentDay => currentDay;
    public int CurrentBuildingIndex => currentBuildingIndex;
    public int CurrentStageNumber => currentBuildingIndex + 1;
    public int DaysSurvivedInBuilding => daysSurvivedInBuilding;
    public int ZombiesKilledInBuilding => zombiesKilledInBuilding;
    public int TotalZombiesKilled => totalZombiesKilled;
    public bool CanAdvance => canAdvance;
    public bool GameCompleted => gameCompleted;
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

        if (completionPanel != null)
        {
            completionPanel.SetActive(false);
        }

        UpdateHUD();
        UpdateLighting();
    }

    void Update()
    {
        if (gameCompleted)
            return;

        elapsedTime += Time.deltaTime;

        float dayProgress = elapsedTime / secondsPerDay;

        currentHour = (startingHour + dayProgress * 24f) % 24f;

        while (elapsedTime >= secondsPerDay)
        {
            elapsedTime -= secondsPerDay;
            CompleteOneDay();
        }

        UpdateHUD();
        UpdateLighting();
    }

    void CompleteOneDay()
    {
        currentDay++;
        daysSurvivedInBuilding++;

        Debug.Log("Day " + currentDay);

        EvaluateStageClearCondition();
    }

    public void RegisterZombieKill(int zombieStage = 0)
    {
        if (gameCompleted)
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

        bool targetMet = requireBothDaysAndKills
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
            dayText.text = "DAY " + currentDay;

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
            string baseProgress =
                "Stage " + CurrentStageNumber +
                " (" + CurrentBuildingName + ")" +
                " - Survived: " +
                daysSurvivedInBuilding +
                "/" +
                CurrentRequiredDays +
                " Days";

            survivalProgressText.text = zombieKillProgressText == null
                ? baseProgress + "\n" + killProgressLabel
                : baseProgress;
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

    void ShowCompletionMessage()
    {
        if (completionPanel != null)
        {
            completionPanel.SetActive(true);
        }

        if (completionText != null)
        {
            bool isFinalStage = buildingNames != null && currentBuildingIndex >= buildingNames.Length - 1;
            if (isFinalStage)
            {
                completionText.text =
                    $"SELAMAT! STAGE {CurrentStageNumber} ({CurrentBuildingName}) CLEAR!\n" +
                    $"Seluruh stage berhasil diselesaikan! ({zombiesKilledInBuilding}/{CurrentRequiredKills} Zombie Eliminated)\n" +
                    "Menuju akses evakuasi!";
            }
            else
            {
                string nextBuilding = (buildingNames != null && currentBuildingIndex + 1 < buildingNames.Length)
                    ? buildingNames[currentBuildingIndex + 1]
                    : "Gedung Berikutnya";

                completionText.text =
                    $"STAGE {CurrentStageNumber} ({CurrentBuildingName}) CLEAR! ({zombiesKilledInBuilding}/{CurrentRequiredKills} Zombie Eliminated)\n" +
                    $"Akses ke Stage {CurrentStageNumber + 1} ({nextBuilding}) sudah terbuka!";
            }
        }
    }

    public bool AdvanceToNextBuilding()
    {
        if (!canAdvance || !HasMetKillTarget || gameCompleted)
            return false;

        if (completionPanel != null)
        {
            completionPanel.SetActive(false);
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
        if (gameCompleted)
            return;

        CompleteOneDay();
        UpdateHUD();
    }
}
