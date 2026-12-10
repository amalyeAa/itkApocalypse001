
using TMPro;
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
    private float antiZombieShieldRemaining = 0f;
    private float shieldBlockFlashTimer = 0f;

    private GameObject shieldHudCanvasObj;
    private GameObject shieldHudBadgeObj;
    private Image shieldHudBackground;
    private TMP_Text shieldHudText;

    public float CurrentHealth => health;
    public float CurrentHunger => hunger;
    public float CurrentStamina => stamina;
    public bool IsGameOver => isGameOver;
    public bool IsAntiZombieShieldActive => !isGameOver && antiZombieShieldRemaining > 0f;
    public float AntiZombieShieldRemaining => IsAntiZombieShieldActive ? antiZombieShieldRemaining : 0f;

    /// <summary>
    /// Dipanggil setiap kali HP player benar-benar berkurang akibat damage.
    /// Parameter: (actualDamage, normalizedDamageRatio terhadap maxHealth).
    /// </summary>
    public event System.Action<float, float> OnDamageTaken;

    /// <summary>
    /// Dipanggil saat player di-revive sehingga efek visual damage bisa dibersihkan.
    /// </summary>
    public event System.Action OnPlayerRevived;

    /// <summary>
    /// Dipanggil saat durasi Shield Anti-Zombie berubah.
    /// </summary>
    public event System.Action<float> OnAntiZombieShieldChanged;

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
        HandleAntiZombieShield();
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

    /// <summary>
    /// Mengaktifkan atau menambah durasi Shield Anti-Zombie sementara (maksimal 120 detik).
    /// </summary>
    public void ActivateAntiZombieShield(float durationSeconds)
    {
        if (isGameOver || durationSeconds <= 0f)
            return;

        antiZombieShieldRemaining = Mathf.Min(120f, Mathf.Max(0f, antiZombieShieldRemaining) + durationSeconds);
        shieldBlockFlashTimer = 0f;
        EnsureShieldHudBadge();
        UpdateShieldHudBadge();
        OnAntiZombieShieldChanged?.Invoke(antiZombieShieldRemaining);
    }

    /// <summary>
    /// Memeriksa dan menahan serangan zombie jika Shield Anti-Zombie sedang aktif.
    /// </summary>
    public bool TryBlockZombieAttack()
    {
        if (!IsAntiZombieShieldActive)
            return false;

        shieldBlockFlashTimer = 0.28f;
        UpdateShieldHudBadge();
        return true;
    }

    private void HandleAntiZombieShield()
    {
        if (antiZombieShieldRemaining <= 0f)
        {
            if (shieldHudBadgeObj != null && shieldHudBadgeObj.activeSelf)
            {
                shieldHudBadgeObj.SetActive(false);
            }
            return;
        }

        antiZombieShieldRemaining = Mathf.Max(0f, antiZombieShieldRemaining - Time.deltaTime);
        if (shieldBlockFlashTimer > 0f)
        {
            shieldBlockFlashTimer = Mathf.Max(0f, shieldBlockFlashTimer - Time.deltaTime);
        }

        UpdateShieldHudBadge();
        OnAntiZombieShieldChanged?.Invoke(antiZombieShieldRemaining);
    }

    private void ResetAntiZombieShield()
    {
        antiZombieShieldRemaining = 0f;
        shieldBlockFlashTimer = 0f;
        UpdateShieldHudBadge();
        OnAntiZombieShieldChanged?.Invoke(0f);
    }

    private void EnsureShieldHudBadge()
    {
        if (shieldHudBadgeObj != null)
            return;

        shieldHudCanvasObj = new GameObject("AntiZombieShieldHudCanvas", typeof(Canvas), typeof(CanvasScaler));
        shieldHudCanvasObj.transform.SetParent(transform, false);

        Canvas canvas = shieldHudCanvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;

        CanvasScaler scaler = shieldHudCanvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        shieldHudBadgeObj = new GameObject("ShieldAntiZombieBadge", typeof(RectTransform), typeof(Image));
        shieldHudBadgeObj.transform.SetParent(shieldHudCanvasObj.transform, false);

        RectTransform badgeRt = shieldHudBadgeObj.GetComponent<RectTransform>();
        badgeRt.anchorMin = new Vector2(0.5f, 1f);
        badgeRt.anchorMax = new Vector2(0.5f, 1f);
        badgeRt.pivot = new Vector2(0.5f, 1f);
        badgeRt.anchoredPosition = new Vector2(0f, -104f);
        badgeRt.sizeDelta = new Vector2(340f, 38f);

        shieldHudBackground = shieldHudBadgeObj.GetComponent<Image>();
        shieldHudBackground.color = new Color(0.08f, 0.34f, 0.52f, 0.90f);
        shieldHudBackground.raycastTarget = false;

        GameObject textObj = new GameObject("ShieldTimerText", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObj.transform.SetParent(shieldHudBadgeObj.transform, false);

        RectTransform textRt = textObj.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(10f, 2f);
        textRt.offsetMax = new Vector2(-10f, -2f);

        TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
        if (tmp.font == null)
        {
            TMP_Text existingTmp = FindAnyObjectByType<TMP_Text>();
            if (existingTmp != null && existingTmp.font != null)
            {
                tmp.font = existingTmp.font;
            }
        }
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 18f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = new Color(0.84f, 0.97f, 1f, 1f);
        tmp.raycastTarget = false;
        shieldHudText = tmp;

        shieldHudBadgeObj.SetActive(false);
    }

    private void UpdateShieldHudBadge()
    {
        if (shieldHudBadgeObj == null)
            return;

        bool active = IsAntiZombieShieldActive;
        if (shieldHudBadgeObj.activeSelf != active)
        {
            shieldHudBadgeObj.SetActive(active);
        }

        if (!active)
            return;

        int secondsLeft = Mathf.CeilToInt(antiZombieShieldRemaining);
        if (shieldHudText != null)
        {
            shieldHudText.text = shieldBlockFlashTimer > 0f
                ? $"SHIELD ANTI-ZOMBIE: {secondsLeft}s (TERLINDUNGI)"
                : $"SHIELD ANTI-ZOMBIE: {secondsLeft}s";
        }

        if (shieldHudBackground != null)
        {
            shieldHudBackground.color = shieldBlockFlashTimer > 0f
                ? new Color(0.16f, 0.58f, 0.80f, 0.96f)
                : new Color(0.08f, 0.34f, 0.52f, 0.90f);
        }
    }

    public void Revive(float healthRatio = 0.6f, float hungerRatio = 0.6f)
    {
        isGameOver = false;
        isStaminaExhausted = false;
        health = Mathf.Clamp(maxHealth * Mathf.Clamp01(healthRatio), 1f, maxHealth);
        hunger = Mathf.Clamp(maxHunger * Mathf.Clamp01(hungerRatio), 1f, maxHunger);
        stamina = maxStamina;
        ResetAntiZombieShield();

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
        ResetAntiZombieShield();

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
