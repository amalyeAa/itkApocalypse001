
using UnityEngine;
using UnityEngine.UI;

public class ZombieHealth : MonoBehaviour
{
    [Header("Zombie Health")]
    public float maxHealth = 100f;

    [Header("Health Bar")]
    public Slider healthBar;
    public Transform healthBarCanvas;
    public bool hideBarWhenFull = false;

    [Header("Death Settings")]
    public float destroyDelay = 2.5f;

    private float currentHealth;
    private bool isDead = false;

    public bool IsDead => isDead;

    private ProceduralZombieAnimator zombieAnimator;
    private ZombieAI zombieAI;
    private Camera playerCamera;
    private SurvivalCycleManager survivalCycleManager;

    void Start()
    {
        currentHealth = maxHealth;

        zombieAnimator =
            GetComponent<ProceduralZombieAnimator>();

        zombieAI = GetComponent<ZombieAI>();
        survivalCycleManager = FindAnyObjectByType<SurvivalCycleManager>();

        playerCamera = Camera.main;

        UpdateHealthBar();

        if (hideBarWhenFull && healthBarCanvas != null)
        {
            healthBarCanvas.gameObject.SetActive(false);
        }
    }

    void LateUpdate()
    {
        if (isDead) return;

        if (healthBarCanvas != null && playerCamera != null)
        {
            healthBarCanvas.forward =
                playerCamera.transform.forward;
        }
    }

    public void TakeDamage(float damage)
    {
        if (isDead || damage <= 0f) return;

        currentHealth -= damage;
        currentHealth = Mathf.Clamp(
            currentHealth,
            0f,
            maxHealth
        );

        UpdateHealthBar();

        Debug.Log("Zombie Health: " + currentHealth);

        if (currentHealth <= 0f)
        {
            Die();
        }
    }

    void UpdateHealthBar()
    {
        if (healthBar != null)
        {
            healthBar.maxValue = maxHealth;
            healthBar.value = currentHealth;
        }

        if (healthBarCanvas != null)
        {
            healthBarCanvas.gameObject.SetActive(
                !hideBarWhenFull || currentHealth < maxHealth
            );
        }
    }

    public void ApplyStageHealth(int stage)
    {
        switch (Mathf.Clamp(stage, 1, 3))
        {
            case 1:
                maxHealth = 100f;
                break;
            case 2:
                maxHealth = 125f;
                break;
            default:
                maxHealth = 150f;
                break;
        }

        currentHealth = maxHealth;
        UpdateHealthBar();
    }

    void Die()
    {
        if (isDead) return;

        isDead = true;

        Debug.Log("Zombie berhasil dikalahkan!");

        if (survivalCycleManager == null)
        {
            survivalCycleManager = FindAnyObjectByType<SurvivalCycleManager>();
        }

        if (survivalCycleManager != null)
        {
            int stage = zombieAI != null ? zombieAI.stageLevel : 0;
            survivalCycleManager.RegisterZombieKill(stage);
        }

        if (healthBarCanvas != null)
        {
            healthBarCanvas.gameObject.SetActive(false);
        }

        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            col.enabled = false;
        }

        if (zombieAI != null)
        {
            zombieAI.StopZombie();
        }

        if (zombieAnimator != null)
        {
            zombieAnimator.PlayDeath();
        }

        Destroy(gameObject, destroyDelay);
    }
}
