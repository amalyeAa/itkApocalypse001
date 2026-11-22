
using UnityEngine;
using TMPro;

public class InteractionSystem : MonoBehaviour
{
    [Header("Interaction Settings")]
    public Camera playerCamera;
    public float interactionRange = 3f;
    public KeyCode interactionKey = KeyCode.E;

    [Header("UI")]
    public GameObject interactionText;

    private PickupItem currentItem;
    private DoorInteraction currentDoor;
    private TMP_Text interactionLabel;

    void Start()
    {
        if (interactionText != null)
        {
            interactionLabel =
                interactionText.GetComponentInChildren<TMP_Text>();
        }
    }

    void Update()
    {
        CheckForInteraction();

        if (Input.GetKeyDown(interactionKey))
        {
            if (currentDoor != null)
            {
                currentDoor.ToggleDoor();
            }
            else if (currentItem != null)
            {
                currentItem.PickUp();
            }
        }
    }

    void CheckForInteraction()
    {
        currentItem = null;
        currentDoor = null;

        Ray ray = new Ray(
            playerCamera.transform.position,
            playerCamera.transform.forward
        );

        if (Physics.Raycast(ray, out RaycastHit hit, interactionRange))
        {
            currentDoor =
                hit.collider.GetComponentInParent<DoorInteraction>();

            if (currentDoor == null)
            {
                currentItem =
                    hit.collider.GetComponentInParent<PickupItem>();
            }
        }

        bool canInteract =
            currentDoor != null || currentItem != null;

        if (interactionText != null)
            interactionText.SetActive(canInteract);

        if (interactionLabel != null)
        {
            if (currentDoor != null)
                interactionLabel.text = "Press E to Open / Close Door";
            else if (currentItem != null)
                interactionLabel.text = "Press E to Pick Up";
        }
    }
}
