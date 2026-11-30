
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
    public GameObject completionPanel;
    public TMP_Text completionText;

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

    private int currentBuildingIndex = 0;
    private int currentDay = 1;
    private int daysSurvivedInBuilding = 0;

    private float currentHour;
    private float elapsedTime = 0f;

    private bool canAdvance = false;
    private bool gameCompleted = false;

    public int CurrentDay => currentDay;
    public int CurrentBuildingIndex => currentBuildingIndex;
    public bool CanAdvance => canAdvance;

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

        if (daysSurvivedInBuilding >=
            requiredDays[currentBuildingIndex])
        {
            canAdvance = true;

            ShowCompletionMessage();

            Debug.Log(
                buildingNames[currentBuildingIndex] +
                " berhasil dilewati!"
            );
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

        bool isDaytime = currentHour >= 6f &&
                         currentHour < 18f;

        if (phaseText != null)
        {
            phaseText.text = isDaytime
                ? "DAYTIME"
                : "NIGHTTIME";
        }

        if (survivalProgressText != null)
        {
            survivalProgressText.text =
                buildingNames[currentBuildingIndex] +
                " - Survived: " +
                daysSurvivedInBuilding +
                "/" +
                requiredDays[currentBuildingIndex] +
                " Days";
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
            completionText.text =
                buildingNames[currentBuildingIndex] +
                " SURVIVED!";
        }
    }

    public bool AdvanceToNextBuilding()
    {
        if (!canAdvance || gameCompleted)
            return false;

        if (completionPanel != null)
        {
            completionPanel.SetActive(false);
        }

        if (currentBuildingIndex >=
            buildingNames.Length - 1)
        {
            gameCompleted = true;

            Debug.Log("ALL BUILDINGS COMPLETED!");

            return true;
        }

        currentBuildingIndex++;
        daysSurvivedInBuilding = 0;
        canAdvance = false;

        UpdateHUD();

        Debug.Log(
            "Entering " +
            buildingNames[currentBuildingIndex]
        );

        return true;
    }
}
