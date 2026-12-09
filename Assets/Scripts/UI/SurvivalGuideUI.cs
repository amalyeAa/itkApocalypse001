using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SurvivalGuideUI : MonoBehaviour
{
    public const string GuideTitle = "PERHATIAN! - SURVIVAL GUIDE";

    public const string GuideBody =
        "Selamat datang di area survival! Kamu harus bertahan hidup dan menyelesaikan setiap stage dengan mengalahkan zombie.\n\n" +
        "<color=#9E1414><b>Hal yang Harus Dilakukan:</b></color>\n" +
        "1. <b>Kumpulkan Makanan:</b> Cari makanan untuk membantu menjaga kebutuhan atau kondisi karakter selama permainan.\n" +
        "2. <b>Cari Bandage:</b> Kumpulkan bandage untuk memulihkan kesehatan ketika karakter terluka.\n" +
        "3. <b>Kumpulkan Wood:</b> Cari dan kumpulkan wood sebagai sumber daya penting untuk memperbaiki durability pertahanan dan melakukan revive ketika karakter mati.\n" +
        "4. <b>Lawan Zombie:</b> Jangan hanya bersembunyi dan bertahan hidup. Kamu harus mengalahkan sejumlah zombie sesuai target di setiap gedung agar bisa melanjutkan ke stage berikutnya.\n" +
        "5. <b>Kelola Resources:</b> Wood jumlahnya terbatas, jadi gunakan dengan bijak. Prioritaskan durability dan revive.\n\n" +
        "<color=#9E1414><b>Target Stage:</b></color>\n" +
        "• Gedung E: Kalahkan 5 zombie.\n" +
        "• Gedung F: Kalahkan 8 zombie.\n" +
        "• Gedung G: Kalahkan 12 zombie.\n\n" +
        "<color=#9E1414><b>Tujuan Akhir:</b></color>\n" +
        "Selesaikan seluruh stage dengan memenuhi target eliminasi zombie di setiap gedung dan tetap bertahan hidup!";

    [Header("UI References")]
    public GameObject guidePanel;
    public TMP_Text titleText;
    public TMP_Text contentText;

    [Header("Behavior")]
    public KeyCode toggleKey = KeyCode.H;
    public bool allowHotkeyToggle = true;
    public bool pauseGameWhenOpen = true;

    [Header("Optional Gameplay References")]
    public PauseMenu pauseMenu;
    public GameOverManager gameOverManager;
    public ShopAndPaymentManager shopManager;
    public EvacuationEndingManager endingManager;

    private bool isOpen = false;

    public bool IsOpen => isOpen;

    void Start()
    {
        if (pauseMenu == null)
            pauseMenu = FindAnyObjectByType<PauseMenu>();
        if (gameOverManager == null)
            gameOverManager = FindAnyObjectByType<GameOverManager>();
        if (shopManager == null)
            shopManager = FindAnyObjectByType<ShopAndPaymentManager>();
        if (endingManager == null)
            endingManager = FindAnyObjectByType<EvacuationEndingManager>();

        ApplyDefaultText();

        if (guidePanel != null)
            guidePanel.SetActive(false);
    }

    void Update()
    {
        if (!allowHotkeyToggle)
            return;

        if (gameOverManager != null && gameOverManager.IsGameOver())
            return;

        if (endingManager != null && endingManager.IsEndingActive)
            return;

        if (Input.GetKeyDown(toggleKey))
        {
            if (!isOpen &&
                ((pauseMenu != null && pauseMenu.IsPaused) ||
                 (shopManager != null && shopManager.IsShopOpen)))
            {
                return;
            }

            ToggleGuide();
        }
    }

    public void ApplyDefaultText()
    {
        if (titleText != null)
            titleText.text = GuideTitle;

        if (contentText != null)
            contentText.text = GuideBody;
    }

    public void ToggleGuide()
    {
        if (isOpen)
            CloseGuide();
        else
            OpenGuide();
    }

    public void OpenGuide()
    {
        isOpen = true;
        ApplyDefaultText();

        if (guidePanel != null)
        {
            guidePanel.SetActive(true);

            ScrollRect scroll = guidePanel.GetComponentInChildren<ScrollRect>(true);
            if (scroll != null && scroll.content != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                scroll.verticalNormalizedPosition = 1f;
            }
        }

        if (pauseGameWhenOpen)
        {
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    public void CloseGuide()
    {
        isOpen = false;

        if (guidePanel != null)
            guidePanel.SetActive(false);

        if (!pauseGameWhenOpen)
            return;

        bool keepPaused =
            (pauseMenu != null && pauseMenu.IsPaused) ||
            (shopManager != null && shopManager.IsShopOpen) ||
            (gameOverManager != null && gameOverManager.IsGameOver()) ||
            (endingManager != null && endingManager.IsEndingActive);

        if (!keepPaused)
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}
