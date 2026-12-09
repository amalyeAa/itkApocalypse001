
using UnityEngine;
using UnityEngine.EventSystems;
using System.Collections;

public class PlayerAttack : MonoBehaviour
{
    [Header("References")]
    public Camera playerCamera;
    public InventoryManager inventoryManager;

    [Header("Attack Range")]
    public float fistAttackRange = 1.5f;
    public float woodAttackRange = 2.5f;

    [Header("Attack Damage")]
    public float fistDamage = 10f;
    public float woodDamage = 25f;

    [Header("Attack Settings")]
    public float attackCooldown = 0.8f;

    [Header("Wood Swing Animation")]
    public float swingDuration = 0.45f;

    public Vector3 swingRotation =
        new Vector3(-70f, 0f, 0f);

    public Vector3 swingPositionOffset =
        new Vector3(0f, -0.08f, 0.15f);

    [Range(0f, 1f)]
    public float impactPoint = 0.55f;

    [Header("Audio")]
    public AudioSource weaponAudioSource;
    public AudioClip woodSwingClip;
    [Range(0f, 1f)] public float woodSwingVolume = 0.85f;

    private float nextAttackTime;
    private bool isAttacking;
    private SurvivalStats survivalStats;

    void Start()
    {
        if (inventoryManager == null)
        {
            inventoryManager =
                FindAnyObjectByType<InventoryManager>();
        }

        survivalStats = GetComponent<SurvivalStats>();

        if (weaponAudioSource == null)
        {
            weaponAudioSource = gameObject.AddComponent<AudioSource>();
            weaponAudioSource.playOnAwake = false;
            weaponAudioSource.loop = false;
            weaponAudioSource.spatialBlend = 0f;
        }
    }

    void Update()
    {
        if (Time.timeScale == 0f)
            return;

        if (survivalStats != null && survivalStats.IsGameOver)
            return;

        if (Cursor.visible && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        if (Input.GetMouseButtonDown(0))
        {
            Attack();
        }
    }

    void Attack()
    {
        if (playerCamera == null ||
            inventoryManager == null)
            return;

        if (isAttacking || Time.time < nextAttackTime)
            return;

        nextAttackTime = Time.time + attackCooldown;

        if (inventoryManager.IsWoodEquipped &&
            inventoryManager.HasWood)
        {
            StartCoroutine(SwingWood());
        }
        else
        {
            PerformAttack(
                fistAttackRange,
                fistDamage
            );
        }
    }

    IEnumerator SwingWood()
    {
        GameObject woodObject =
            inventoryManager.woodHeldObject;

        if (woodObject == null)
            yield break;

        isAttacking = true;

        PlayWoodSwingSound();

        Transform woodTransform = woodObject.transform;

        Quaternion startRotation =
            woodTransform.localRotation;

        Vector3 startPosition =
            woodTransform.localPosition;

        Quaternion hitRotation =
            startRotation *
            Quaternion.Euler(swingRotation);

        Vector3 hitPosition =
            startPosition + swingPositionOffset;

        float halfDuration = swingDuration / 2f;
        float elapsed = 0f;

        bool hasHit = false;
        bool hitLivingZombie = false;

        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;

            float progress =
                Mathf.Clamp01(elapsed / halfDuration);

            woodTransform.localRotation =
                Quaternion.Slerp(
                    startRotation,
                    hitRotation,
                    progress
                );

            woodTransform.localPosition =
                Vector3.Lerp(
                    startPosition,
                    hitPosition,
                    progress
                );

            if (!hasHit && progress >= impactPoint)
            {
                hitLivingZombie = PerformAttack(
                    woodAttackRange,
                    woodDamage
                );

                hasHit = true;
            }

            yield return null;
        }

        elapsed = 0f;

        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;

            float progress =
                Mathf.Clamp01(elapsed / halfDuration);

            woodTransform.localRotation =
                Quaternion.Slerp(
                    hitRotation,
                    startRotation,
                    progress
                );

            woodTransform.localPosition =
                Vector3.Lerp(
                    hitPosition,
                    startPosition,
                    progress
                );

            yield return null;
        }

        woodTransform.localRotation = startRotation;
        woodTransform.localPosition = startPosition;

        // Durability berkurang hanya jika ayunan Wood mengenai zombie (tahan exploit unequip mid-swing).
        if (hitLivingZombie)
        {
            inventoryManager.UseWoodDurability(allowWhenUnequipped: true);
        }

        isAttacking = false;
    }

    void PlayWoodSwingSound()
    {
        if (weaponAudioSource == null)
            return;

        AudioClip clip = woodSwingClip != null
            ? woodSwingClip
            : (GameAudioManager.Instance != null ? GameAudioManager.Instance.woodSwingClip : null);

        if (clip != null)
        {
            weaponAudioSource.pitch = Random.Range(0.95f, 1.05f);
            weaponAudioSource.PlayOneShot(clip, woodSwingVolume);
        }
    }

    bool PerformAttack(float range, float damage)
    {
        Ray ray = new Ray(
            playerCamera.transform.position,
            playerCamera.transform.forward
        );

        Debug.DrawRay(
            ray.origin,
            ray.direction * range,
            Color.red,
            1f
        );

        if (Physics.Raycast(
            ray,
            out RaycastHit hit,
            range,
            ~0,
            QueryTriggerInteraction.Ignore))
        {
            Debug.Log(
                "Serangan mengenai: " +
                hit.collider.name
            );

            ZombieHealth zombie =
                hit.collider.GetComponentInParent<ZombieHealth>();

            if (zombie != null && !zombie.IsDead)
            {
                zombie.TakeDamage(damage);

                Debug.Log(
                    "Zombie terkena damage: " + damage
                );
                return true;
            }
        }
        else
        {
            Debug.Log("Serangan tidak mengenai apa pun.");
        }

        return false;
    }
}
