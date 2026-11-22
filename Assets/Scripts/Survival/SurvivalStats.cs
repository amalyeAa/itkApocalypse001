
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

    [Header("Game Over")]
    public GameOverManager gameOverManager;

    private float health;
    private float hunger;
    private float stamina;

    public float CurrentStamina => stamina;

    private bool isGameOver = false;

    void Start()
    {
        health = maxHealth;
        hunger = maxHunger;
        stamina = maxStamina;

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

        if (wantsToRun && stamina > 0f)
        {
            stamina -= staminaDrainRate * Time.deltaTime;
            stamina = Mathf.Clamp(stamina, 0f, maxStamina);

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
        if (isGameOver) return;

        health = Mathf.Clamp(health + amount, 0f, maxHealth);
        UpdateUI();
    }

    public void RestoreHunger(float amount)
    {
        if (isGameOver) return;

        hunger = Mathf.Clamp(hunger + amount, 0f, maxHunger);
        UpdateUI();
    }

    public void TakeDamage(float amount)
    {
        if (isGameOver) return;

        health -= amount;
        health = Mathf.Clamp(health, 0f, maxHealth);

        UpdateUI();

        if (health <= 0f)
        {
            TriggerGameOver();
        }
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
