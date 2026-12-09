using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Menampilkan umpan balik visual saat player menerima damage:
/// - Red Damage Vignette di tepi layar yang memudar perlahan
/// - Red Screen Flash singkat saat serangan mengenai player
/// - Camera Shake ringan yang responsif tanpa mengganggu pandangan atau UI
/// Terintegrasi langsung dengan SurvivalStats.OnDamageTaken.
/// </summary>
[DisallowMultipleComponent]
public class PlayerDamageFeedback : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private SurvivalStats survivalStats;
    [SerializeField] private Transform playerCamera;

    [Header("Visual Colors (Red Theme - No Blue)")]
    [SerializeField] private Color vignetteColor = new Color(0.76f, 0.05f, 0.05f, 1f);
    [SerializeField] private Color flashColor = new Color(0.86f, 0.08f, 0.08f, 1f);

    [Header("Vignette Settings")]
    [Range(0f, 1f)] [SerializeField] private float minVignetteAlpha = 0.38f;
    [Range(0f, 1f)] [SerializeField] private float maxVignetteAlpha = 0.78f;
    [SerializeField] private float vignetteFadeSpeed = 1.15f;

    [Header("Screen Flash Settings")]
    [Range(0f, 0.6f)] [SerializeField] private float minFlashAlpha = 0.14f;
    [Range(0f, 0.6f)] [SerializeField] private float maxFlashAlpha = 0.30f;
    [SerializeField] private float flashFadeSpeed = 2.6f;

    [Header("Camera Shake Settings")]
    [SerializeField] private float minShakeAmplitude = 0.025f;
    [SerializeField] private float maxShakeAmplitude = 0.065f;
    [SerializeField] private float shakeDuration = 0.20f;
    [SerializeField] private float shakeFrequency = 28f;

    [Header("Damage Scaling")]
    [Tooltip("Rasio damage terhadap maxHealth yang menghasilkan intensitas maksimum.")]
    [SerializeField] private float fullIntensityDamageRatio = 0.35f;

    [Header("Canvas Sorting")]
    [Tooltip("Sorting order di bawah HUD utama (0) agar Health bar, Inventory, dan Stage Indicator tetap terlihat jelas.")]
    [SerializeField] private int canvasSortingOrder = -1;

    private Canvas feedbackCanvas;
    private RawImage vignetteImage;
    private Image flashImage;
    private Texture2D vignetteTexture;

    private float currentVignetteAlpha;
    private float currentFlashAlpha;

    private float shakeTimer;
    private float currentShakeDuration;
    private float currentShakeAmplitude;
    private float shakeSeedX;
    private float shakeSeedY;
    private Vector3 baseCameraLocalPos;
    private bool hasSavedBaseCameraPos;

    void Awake()
    {
        if (survivalStats == null)
        {
            survivalStats = GetComponent<SurvivalStats>();
        }

        ResolvePlayerCamera();
        BuildFeedbackOverlay();
    }

    void OnEnable()
    {
        if (survivalStats == null)
        {
            survivalStats = GetComponent<SurvivalStats>();
        }

        if (survivalStats != null)
        {
            survivalStats.OnDamageTaken += HandleDamageTaken;
            survivalStats.OnPlayerRevived += HandlePlayerRevived;
        }
    }

    void OnDisable()
    {
        if (survivalStats != null)
        {
            survivalStats.OnDamageTaken -= HandleDamageTaken;
            survivalStats.OnPlayerRevived -= HandlePlayerRevived;
        }

        ResetCameraShake();
        ResetOverlayAlpha();
    }

    void OnDestroy()
    {
        if (vignetteTexture != null)
        {
            Destroy(vignetteTexture);
            vignetteTexture = null;
        }

        if (feedbackCanvas != null)
        {
            Destroy(feedbackCanvas.gameObject);
            feedbackCanvas = null;
        }
    }

    void Update()
    {
        UpdateOverlayFade();
    }

    void LateUpdate()
    {
        UpdateCameraShake();
    }

    private void ResolvePlayerCamera()
    {
        if (playerCamera != null)
            return;

        PlayerMovement movement = GetComponent<PlayerMovement>();
        if (movement != null && movement.playerCamera != null)
        {
            playerCamera = movement.playerCamera;
            return;
        }

        if (Camera.main != null)
        {
            playerCamera = Camera.main.transform;
        }
    }

    private void BuildFeedbackOverlay()
    {
        if (feedbackCanvas != null)
            return;

        GameObject canvasObj = new GameObject(
            "PlayerDamageFeedbackCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler)
        );

        feedbackCanvas = canvasObj.GetComponent<Canvas>();
        feedbackCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        feedbackCanvas.sortingOrder = canvasSortingOrder;

        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // 1. Red Screen Flash layer (lebih lembut, cepat memudar)
        GameObject flashObj = new GameObject("RedDamageFlash", typeof(RectTransform), typeof(Image));
        flashObj.transform.SetParent(canvasObj.transform, false);
        StretchToFullScreen(flashObj.GetComponent<RectTransform>());

        flashImage = flashObj.GetComponent<Image>();
        flashImage.color = new Color(flashColor.r, flashColor.g, flashColor.b, 0f);
        flashImage.raycastTarget = false;

        // 2. Red Damage Vignette layer (merah transparan di tepi layar)
        GameObject vignetteObj = new GameObject("RedDamageVignette", typeof(RectTransform), typeof(RawImage));
        vignetteObj.transform.SetParent(canvasObj.transform, false);
        StretchToFullScreen(vignetteObj.GetComponent<RectTransform>());

        vignetteTexture = CreateVignetteTexture(256);
        vignetteImage = vignetteObj.GetComponent<RawImage>();
        vignetteImage.texture = vignetteTexture;
        vignetteImage.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, 0f);
        vignetteImage.raycastTarget = false;
    }

    private static void StretchToFullScreen(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Texture2D CreateVignetteTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        float invHalf = 2f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = y * invHalf - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * invHalf - 1f;

                // Jarak elips dari tengah layar (0 di tengah, ~1 di tepi, >1 di sudut)
                float dist = Mathf.Sqrt(nx * nx + ny * ny);
                float edgeMask = Mathf.SmoothStep(0.45f, 1.15f, dist);
                float alpha = Mathf.Pow(edgeMask, 1.35f);

                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    private void HandleDamageTaken(float actualDamage, float normalizedDamage)
    {
        if (actualDamage <= 0f)
            return;

        float safeRatio = fullIntensityDamageRatio > 0.01f ? fullIntensityDamageRatio : 0.35f;
        float intensity = Mathf.Clamp01(normalizedDamage / safeRatio);

        float targetVignette = Mathf.Lerp(minVignetteAlpha, maxVignetteAlpha, intensity);
        float targetFlash = Mathf.Lerp(minFlashAlpha, maxFlashAlpha, intensity);

        // Jika diserang beberapa zombie beruntun, intensitas naik halus tanpa melebihi batas maksimum
        currentVignetteAlpha = Mathf.Clamp(
            Mathf.Max(currentVignetteAlpha, targetVignette) + (targetVignette * 0.15f),
            0f,
            maxVignetteAlpha
        );
        currentFlashAlpha = Mathf.Clamp(
            Mathf.Max(currentFlashAlpha, targetFlash),
            0f,
            maxFlashAlpha
        );

        ApplyOverlayColors();
        TriggerCameraShake(intensity);
    }

    private void HandlePlayerRevived()
    {
        ResetCameraShake();
        ResetOverlayAlpha();
    }

    private void TriggerCameraShake(float intensity)
    {
        ResolvePlayerCamera();
        if (playerCamera == null)
            return;

        if (shakeTimer <= 0f || !hasSavedBaseCameraPos)
        {
            baseCameraLocalPos = playerCamera.localPosition;
            hasSavedBaseCameraPos = true;
        }

        float amplitude = Mathf.Lerp(minShakeAmplitude, maxShakeAmplitude, intensity);
        currentShakeAmplitude = Mathf.Max(currentShakeAmplitude, amplitude);
        currentShakeDuration = Mathf.Max(0.05f, shakeDuration);
        shakeTimer = currentShakeDuration;

        shakeSeedX = Random.Range(0f, 100f);
        shakeSeedY = Random.Range(0f, 100f);
    }

    private void UpdateOverlayFade()
    {
        bool isGameOver = survivalStats != null && survivalStats.IsGameOver;
        float dt = isGameOver ? Time.unscaledDeltaTime : Time.deltaTime;
        float gameOverMultiplier = isGameOver ? 3f : 1f;

        if (currentVignetteAlpha > 0f)
        {
            currentVignetteAlpha = Mathf.MoveTowards(
                currentVignetteAlpha,
                0f,
                vignetteFadeSpeed * gameOverMultiplier * dt
            );
        }

        if (currentFlashAlpha > 0f)
        {
            currentFlashAlpha = Mathf.MoveTowards(
                currentFlashAlpha,
                0f,
                flashFadeSpeed * gameOverMultiplier * dt
            );
        }

        ApplyOverlayColors();
    }

    private void UpdateCameraShake()
    {
        if (shakeTimer <= 0f)
            return;

        if (Time.timeScale == 0f || (survivalStats != null && survivalStats.IsGameOver))
        {
            ResetCameraShake();
            return;
        }

        if (playerCamera == null)
        {
            shakeTimer = 0f;
            return;
        }

        shakeTimer -= Time.deltaTime;
        if (shakeTimer <= 0f)
        {
            ResetCameraShake();
            return;
        }

        float normalizedRemaining = Mathf.Clamp01(shakeTimer / currentShakeDuration);
        float damper = normalizedRemaining * normalizedRemaining;
        float time = Time.time * shakeFrequency;

        float offsetX = (Mathf.PerlinNoise(shakeSeedX, time) * 2f - 1f) * currentShakeAmplitude * damper;
        float offsetY = (Mathf.PerlinNoise(shakeSeedY, time) * 2f - 1f) * currentShakeAmplitude * damper;

        playerCamera.localPosition = baseCameraLocalPos + new Vector3(offsetX, offsetY, 0f);
    }

    private void ResetCameraShake()
    {
        shakeTimer = 0f;
        currentShakeAmplitude = 0f;

        if (playerCamera != null && hasSavedBaseCameraPos)
        {
            playerCamera.localPosition = baseCameraLocalPos;
        }

        hasSavedBaseCameraPos = false;
    }

    private void ResetOverlayAlpha()
    {
        currentVignetteAlpha = 0f;
        currentFlashAlpha = 0f;
        ApplyOverlayColors();
    }

    private void ApplyOverlayColors()
    {
        if (vignetteImage != null)
        {
            vignetteImage.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, currentVignetteAlpha);
        }

        if (flashImage != null)
        {
            flashImage.color = new Color(flashColor.r, flashColor.g, flashColor.b, currentFlashAlpha);
        }
    }
}
