
using System;
using UnityEngine;
using TMPro;

public class InteractionSystem : MonoBehaviour
{
    [Header("Interaction Settings")]
    public Camera playerCamera;
    public float interactionRange = 4f;
    public KeyCode interactionKey = KeyCode.E;

    [Header("Forgiving Detection")]
    public float minDoorRange = 3.8f;
    public float sphereCastRadius = 0.28f;
    public float proximityDoorRadius = 2.5f;
    public LayerMask interactionLayerMask = ~0;

    [Header("UI")]
    public GameObject interactionText;

    private PickupItem currentItem;
    private DoorInteraction currentDoor;
    private TMP_Text interactionLabel;

    void Start()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }

        if (interactionText != null)
        {
            interactionLabel =
                interactionText.GetComponentInChildren<TMP_Text>();
        }
    }

    void Update()
    {
        if (Time.timeScale == 0f || playerCamera == null)
        {
            if (interactionText != null && interactionText.activeSelf)
                interactionText.SetActive(false);
            return;
        }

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

        float effectiveRange = Mathf.Max(interactionRange, minDoorRange);
        Ray ray = new Ray(
            playerCamera.transform.position,
            playerCamera.transform.forward
        );

        // 1. Direct raycast (ignore triggers so BuildingTransition zones never block doors/items)
        if (Physics.Raycast(ray, out RaycastHit directHit, effectiveRange, interactionLayerMask, QueryTriggerInteraction.Ignore))
        {
            TryExtractInteractable(directHit.collider, out currentDoor, out currentItem);
        }

        // 2. Forgiving SphereCastAll fallback if player aim is slightly off thin doors or small items
        if (currentDoor == null && currentItem == null)
        {
            RaycastHit[] hits = Physics.SphereCastAll(
                ray,
                sphereCastRadius,
                effectiveRange,
                interactionLayerMask,
                QueryTriggerInteraction.Ignore
            );

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (TryExtractInteractable(hit.collider, out currentDoor, out currentItem))
                {
                    break;
                }
            }
        }

        // 3. Close-range door proximity fallback in front of the player
        if (currentDoor == null && currentItem == null)
        {
            currentDoor = FindNearbyDoorInFront();
        }

        bool canInteract =
            currentDoor != null || currentItem != null;

        if (interactionText != null)
            interactionText.SetActive(canInteract);

        if (interactionLabel != null)
        {
            if (currentDoor != null)
            {
                interactionLabel.text = currentDoor.IsOpen
                    ? "Press E to Close Door"
                    : "Press E to Open Door";
            }
            else if (currentItem != null)
            {
                interactionLabel.text = !string.IsNullOrEmpty(currentItem.itemName)
                    ? "Press E to Pick Up " + currentItem.itemName
                    : "Press E to Pick Up";
            }
        }
    }

    private bool TryExtractInteractable(Collider col, out DoorInteraction door, out PickupItem item)
    {
        door = null;
        item = null;

        if (col == null || col.transform.root == transform.root)
            return false;

        door = col.GetComponentInParent<DoorInteraction>();
        if (door == null)
            door = col.GetComponentInChildren<DoorInteraction>();

        if (door != null)
            return true;

        item = col.GetComponentInParent<PickupItem>();
        if (item == null)
            item = col.GetComponentInChildren<PickupItem>();

        return item != null;
    }

    private DoorInteraction FindNearbyDoorInFront()
    {
        Vector3 checkCenter = playerCamera.transform.position + playerCamera.transform.forward * 1.1f;
        Collider[] nearby = Physics.OverlapSphere(
            checkCenter,
            1.35f,
            interactionLayerMask,
            QueryTriggerInteraction.Ignore
        );

        DoorInteraction closestDoor = null;
        float closestDistSqr = proximityDoorRadius * proximityDoorRadius;

        foreach (Collider col in nearby)
        {
            if (col == null || col.transform.root == transform.root)
                continue;

            DoorInteraction door = col.GetComponentInParent<DoorInteraction>();
            if (door == null)
                door = col.GetComponentInChildren<DoorInteraction>();

            if (door == null)
                continue;

            Vector3 closestPoint = col.bounds.ClosestPoint(playerCamera.transform.position);
            Vector3 toDoor = closestPoint - playerCamera.transform.position;
            float distSqr = toDoor.sqrMagnitude;

            if (distSqr > closestDistSqr)
                continue;

            if (distSqr > 0.001f && Vector3.Dot(playerCamera.transform.forward, toDoor.normalized) <= 0.25f)
                continue;

            if (Physics.Linecast(
                playerCamera.transform.position,
                closestPoint,
                out RaycastHit blockHit,
                interactionLayerMask,
                QueryTriggerInteraction.Ignore))
            {
                if (blockHit.collider != null &&
                    blockHit.collider != col &&
                    !blockHit.collider.transform.IsChildOf(door.transform) &&
                    blockHit.collider.transform.root != transform.root)
                {
                    continue;
                }
            }

            closestDistSqr = distSqr;
            closestDoor = door;
        }

        return closestDoor;
    }
}
