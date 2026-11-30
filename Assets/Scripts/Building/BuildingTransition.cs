using UnityEngine;

public class BuildingTransition : MonoBehaviour
{
    [Header("References")]
    public SurvivalCycleManager survivalManager;

    [Header("Transition Settings")]
    public int buildingIndexToComplete = 0;

    [Header("Exit Blocker")]
    public GameObject exitBlocker;

    [Header("Interaction")]
    public KeyCode interactionKey = KeyCode.E;
    public GameObject interactionText;

    private bool playerInside = false;
    private bool transitionUnlocked = false;

    void Start()
    {
        if (interactionText != null)
            interactionText.SetActive(false);

        if (exitBlocker != null)
            exitBlocker.SetActive(true);
    }

    void Update()
    {
        if (survivalManager == null)
            return;

        // Buka jalan keluar setelah syarat hari terpenuhi.
        if (!transitionUnlocked &&
            survivalManager.CurrentBuildingIndex == buildingIndexToComplete &&
            survivalManager.CanAdvance)
        {
            transitionUnlocked = true;

            if (exitBlocker != null)
                exitBlocker.SetActive(false);

            Debug.Log("Transition Gedung berhasil dibuka!");
        }

        bool showText = playerInside && transitionUnlocked;

        if (interactionText != null)
            interactionText.SetActive(showText);

        if (showText && Input.GetKeyDown(interactionKey))
        {
            bool advanced = survivalManager.AdvanceToNextBuilding();

            if (advanced)
            {
                interactionText.SetActive(false);
                Debug.Log("Berhasil melanjutkan ke gedung berikutnya!");
            }
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.transform.root.CompareTag("Player"))
            playerInside = true;
    }

    void OnTriggerStay(Collider other)
    {
        if (other.transform.root.CompareTag("Player"))
            playerInside = true;
    }

    void OnTriggerExit(Collider other)
    {
        if (other.transform.root.CompareTag("Player"))
        {
            playerInside = false;

            if (interactionText != null)
                interactionText.SetActive(false);
        }
    }
}