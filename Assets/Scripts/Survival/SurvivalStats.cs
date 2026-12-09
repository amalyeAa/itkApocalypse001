
using UnityEngine;
using UnityEngine.UI;

public class SurvivalStats : MonoBehaviour
{
    [Header("Survival Bars")]
    public Slider healthBar;
    public Slider hungerBar;
    public Slider staminaBar;

    [Header("Initial Stats")]
    public float maxHealth = 100f;
    public float maxHunger = 100f;
    public float maxStamina = 100f;

    [Header("Hunger Settings")]
    public float hungerDecreaseRate = 0.15f;

    [Header("Stamina Settings")]
    public float staminaDrainRate = 25f;
    public float staminaRegenRate = 18f;
    public float staminaExhaustRecoveryThreshold = 15f;

    [Header("Game Over")]
    public GameOverManager gameOverManager;

    private float health;
    private float hunger;
    private float stamina;

    public float CurrentHealth => health;
    public float CurrentHunger => hunger;
    public float CurrentStamina => stamina;
    public bool IsGameOver => isGameOver;

    /// <summary>
    /// Dipanggil setiap kali HP player benar-benar berkurang akibat damage.
    /// Parameter: (actualDamage, normalizedDamageRatio terhadap maxHealth).
    /// </summary>
    public event System.Action<float, float> OnDamageTaken;

    /// <summary>
    /// Dipanggil saat player di-revive sehingga efek visual damage bisa dibersihkan.
    /// </summary>
    public event System.Action OnPlayerRevived;

    private bool isGameOver = false;
    private bool isStaminaExhausted = false;

    void Awake()
    {
        if (GetComponent<PlayerDamageFeedback>() == null)
        {
            gameObject.AddComponent<PlayerDamageFeedback>();
        }
    }

    void Start()
    {
        health = maxHealth;
        hunger = maxHunger;
        stamina = maxStamina;
        isStaminaExhausted = false;

        UpdateUI();
    }

    void Update()
    {
        if (isGameOver) return;

        HandleHunger();
        UpdateUI();

        if (hunger <= 0f)
        {
            TriggerGameOver();
        }

        if (health <= 0f)
        {
            TriggerGameOver();
        }
    }

    void HandleHunger()
    {
        hunger -= hungerDecreaseRate * Time.deltaTime;
        hunger = Mathf.Clamp(hunger, 0f, maxHunger);
    }

    public bool UpdateStamina(bool wantsToRun)
    {
        if (isGameOver) return false;

        if (isStaminaExhausted && stamina >= Mathf.Min(staminaExhaustRecoveryThreshold, maxStamina))
        {
            isStaminaExhausted = false;
        }

        if (wantsToRun && !isStaminaExhausted && stamina > 0f)
        {
            stamina -= staminaDrainRate * Time.deltaTime;
            stamina = Mathf.Clamp(stamina, 0f, maxStamina);

            if (stamina <= 0f)
            {
                isStaminaExhausted = true;
            }

            UpdateUI();

            return stamina > 0f;
        }

        stamina += staminaRegenRate * Time.deltaTime;
        stamina = Mathf.Clamp(stamina, 0f, maxStamina);

        UpdateUI();

        return false;
    }

    void UpdateUI()
    {
        if (healthBar != null)
            healthBar.value = health;

        if (hungerBar != null)
            hungerBar.value = hunger;

        if (staminaBar != null)
            staminaBar.value = stamina;
    }

    public void RestoreHealth(float amount)
    {
        if (isGameOver || amount <= 0f) return;

        health = Mathf.Clamp(health + amount, 0f, maxHealth);
        UpdateUI();
    }

    public void RestoreHunger(float amount)
    {
        if (isGameOver || amount <= 0f) return;

        hunger = Mathf.Clamp(hunger + amount, 0f, maxHunger);
        UpdateUI();
    }

    public void TakeDamage(float amount)
    {
        if (isGameOver || amount <= 0f) return;

        float previousHealth = health;
        health -= amount;
        health = Mathf.Clamp(health, 0f, maxHealth);

        float actualDamage = previousHealth - health;
        UpdateUI();

        if (actualDamage > 0f)
        {
            float normalizedDamage = maxHealth > 0f ? Mathf.Clamp01(actualDamage / maxHealth) : 0f;
            OnDamageTaken?.Invoke(actualDamage, normalizedDamage);
        }

        if (health <= 0f)
        {
            TriggerGameOver();
        }
    }

    public void Revive(float healthRatio = 0.6f, float hungerRatio = 0.6f)
    {
        isGameOver = false;
        isStaminaExhausted = false;
        health = Mathf.Clamp(maxHealth * Mathf.Clamp01(healthRatio), 1f, maxHealth);
        hunger = Mathf.Clamp(maxHunger * Mathf.Clamp01(hungerRatio), 1f, maxHunger);
        stamina = maxStamina;

        if (gameOverManager != null)
        {
            gameOverManager.ResetGameOver();
        }

        UpdateUI();
        OnPlayerRevived?.Invoke();
    }

    void TriggerGameOver()
    {
        if (isGameOver) return;

        isGameOver = true;

        if (gameOverManager != null)
        {
            gameOverManager.TriggerGameOver();
        }
        else
        {
            Debug.LogError("GameOverManager belum dihubungkan!");
        }
    }
}
