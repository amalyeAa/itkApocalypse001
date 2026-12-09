using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class BuildingTransition : MonoBehaviour
{
    [Header("References")]
    public SurvivalCycleManager survivalManager;
    public Transform playerTransform;

    [Header("Transition Settings")]
    public int buildingIndexToComplete = 0;
    public Transform nextBuildingSpawnPoint;
    public bool isFinalEvacuation = false;
    public string transitionMessage = "Berpindah ke gedung berikutnya...";
    public float transitionDuration = 1.2f;

    [Header("Transition UI")]
    public CanvasGroup transitionFadeCanvas;
    public TMP_Text transitionBannerText;

    [Header("Exit Blocker")]
    public GameObject exitBlocker;
    public GameObject[] extraExitBlockers;

    [Header("Interaction")]
    public bool requireInteractionKey = false;
    public KeyCode interactionKey = KeyCode.E;
    public GameObject interactionText;

    private bool playerInside = false;
    private bool transitionUnlocked = false;
    private bool isTransitioning = false;
    private bool isShowingText = false;
    private readonly List<GameObject> resolvedExtraBlockers = new List<GameObject>();

    void Start()
    {
        if (interactionText != null)
            interactionText.SetActive(false);

        if (exitBlocker != null)
            exitBlocker.SetActive(true);

        resolvedExtraBlockers.Clear();
        if (extraExitBlockers != null)
        {
            foreach (GameObject blocker in extraExitBlockers)
            {
                if (blocker != null && !resolvedExtraBlockers.Contains(blocker))
                    resolvedExtraBlockers.Add(blocker);
            }
        }

        // Otomatis deteksi ExitBlocker sekunder bernama ExitBlocker_X_1 dst. tanpa mengubah scene
        if (exitBlocker != null && exitBlocker.transform.parent != null)
        {
            string prefix = exitBlocker.name + "_";
            Transform parent = exitBlocker.transform.parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                GameObject sibling = parent.GetChild(i).gameObject;
                if (sibling != exitBlocker &&
                    sibling.name.StartsWith(prefix, System.StringComparison.Ordinal) &&
                    !resolvedExtraBlockers.Contains(sibling))
                {
                    resolvedExtraBlockers.Add(sibling);
                }
            }
        }

        foreach (GameObject blocker in resolvedExtraBlockers)
        {
            if (blocker != null)
                blocker.SetActive(true);
        }

        if (transitionFadeCanvas != null)
        {
            transitionFadeCanvas.alpha = 0f;
            transitionFadeCanvas.gameObject.SetActive(false);
        }

        if (playerTransform == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                playerTransform = playerObj.transform;
            }
            else
            {
                PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
                if (pm != null)
                    playerTransform = pm.transform;
            }
        }
    }

    void Update()
    {
        if (Time.timeScale == 0f || survivalManager == null || isTransitioning)
            return;

        // Buka jalan keluar setelah syarat stage terpenuhi.
        if (!transitionUnlocked &&
            survivalManager.CurrentBuildingIndex == buildingIndexToComplete &&
            survivalManager.CanAdvance)
        {
            transitionUnlocked = true;

            if (exitBlocker != null)
                exitBlocker.SetActive(false);

            foreach (GameObject blocker in resolvedExtraBlockers)
            {
                if (blocker != null)
                    blocker.SetActive(false);
            }

            Debug.Log($"[BuildingTransition] Jalan keluar Gedung index {buildingIndexToComplete} terbuka!");
        }

        bool canTriggerHere =
            playerInside &&
            transitionUnlocked &&
            survivalManager.CurrentBuildingIndex == buildingIndexToComplete;

        bool shouldShowText = canTriggerHere && requireInteractionKey;

        if (shouldShowText != isShowingText)
        {
            isShowingText = shouldShowText;
            if (interactionText != null)
                interactionText.SetActive(isShowingText);
        }

        if (canTriggerHere && (!requireInteractionKey || Input.GetKeyDown(interactionKey)))
        {
            StartCoroutine(ExecuteTransition());
        }
    }

    private IEnumerator ExecuteTransition()
    {
        isTransitioning = true;
        playerInside = false;
        isShowingText = false;

        if (interactionText != null)
            interactionText.SetActive(false);

        PlayerMovement playerMovement = playerTransform != null
            ? playerTransform.GetComponent<PlayerMovement>()
            : null;

        if (playerMovement != null)
            playerMovement.enabled = false;

        if (isFinalEvacuation)
        {
            bool finalAdvanced = survivalManager.AdvanceToNextBuilding();
            if (!finalAdvanced && playerMovement != null)
                playerMovement.enabled = true;
            isTransitioning = false;
            yield break;
        }

        if (transitionFadeCanvas != null)
        {
            transitionFadeCanvas.gameObject.SetActive(true);
            if (transitionBannerText != null)
            {
                string displayMessage = transitionMessage;
                if (string.IsNullOrEmpty(displayMessage) || displayMessage == "Berpindah ke gedung berikutnya...")
                {
                    int nextStage = survivalManager.CurrentStageNumber + 1;
                    int nextIndex = survivalManager.CurrentBuildingIndex + 1;
                    string nextBuilding = (survivalManager.buildingNames != null &&
                                           nextIndex >= 0 &&
                                           nextIndex < survivalManager.buildingNames.Length)
                        ? survivalManager.buildingNames[nextIndex]
                        : "Gedung Berikutnya";
                    displayMessage = $"Memasuki Stage {nextStage} - {nextBuilding}...";
                }

                transitionBannerText.text = displayMessage;
            }

            yield return FadeCanvas(0f, 1f, transitionDuration * 0.4f);
        }

        bool advanced = survivalManager.AdvanceToNextBuilding();

        if (advanced)
        {
            TeleportPlayerToNextBuilding();
            Debug.Log("Berhasil melanjutkan ke gedung berikutnya!");
        }

        if (transitionFadeCanvas != null)
        {
            yield return new WaitForSecondsRealtime(transitionDuration * 0.3f);
            yield return FadeCanvas(1f, 0f, transitionDuration * 0.4f);
            transitionFadeCanvas.gameObject.SetActive(false);
        }

        if (playerMovement != null)
            playerMovement.enabled = true;

        isTransitioning = false;
    }

    private void TeleportPlayerToNextBuilding()
    {
        if (nextBuildingSpawnPoint == null || playerTransform == null)
            return;

        CharacterController controller = playerTransform.GetComponent<CharacterController>();
        if (controller != null)
            controller.enabled = false;

        playerTransform.SetPositionAndRotation(
            nextBuildingSpawnPoint.position,
            nextBuildingSpawnPoint.rotation
        );

        if (controller != null)
            controller.enabled = true;

        FallDamage fallDamage = playerTransform.GetComponent<FallDamage>();
        if (fallDamage != null)
            fallDamage.ResetFallState();
    }

    private IEnumerator FadeCanvas(float from, float to, float duration)
    {
        if (transitionFadeCanvas == null || duration <= 0f)
        {
            if (transitionFadeCanvas != null)
                transitionFadeCanvas.alpha = to;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            transitionFadeCanvas.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        transitionFadeCanvas.alpha = to;
    }

    private bool IsPlayer(Collider other)
    {
        if (other.CompareTag("Player") || other.transform.root.CompareTag("Player"))
            return true;

        if (playerTransform != null &&
            (other.transform == playerTransform || other.transform.IsChildOf(playerTransform)))
            return true;

        return other.GetComponentInParent<PlayerMovement>() != null;
    }

    void OnTriggerEnter(Collider other)
    {
        if (IsPlayer(other))
            playerInside = true;
    }

    void OnTriggerStay(Collider other)
    {
        if (IsPlayer(other))
            playerInside = true;
    }

    void OnTriggerExit(Collider other)
    {
        if (IsPlayer(other))
        {
            playerInside = false;

            if (isShowingText)
            {
                isShowingText = false;
                if (interactionText != null)
                    interactionText.SetActive(false);
            }
        }
    }
}