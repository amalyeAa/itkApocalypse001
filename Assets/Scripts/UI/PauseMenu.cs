
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class PauseMenu : MonoBehaviour
{
    [Header("Pause UI")]
    public GameObject pausePanel;

    [Header("BGM Audio UI (Opsional - Otomatis Dibuat Jika Kosong)")]
    public Slider bgmVolumeSlider;
    public Button bgmMuteButton;
    public TMP_Text bgmMuteButtonText;
    public TMP_Text bgmVolumePercentText;

    [Header("Game Systems")]
    public GameOverManager gameOverManager;
    public SurvivalGuideUI survivalGuideUI;
    public EvacuationEndingManager evacuationEndingManager;
    public ShopAndPaymentManager shopAndPaymentManager;

    private bool isPaused = false;
    private bool isSyncingAudioUi = false;

    public bool IsPaused => isPaused;

    void Start()
    {
        isPaused = false;
        Time.timeScale = 1f;

        if (survivalGuideUI == null)
            survivalGuideUI = FindAnyObjectByType<SurvivalGuideUI>();

        if (evacuationEndingManager == null)
            evacuationEndingManager = FindAnyObjectByType<EvacuationEndingManager>();

        if (shopAndPaymentManager == null)
            shopAndPaymentManager = FindAnyObjectByType<ShopAndPaymentManager>();

        EnsureBgmSettingsUI();
        BindBgmSettingsUI();
        SyncBgmSettingsUI();

        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.OnBgmSettingsChanged += HandleBgmSettingsChanged;
        }

        if (pausePanel != null)
        {
            pausePanel.SetActive(false);
        }
    }

    void OnDestroy()
    {
        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.OnBgmSettingsChanged -= HandleBgmSettingsChanged;
        }
    }

    void Update()
    {
        if (gameOverManager != null &&
            gameOverManager.IsGameOver())
        {
            return;
        }

        if (evacuationEndingManager != null &&
            evacuationEndingManager.IsEndingActive)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (survivalGuideUI != null && survivalGuideUI.IsOpen)
            {
                survivalGuideUI.CloseGuide();
                return;
            }

            if (shopAndPaymentManager != null && shopAndPaymentManager.IsShopOpen)
            {
                shopAndPaymentManager.CloseShop();
                return;
            }

            if (isPaused)
            {
                ResumeGame();
            }
            else
            {
                PauseGame();
            }
        }
    }

    public void PauseGame()
    {
        if (isPaused) return;
        if (evacuationEndingManager != null && evacuationEndingManager.IsEndingActive) return;

        isPaused = true;

        if (pausePanel != null)
        {
            pausePanel.SetActive(true);
        }

        SyncBgmSettingsUI();
        Time.timeScale = 0f;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void ResumeGame()
    {
        if (!isPaused) return;

        isPaused = false;

        if (pausePanel != null)
        {
            pausePanel.SetActive(false);
        }

        bool keepPaused =
            (shopAndPaymentManager != null && shopAndPaymentManager.IsShopOpen) ||
            (survivalGuideUI != null && survivalGuideUI.IsOpen) ||
            (gameOverManager != null && gameOverManager.IsGameOver()) ||
            (evacuationEndingManager != null && evacuationEndingManager.IsEndingActive);

        if (!keepPaused)
        {
            Time.timeScale = 1f;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;

        SceneManager.LoadScene(
            SceneManager.GetActiveScene().buildIndex
        );
    }

    public void BackToMainMenu()
    {
        Time.timeScale = 1f;

        SceneManager.LoadScene(0);
    }

    private void BindBgmSettingsUI()
    {
        if (bgmVolumeSlider != null)
        {
            bgmVolumeSlider.minValue = 0f;
            bgmVolumeSlider.maxValue = 1f;
            bgmVolumeSlider.onValueChanged.RemoveListener(OnBgmVolumeSliderChanged);
            bgmVolumeSlider.onValueChanged.AddListener(OnBgmVolumeSliderChanged);
        }

        if (bgmMuteButton != null)
        {
            bgmMuteButton.onClick.RemoveListener(OnBgmMuteClicked);
            bgmMuteButton.onClick.AddListener(OnBgmMuteClicked);
        }
    }

    private void OnBgmVolumeSliderChanged(float value)
    {
        if (isSyncingAudioUi) return;

        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.SetBgmVolume(value);
        }
    }

    private void OnBgmMuteClicked()
    {
        if (GameAudioManager.Instance != null)
        {
            GameAudioManager.Instance.ToggleBgmMute();
        }
    }

    private void HandleBgmSettingsChanged(float volume, bool muted)
    {
        SyncBgmSettingsUI();
    }

    private void SyncBgmSettingsUI()
    {
        if (GameAudioManager.Instance == null)
            return;

        isSyncingAudioUi = true;

        float vol = GameAudioManager.Instance.BgmVolume;
        bool muted = GameAudioManager.Instance.IsBgmMuted;

        if (bgmVolumeSlider != null)
            bgmVolumeSlider.value = vol;

        if (bgmVolumePercentText != null)
            bgmVolumePercentText.text = muted ? "MUTE" : $"{Mathf.RoundToInt(vol * 100f)}%";

        if (bgmMuteButtonText != null)
            bgmMuteButtonText.text = muted ? "UNMUTE" : "MUTE";

        if (bgmMuteButton != null && bgmMuteButton.image != null)
        {
            bgmMuteButton.image.color = muted
                ? new Color(0.74f, 0.12f, 0.12f, 1f)
                : new Color(0.55f, 0.08f, 0.08f, 1f);
        }

        isSyncingAudioUi = false;
    }

    private void EnsureBgmSettingsUI()
    {
        if (pausePanel == null)
            return;

        if (bgmVolumeSlider != null && bgmMuteButton != null)
            return;

        Transform existingCard = pausePanel.transform.Find("PauseBgmSettingsCard");
        if (existingCard != null)
            return;

        // Card compact tema Putih-Merah-Hitam di sudut kanan bawah PausePanel agar tidak mengganggu tombol Pause yang ada
        GameObject card = new GameObject("PauseBgmSettingsCard", typeof(RectTransform), typeof(Image), typeof(Outline));
        card.transform.SetParent(pausePanel.transform, false);

        RectTransform cardRect = card.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(1f, 0f);
        cardRect.anchorMax = new Vector2(1f, 0f);
        cardRect.pivot = new Vector2(1f, 0f);
        cardRect.anchoredPosition = new Vector2(-32f, 32f);
        cardRect.sizeDelta = new Vector2(300f, 134f);

        Image cardBg = card.GetComponent<Image>();
        cardBg.color = new Color(0.97f, 0.96f, 0.96f, 0.97f);

        Outline cardOutline = card.GetComponent<Outline>();
        cardOutline.effectColor = new Color(0.62f, 0.09f, 0.09f, 1f);
        cardOutline.effectDistance = new Vector2(2f, -2f);

        // Header
        GameObject titleObj = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleObj.transform.SetParent(card.transform, false);
        RectTransform titleRect = titleObj.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -10f);
        titleRect.sizeDelta = new Vector2(-24f, 26f);

        TMP_Text titleText = titleObj.GetComponent<TextMeshProUGUI>();
        titleText.text = "PENGATURAN MUSIK (BGM)";
        titleText.fontSize = 15f;
        titleText.fontStyle = FontStyles.Bold;
        titleText.color = new Color(0.55f, 0.08f, 0.08f, 1f);
        titleText.alignment = TextAlignmentOptions.Left;

        // Persentase Volume
        GameObject pctObj = new GameObject("VolumePercentText", typeof(RectTransform), typeof(TextMeshProUGUI));
        pctObj.transform.SetParent(card.transform, false);
        RectTransform pctRect = pctObj.GetComponent<RectTransform>();
        pctRect.anchorMin = new Vector2(1f, 1f);
        pctRect.anchorMax = new Vector2(1f, 1f);
        pctRect.pivot = new Vector2(1f, 1f);
        pctRect.anchoredPosition = new Vector2(-14f, -10f);
        pctRect.sizeDelta = new Vector2(72f, 26f);

        bgmVolumePercentText = pctObj.GetComponent<TextMeshProUGUI>();
        bgmVolumePercentText.text = "28%";
        bgmVolumePercentText.fontSize = 15f;
        bgmVolumePercentText.fontStyle = FontStyles.Bold;
        bgmVolumePercentText.color = new Color(0.08f, 0.08f, 0.08f, 1f);
        bgmVolumePercentText.alignment = TextAlignmentOptions.Right;

        // Slider Volume
        GameObject sliderObj = new GameObject("BgmVolumeSlider", typeof(RectTransform), typeof(Slider));
        sliderObj.transform.SetParent(card.transform, false);
        RectTransform sliderRect = sliderObj.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0f, 0.5f);
        sliderRect.anchorMax = new Vector2(1f, 0.5f);
        sliderRect.pivot = new Vector2(0.5f, 0.5f);
        sliderRect.anchoredPosition = new Vector2(0f, 6f);
        sliderRect.sizeDelta = new Vector2(-28f, 22f);

        GameObject bgObj = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bgObj.transform.SetParent(sliderObj.transform, false);
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.anchorMin = new Vector2(0f, 0.25f);
        bgRect.anchorMax = new Vector2(1f, 0.75f);
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        bgObj.GetComponent<Image>().color = new Color(0.82f, 0.80f, 0.80f, 1f);

        GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(sliderObj.transform, false);
        RectTransform fillAreaRect = fillArea.GetComponent<RectTransform>();
        fillAreaRect.anchorMin = new Vector2(0f, 0.25f);
        fillAreaRect.anchorMax = new Vector2(1f, 0.75f);
        fillAreaRect.offsetMin = new Vector2(5f, 0f);
        fillAreaRect.offsetMax = new Vector2(-5f, 0f);

        GameObject fillObj = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillObj.transform.SetParent(fillArea.transform, false);
        RectTransform fillRect = fillObj.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        fillObj.GetComponent<Image>().color = new Color(0.62f, 0.09f, 0.09f, 1f);

        GameObject handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(sliderObj.transform, false);
        RectTransform handleAreaRect = handleArea.GetComponent<RectTransform>();
        handleAreaRect.anchorMin = Vector2.zero;
        handleAreaRect.anchorMax = Vector2.one;
        handleAreaRect.offsetMin = new Vector2(10f, 0f);
        handleAreaRect.offsetMax = new Vector2(-10f, 0f);

        GameObject handleObj = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handleObj.transform.SetParent(handleArea.transform, false);
        RectTransform handleRect = handleObj.GetComponent<RectTransform>();
        handleRect.sizeDelta = new Vector2(18f, 22f);
        Image handleImg = handleObj.GetComponent<Image>();
        handleImg.color = new Color(0.08f, 0.08f, 0.08f, 1f);

        bgmVolumeSlider = sliderObj.GetComponent<Slider>();
        bgmVolumeSlider.fillRect = fillRect;
        bgmVolumeSlider.handleRect = handleRect;
        bgmVolumeSlider.targetGraphic = handleImg;
        bgmVolumeSlider.direction = Slider.Direction.LeftToRight;

        // Tombol Mute / Unmute
        GameObject muteBtnObj = new GameObject("BgmMuteButton", typeof(RectTransform), typeof(Image), typeof(Button));
        muteBtnObj.transform.SetParent(card.transform, false);
        RectTransform muteBtnRect = muteBtnObj.GetComponent<RectTransform>();
        muteBtnRect.anchorMin = new Vector2(0f, 0f);
        muteBtnRect.anchorMax = new Vector2(1f, 0f);
        muteBtnRect.pivot = new Vector2(0.5f, 0f);
        muteBtnRect.anchoredPosition = new Vector2(0f, 12f);
        muteBtnRect.sizeDelta = new Vector2(-28f, 34f);

        Image muteBtnImg = muteBtnObj.GetComponent<Image>();
        muteBtnImg.color = new Color(0.55f, 0.08f, 0.08f, 1f);

        bgmMuteButton = muteBtnObj.GetComponent<Button>();
        bgmMuteButton.targetGraphic = muteBtnImg;

        GameObject muteLabelObj = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        muteLabelObj.transform.SetParent(muteBtnObj.transform, false);
        RectTransform muteLabelRect = muteLabelObj.GetComponent<RectTransform>();
        muteLabelRect.anchorMin = Vector2.zero;
        muteLabelRect.anchorMax = Vector2.one;
        muteLabelRect.offsetMin = Vector2.zero;
        muteLabelRect.offsetMax = Vector2.zero;

        bgmMuteButtonText = muteLabelObj.GetComponent<TextMeshProUGUI>();
        bgmMuteButtonText.text = "MUTE";
        bgmMuteButtonText.fontSize = 15f;
        bgmMuteButtonText.fontStyle = FontStyles.Bold;
        bgmMuteButtonText.color = Color.white;
        bgmMuteButtonText.alignment = TextAlignmentOptions.Center;
    }
}
