
using UnityEngine;
using UnityEngine.AI;

public class DoorInteraction : MonoBehaviour
{
    [Header("Door Settings")]
    public float openAngle = 90f;
    public float openSpeed = 3f;

    [Header("Zombie Blocker")]
    public bool blockZombiesAtDoorway = true;
    public float zombieBlockerPadding = 0.5f;

    [Header("Door Audio")]
    public AudioSource doorAudioSource;
    public AudioClip doorOpenClip;
    public AudioClip doorCloseClip;
    [Range(0f, 1f)] public float doorVolume = 0.85f;

    private Quaternion closedRotation;
    private Quaternion openRotation;

    private bool isOpen = false;
    private GameObject zombieBlockerObject;
    private Collider[] doorColliders;
    private CharacterController playerController;

    public bool IsOpen => isOpen;

    void Start()
    {
        closedRotation = transform.localRotation;

        openRotation = closedRotation *
            Quaternion.Euler(0f, openAngle, 0f);

        if (GetComponentInChildren<Collider>() == null)
        {
            gameObject.AddComponent<BoxCollider>();
        }

        doorColliders = GetComponentsInChildren<Collider>(true);
        PlayerMovement playerMovement = FindAnyObjectByType<PlayerMovement>();
        if (playerMovement != null)
        {
            playerController = playerMovement.GetComponent<CharacterController>();
        }

        if (blockZombiesAtDoorway)
        {
            CreateStationaryZombieBlocker();
        }

        if (doorAudioSource == null)
        {
            doorAudioSource = GetComponent<AudioSource>();
            if (doorAudioSource == null)
                doorAudioSource = gameObject.AddComponent<AudioSource>();
        }

        doorAudioSource.playOnAwake = false;
        doorAudioSource.loop = false;
        doorAudioSource.spatialBlend = 1f;
        doorAudioSource.minDistance = 1.5f;
        doorAudioSource.maxDistance = 15f;
        doorAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;
    }

    void Update()
    {
        Quaternion targetRotation = isOpen
            ? openRotation
            : closedRotation;

        transform.localRotation = Quaternion.Slerp(
            transform.localRotation,
            targetRotation,
            Time.deltaTime * openSpeed
        );
    }

    public void ToggleDoor()
    {
        isOpen = !isOpen;
        UpdatePlayerPassThrough();
        PlayDoorSound(isOpen);

        if (isOpen)
        {
            LogUnexpectedDoorwayBlockers();
        }
    }

    private void LogUnexpectedDoorwayBlockers()
    {
        if (!TryGetDoorBounds(out Bounds b))
            return;

        Collider[] hits = Physics.OverlapBox(b.center, b.extents * 0.8f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        foreach (Collider hit in hits)
        {
            if (hit == null || hit.transform.IsChildOf(transform))
                continue;
            if (playerController != null && hit.transform.root == playerController.transform.root)
                continue;

            Debug.LogWarning($"[DoorInteraction] '{gameObject.name}' terbuka, namun ada collider lain di ambang pintu: '{hit.gameObject.name}' (root: '{hit.transform.root.name}')");
        }
    }

    private void UpdatePlayerPassThrough()
    {
        if (playerController == null)
        {
            PlayerMovement playerMovement = FindAnyObjectByType<PlayerMovement>();
            if (playerMovement != null)
                playerController = playerMovement.GetComponent<CharacterController>();
        }

        if (playerController == null || doorColliders == null)
            return;

        for (int i = 0; i < doorColliders.Length; i++)
        {
            Collider col = doorColliders[i];
            if (col != null && !col.isTrigger)
            {
                Physics.IgnoreCollision(playerController, col, isOpen);
            }
        }
    }

    private void PlayDoorSound(bool opening)
    {
        if (doorAudioSource == null)
            return;

        AudioClip clip = opening
            ? (doorOpenClip != null ? doorOpenClip : (GameAudioManager.Instance != null ? GameAudioManager.Instance.doorOpenClip : null))
            : (doorCloseClip != null ? doorCloseClip : (GameAudioManager.Instance != null ? GameAudioManager.Instance.doorCloseClip : null));

        if (clip == null)
            return;

        doorAudioSource.Stop();
        doorAudioSource.clip = clip;
        doorAudioSource.volume = doorVolume;
        doorAudioSource.pitch = Random.Range(0.95f, 1.05f);
        doorAudioSource.Play();
    }

    void OnDestroy()
    {
        if (zombieBlockerObject != null)
        {
            Destroy(zombieBlockerObject);
        }
    }

    private void CreateStationaryZombieBlocker()
    {
        if (!TryGetDoorBounds(out Bounds doorBounds))
            return;

        GameObject root = GameObject.Find("Runtime_DoorZombieBlockers");
        if (root == null)
        {
            root = new GameObject("Runtime_DoorZombieBlockers");
            root.transform.position = Vector3.zero;
            root.transform.rotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;
        }

        zombieBlockerObject = new GameObject(gameObject.name + "_ZombieBlocker");
        zombieBlockerObject.transform.SetParent(root.transform, false);
        zombieBlockerObject.transform.position = doorBounds.center;
        zombieBlockerObject.transform.rotation = Quaternion.identity;
        zombieBlockerObject.transform.localScale = Vector3.one;

        NavMeshObstacle obstacle = zombieBlockerObject.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = Vector3.zero;
        obstacle.size = new Vector3(
            doorBounds.size.x + zombieBlockerPadding,
            Mathf.Max(doorBounds.size.y, 2.5f),
            doorBounds.size.z + zombieBlockerPadding
        );
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;
    }

    private bool TryGetDoorBounds(out Bounds combinedBounds)
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            combinedBounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                combinedBounds.Encapsulate(renderers[i].bounds);
            }
            return true;
        }

        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        if (colliders.Length > 0)
        {
            combinedBounds = colliders[0].bounds;
            for (int i = 1; i < colliders.Length; i++)
            {
                combinedBounds.Encapsulate(colliders[i].bounds);
            }
            return true;
        }

        combinedBounds = new Bounds(transform.position, Vector3.one);
        return false;
    }
}

