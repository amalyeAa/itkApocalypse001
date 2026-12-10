using System;
using System.Collections;
using System.Collections.Generic;
using ITKApocalypse.Payment;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ShopAndPaymentManager : MonoBehaviour
{
    public const string BandagePackOptionId = "bandage_pack";
    public const string FoodCanPackOptionId = "food_can_pack";
    public const string AntiZombieShieldOptionId = "anti_zombie_shield";

    [Header("Gameplay References")]
    public InventoryManager inventoryManager;
    public SurvivalStats survivalStats;
    public GameOverManager gameOverManager;
    public EvacuationEndingManager evacuationEndingManager;

    [Header("HUD Coin UI")]
    public TMP_Text hudCoinBalanceText;
    public KeyCode toggleShopKey = KeyCode.B;

    [Header("Panel 1: In-Game Purchase (Coin & Wood Only, No Midtrans)")]
    public GameObject shopPanel;
    public TMP_Text creditsText;
    public TMP_Text statusBannerText;
    public TMP_Text coinDurabilityLabel;
    public TMP_Text coinReviveLabel;

    [Header("Purchase Confirmation Modal")]
    public GameObject checkoutModal;
    public TMP_Text checkoutProductTitle;
    public TMP_Text checkoutProductDesc;
    public TMP_Text checkoutPriceText;
    public TMP_Text checkoutStatusText;
    public Button confirmCoinBuyButton;
    public TMP_Text confirmCoinBuyButtonLabel;
    public Button goToTopUpFromPurchaseButton;

    [Header("Panel 2: Top Up Coin (Rupiah & Midtrans Sandbox Only)")]
    public GameObject topUpPanel;
    public TMP_Text topUpBalanceText;
    public TMP_Text topUpBannerText;
    public TMP_Text smallPackageLabel;
    public TMP_Text mediumPackageLabel;
    public TMP_Text largePackageLabel;

    [Header("Top Up Confirmation Modal (Midtrans)")]
    public GameObject topUpConfirmModal;
    public TMP_Text topUpPackageTitleText;
    public TMP_Text topUpPackageDescText;
    public TMP_Text topUpPackagePriceText;
    public TMP_Text topUpConfirmStatusText;
    public Button payWithMidtransButton;
    public Button checkStatusButton;

    [Header("Midtrans Backend Client")]
    public MidtransPaymentClient midtransClient;
    public float statusPollIntervalSeconds = 3f;
    public int maxAutoPollAttempts = 40;

    [Header("Transaction History UI")]
    public GameObject historyPanel;
    public TMP_Text historyContentText;

    private PaymentProcessor processor;
    private CoinPackageDto selectedPackage;
    private CoinItemDto selectedCoinItem;
    private WoodPaymentOption pendingWoodOption;
    private bool isSpendingWoodMode = false;

    private bool isOverlayOpen = false;
    private bool openedFromGameOver = false;
    private bool isRequestInFlight = false;
    private bool isSpendInFlight = false;
    private bool isBalanceSynced = false;
    private PauseMenu pauseMenu;
    private SurvivalGuideUI survivalGuideUI;
    private int currentCoinBalance = 0;

    private string activeOrderId = string.Empty;
    private string activeRedirectUrl = string.Empty;
    private Coroutine pollCoroutine;

    private readonly Dictionary<string, string> pendingOrdersByPackage = new Dictionary<string, string>();
    private readonly Dictionary<string, string> pendingUrlsByPackage = new Dictionary<string, string>();

    private readonly List<CoinPackageDto> coinPackages = new List<CoinPackageDto>();
    private readonly List<CoinItemDto> coinItems = new List<CoinItemDto>();

    private TMP_Text coinBandageLabel;
    private TMP_Text coinFoodCanLabel;
    private TMP_Text coinShieldLabel;
    private bool extraCoinButtonsCreated = false;

    public PaymentProcessor Processor => processor;
    public bool IsShopOpen => isOverlayOpen;
    public bool IsSpendInFlight => isSpendInFlight;
    public int CurrentCoinBalance => currentCoinBalance;
    public bool IsBalanceSynced => isBalanceSynced;

    public int ReviveCoinCost
    {
        get
        {
            CoinItemDto item = FindCoinItem(PaymentProcessor.ReviveOptionId);
            return item != null ? item.coinCost : 100;
        }
    }

    public int DurabilityCoinCost
    {
        get
        {
            CoinItemDto item = FindCoinItem(PaymentProcessor.DurabilityOptionId);
            return item != null ? item.coinCost : 50;
        }
    }

    void Awake()
    {
        processor = new PaymentProcessor();
        SeedDefaultCatalogFallback();
    }

    void Start()
    {
        if (inventoryManager == null)
            inventoryManager = FindAnyObjectByType<InventoryManager>();
        if (survivalStats == null)
            survivalStats = FindAnyObjectByType<SurvivalStats>();
        if (gameOverManager == null)
            gameOverManager = FindAnyObjectByType<GameOverManager>();
        if (evacuationEndingManager == null)
            evacuationEndingManager = FindAnyObjectByType<EvacuationEndingManager>();
        if (pauseMenu == null)
            pauseMenu = FindAnyObjectByType<PauseMenu>();
        if (survivalGuideUI == null)
            survivalGuideUI = FindAnyObjectByType<SurvivalGuideUI>();

        EnsureMidtransClient();

        HideAllPanels();
        HideLegacyWoodRepairButton();
        EnsureExtraCoinShopButtons();
        RefreshCatalogLabels();
        RefreshUI();
        SyncCatalogAndBalanceFromBackend();
    }

    void Update()
    {
        if (evacuationEndingManager != null && evacuationEndingManager.IsEndingActive)
            return;

        if (Input.GetKeyDown(toggleShopKey))
        {
            if (isOverlayOpen)
            {
                CloseShop();
            }
            else if ((pauseMenu == null || !pauseMenu.IsPaused) &&
                     (survivalGuideUI == null || !survivalGuideUI.IsOpen))
            {
                OpenPurchaseShop(IsCurrentlyGameOver());
            }
        }
    }

    void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            return;

        if (topUpConfirmModal != null && topUpConfirmModal.activeInHierarchy &&
            !string.IsNullOrEmpty(activeOrderId) &&
            !isRequestInFlight)
        {
            CheckOrderStatusAndProcess(activeOrderId, isManual: false);
        }
    }

    public void OpenShop(bool fromGameOver = false)
    {
        OpenPurchaseShop(fromGameOver);
    }

    public void OpenPurchaseShop(bool fromGameOver = false)
    {
        StopMidtransPolling();
        isOverlayOpen = true;
        openedFromGameOver = fromGameOver || IsCurrentlyGameOver();

        if (topUpPanel != null)
            topUpPanel.SetActive(false);
        if (topUpConfirmModal != null)
            topUpConfirmModal.SetActive(false);
        if (historyPanel != null)
            historyPanel.SetActive(false);
        if (checkoutModal != null)
            checkoutModal.SetActive(false);

        if (shopPanel != null)
            shopPanel.SetActive(true);

        LockCursorForUI();
        RefreshUI();
        SyncCatalogAndBalanceFromBackend();
    }

    public void OpenTopUpPanel(bool fromGameOver = false)
    {
        isOverlayOpen = true;
        openedFromGameOver = fromGameOver || openedFromGameOver || IsCurrentlyGameOver();

        if (shopPanel != null)
            shopPanel.SetActive(false);
        if (checkoutModal != null)
            checkoutModal.SetActive(false);
        if (historyPanel != null)
            historyPanel.SetActive(false);
        if (topUpConfirmModal != null)
            topUpConfirmModal.SetActive(false);

        if (topUpPanel != null)
            topUpPanel.SetActive(true);

        LockCursorForUI();
        RefreshUI();
        SyncCatalogAndBalanceFromBackend();
    }

    public void OpenTopUpFromPurchase()
    {
        OpenTopUpPanel(openedFromGameOver);
    }

    public void OpenTopUpFromGameOver()
    {
        OpenTopUpPanel(fromGameOver: true);
        SetTopUpBanner("Pilih paket Top Up Coin di atas untuk menambah saldo Coin Anda via Midtrans Sandbox.");
    }

    public void OpenMidtransReviveFromGameOver()
    {
        OpenTopUpFromGameOver();
    }

    public void CloseShop()
    {
        StopMidtransPolling();
        isOverlayOpen = false;
        HideAllPanels();

        bool keepPaused =
            openedFromGameOver ||
            IsCurrentlyGameOver() ||
            (pauseMenu != null && pauseMenu.IsPaused) ||
            (survivalGuideUI != null && survivalGuideUI.IsOpen) ||
            (evacuationEndingManager != null && evacuationEndingManager.IsEndingActive);

        if (!keepPaused)
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        openedFromGameOver = false;
    }

    // ==================== PANEL 1: IN-GAME PURCHASE (COIN / WOOD ONLY) ====================

    public void SelectProductForCheckout(string optionId)
    {
        if (optionId != null && optionId.StartsWith("coin_", StringComparison.OrdinalIgnoreCase))
        {
            SelectTopupPackage(optionId);
            return;
        }

        SelectCoinItemForPurchase(optionId);
    }

    public void SelectCoinItemForPurchase(string itemId)
    {
        CoinItemDto item = FindCoinItem(itemId);
        if (item == null)
        {
            SetStatus($"Layanan '{itemId}' tidak ditemukan.");
            return;
        }

        isSpendingWoodMode = false;
        selectedCoinItem = item;
        pendingWoodOption = null;

        if (checkoutModal != null)
            checkoutModal.SetActive(true);

        if (checkoutProductTitle != null)
            checkoutProductTitle.text = item.name;

        if (checkoutProductDesc != null)
            checkoutProductDesc.text = item.description;

        if (checkoutPriceText != null)
            checkoutPriceText.text = $"Harga: {item.coinCost} Coin   |   Saldo Anda: {currentCoinBalance} Coin";

        bool isReviveBlocked = item.id == PaymentProcessor.ReviveOptionId && !IsCurrentlyGameOver();
        bool isShieldBlocked = item.id == AntiZombieShieldOptionId && IsCurrentlyGameOver();
        bool hasEnoughCoins = currentCoinBalance >= item.coinCost;

        SetButtonLabel(confirmCoinBuyButtonLabel, $"Beli ({item.coinCost} Coin)");

        if (confirmCoinBuyButton != null)
            confirmCoinBuyButton.interactable = !isReviveBlocked && !isShieldBlocked && hasEnoughCoins;

        if (goToTopUpFromPurchaseButton != null)
            goToTopUpFromPurchaseButton.gameObject.SetActive(!hasEnoughCoins);

        if (isReviveBlocked)
        {
            SetCheckoutStatus("Revive hanya dapat dibeli saat karakter mati (Game Over).");
        }
        else if (isShieldBlocked)
        {
            SetCheckoutStatus("Shield Anti-Zombie hanya dapat dibeli saat karakter masih hidup.");
        }
        else if (!hasEnoughCoins)
        {
            SetCheckoutStatus(
                $"Saldo Coin tidak mencukupi (butuh {item.coinCost} Coin, tersedia {currentCoinBalance} Coin).\n" +
                "Klik 'Top Up Coin' untuk mengisi saldo."
            );
        }
        else
        {
            SetCheckoutStatus($"Klik 'Beli ({item.coinCost} Coin)' untuk menyelesaikan pembelian.");
        }

        RefreshUI();
    }

    public void SelectWoodRepairOption()
    {
        // Opsi repair durability memakai Wood dihapus; gunakan Beli Wood (+3 Wood) dengan Coin.
    }

    public void ConfirmCoinPurchase()
    {
        if (isSpendingWoodMode)
        {
            ExecutePendingWoodCheckout(isCancelled: false);
            return;
        }

        if (selectedCoinItem == null || isRequestInFlight)
            return;

        if (selectedCoinItem.id == PaymentProcessor.ReviveOptionId && !IsCurrentlyGameOver())
        {
            SetCheckoutStatus("Revive hanya dapat dibeli saat karakter mati (Game Over).");
            return;
        }

        if (selectedCoinItem.id == AntiZombieShieldOptionId && IsCurrentlyGameOver())
        {
            SetCheckoutStatus("Shield Anti-Zombie hanya dapat dibeli saat karakter masih hidup.");
            return;
        }

        if (confirmCoinBuyButton != null)
            confirmCoinBuyButton.interactable = false;

        SetCheckoutStatus($"Memproses pembelian {selectedCoinItem.name} ({selectedCoinItem.coinCost} Coin)...");

        SpendCoinItemInternal(selectedCoinItem.id, (ok, msg) =>
        {
            if (confirmCoinBuyButton != null && selectedCoinItem != null)
                confirmCoinBuyButton.interactable = currentCoinBalance >= selectedCoinItem.coinCost;

            if (!ok)
            {
                SetCheckoutStatus(msg);
                if (goToTopUpFromPurchaseButton != null && selectedCoinItem != null)
                    goToTopUpFromPurchaseButton.gameObject.SetActive(currentCoinBalance < selectedCoinItem.coinCost);
                return;
            }

            if (checkoutModal != null)
                checkoutModal.SetActive(false);

            selectedCoinItem = null;
            SetStatus(msg);
        });
    }

    public void CancelPurchaseModal()
    {
        if (checkoutModal != null)
            checkoutModal.SetActive(false);

        selectedCoinItem = null;
        pendingWoodOption = null;
        isSpendingWoodMode = false;
        RefreshUI();
    }

    // ==================== PANEL 2: TOP UP COIN (RUPIAH & MIDTRANS ONLY) ====================

    public void SelectTopupPackage(string packageId)
    {
        CoinPackageDto pkg = FindCoinPackage(packageId);
        if (pkg == null)
        {
            SetTopUpBanner($"Paket Coin '{packageId}' tidak ditemukan.");
            return;
        }

        if (topUpPanel != null && !topUpPanel.activeSelf)
        {
            OpenTopUpPanel(openedFromGameOver);
        }

        StopMidtransPolling();
        selectedPackage = pkg;

        pendingOrdersByPackage.TryGetValue(pkg.id, out string savedOrderId);
        pendingUrlsByPackage.TryGetValue(pkg.id, out string savedUrl);
        activeOrderId = savedOrderId ?? string.Empty;
        activeRedirectUrl = savedUrl ?? string.Empty;
        bool hasOngoingOrder = !string.IsNullOrEmpty(activeOrderId);

        if (topUpConfirmModal != null)
            topUpConfirmModal.SetActive(true);

        if (topUpPackageTitleText != null)
            topUpPackageTitleText.text = pkg.name;

        if (topUpPackageDescText != null)
            topUpPackageDescText.text = string.IsNullOrEmpty(pkg.description)
                ? $"Anda akan menerima +{pkg.coinAmount} Coin setelah pembayaran Midtrans Sandbox berhasil."
                : $"{pkg.description}\nJumlah diterima: +{pkg.coinAmount} Coin";

        if (topUpPackagePriceText != null)
            topUpPackagePriceText.text = $"Total Bayar: Rp {pkg.priceIdr:N0}   |   +{pkg.coinAmount} Coin";

        if (payWithMidtransButton != null)
            payWithMidtransButton.interactable = true;

        if (checkStatusButton != null)
            checkStatusButton.interactable = hasOngoingOrder;

        if (hasOngoingOrder)
        {
            SetTopUpConfirmStatus(
                $"Order ID: {activeOrderId}\n" +
                "Status: Memeriksa status Top Up yang sedang berlangsung..."
            );
            CheckOrderStatusAndProcess(activeOrderId, isManual: false);
            pollCoroutine = StartCoroutine(PollMidtransStatusRoutine(activeOrderId));
        }
        else
        {
            SetTopUpConfirmStatus("Klik 'Bayar via Midtrans' untuk melanjutkan ke halaman checkout Midtrans Sandbox.");
        }

        RefreshUI();
    }

    public void StartMidtransPayment()
    {
        if (selectedPackage == null)
        {
            SetTopUpBanner("Pilih paket Top Up Coin terlebih dahulu.");
            return;
        }

        if (isRequestInFlight)
        {
            SetTopUpConfirmStatus("Status: Sedang memproses permintaan sebelumnya...");
            return;
        }

        MidtransPaymentClient client = EnsureMidtransClient();
        if (client == null)
        {
            SetTopUpConfirmStatus("Status: MidtransPaymentClient belum tersedia.");
            return;
        }

        StopMidtransPolling();
        isRequestInFlight = true;

        if (payWithMidtransButton != null)
            payWithMidtransButton.interactable = false;
        if (checkStatusButton != null)
            checkStatusButton.interactable = false;

        SetTopUpConfirmStatus("Status: Menghubungi backend untuk membuat transaksi Midtrans Sandbox...");
        SetTopUpBanner($"Membuat transaksi {selectedPackage.name} (+{selectedPackage.coinAmount} Coin)...");

        string targetPackageId = selectedPackage.id;
        client.CreateTopupTransaction(client.PlayerId, targetPackageId, (ok, res, errMsg) =>
        {
            isRequestInFlight = false;

            if (payWithMidtransButton != null)
                payWithMidtransButton.interactable = true;

            if (!ok || res == null)
            {
                string failure = string.IsNullOrEmpty(errMsg)
                    ? "Gagal membuat transaksi Top Up Midtrans."
                    : errMsg;
                SetTopUpConfirmStatus($"Status: GAGAL - {failure}");
                SetTopUpBanner($"[Top Up Gagal] {failure}");
                return;
            }

            activeOrderId = res.orderId;
            activeRedirectUrl = res.redirectUrl;
            pendingOrdersByPackage[targetPackageId] = res.orderId;
            pendingUrlsByPackage[targetPackageId] = res.redirectUrl ?? string.Empty;

            if (checkStatusButton != null)
                checkStatusButton.interactable = true;

            SetTopUpConfirmStatus(
                $"Order ID: {res.orderId}\n" +
                $"Status: PENDING (+{res.coinAmount} Coin / Rp {res.grossAmount:N0})\n" +
                "Halaman checkout Midtrans dibuka di browser."
            );
            SetTopUpBanner($"[{res.orderId}] Menunggu pembayaran Rp {res.grossAmount:N0} di browser.");

            if (!string.IsNullOrEmpty(res.redirectUrl))
            {
                Application.OpenURL(res.redirectUrl);
            }

            pollCoroutine = StartCoroutine(PollMidtransStatusRoutine(res.orderId));
        });
    }

    public void CheckPendingMidtransStatusManual()
    {
        if (string.IsNullOrEmpty(activeOrderId))
        {
            SetTopUpConfirmStatus("Status: Belum ada transaksi Top Up aktif. Klik Bayar via Midtrans.");
            return;
        }

        if (isRequestInFlight)
        {
            SetTopUpConfirmStatus("Status: Pengecekan sedang berlangsung...");
            return;
        }

        CheckOrderStatusAndProcess(activeOrderId, isManual: true);
    }

    public void CancelTopUpModal()
    {
        string ongoingOrder = activeOrderId;
        StopMidtransPolling();

        if (topUpConfirmModal != null)
            topUpConfirmModal.SetActive(false);

        if (!string.IsNullOrEmpty(ongoingOrder))
        {
            SetTopUpBanner($"[{ongoingOrder}] Jendela ditutup. Status transaksi tetap tersimpan dan dapat dicek lagi.");
        }
        else
        {
            SetTopUpBanner("Pilih paket Coin di atas untuk melakukan Top Up.");
        }

        selectedPackage = null;
        RefreshUI();
    }

    // Legacy compatibility aliases for existing button bindings
    public void ConfirmCheckoutSuccess() => ConfirmCoinPurchase();
    public void CancelCheckout() => CancelPurchaseModal();

    // ==================== TRANSACTION HISTORY ====================

    public void ToggleHistoryPanel()
    {
        if (historyPanel == null)
            return;

        bool nextActive = !historyPanel.activeSelf;
        historyPanel.SetActive(nextActive);

        if (nextActive)
        {
            RefreshHistoryFromBackend();
        }
    }

    public void CloseHistoryPanel()
    {
        if (historyPanel != null)
            historyPanel.SetActive(false);
    }

    // ==================== DIRECT GAME OVER HELPERS ====================

    public bool TryReviveWithWoodDirect(out string statusMessage)
    {
        int availableWood = inventoryManager != null ? inventoryManager.WoodCount : 0;
        int curDurability = inventoryManager != null ? inventoryManager.CurrentWoodDurability : 0;
        int maxDurability = inventoryManager != null ? inventoryManager.maxWoodDurability : 10;

        PaymentTransaction tx = processor.ProcessWoodPayment(
            PaymentProcessor.ReviveOptionId,
            availableWood,
            curDurability,
            maxDurability,
            IsCurrentlyGameOver(),
            isCancelledByUser: false
        );

        statusMessage = tx.message;
        SetStatus($"[{tx.transactionId}] {tx.status}: {tx.message}");

        if (tx.status == PaymentStatus.Success)
        {
            ApplyWoodOptionEffect(processor.GetOption(PaymentProcessor.ReviveOptionId), tx.woodSpent);
            RefreshUI();
            return true;
        }

        RefreshUI();
        return false;
    }

    public void TryReviveWithCoinDirect(Action<bool, string> onDone = null)
    {
        if (!IsCurrentlyGameOver())
        {
            onDone?.Invoke(false, "Revive hanya tersedia saat karakter mati (Game Over).");
            return;
        }

        SpendCoinItemInternal(PaymentProcessor.ReviveOptionId, (ok, msg) =>
        {
            onDone?.Invoke(ok, msg);
        });
    }

    // ==================== INTERNAL COIN SPEND + ROLLBACK SAFETY ====================

    private void SpendCoinItemInternal(string itemId, Action<bool, string> onDone)
    {
        if (isSpendInFlight || isRequestInFlight)
        {
            onDone?.Invoke(false, "Transaksi Coin sedang diproses, harap tunggu...");
            return;
        }

        MidtransPaymentClient client = EnsureMidtransClient();
        if (client == null)
        {
            onDone?.Invoke(false, "MidtransPaymentClient belum tersedia.");
            return;
        }

        isSpendInFlight = true;
        isRequestInFlight = true;
        string requestId = Guid.NewGuid().ToString("N");

        client.SpendCoins(client.PlayerId, itemId, requestId, (ok, res, errMsg) =>
        {
            isSpendInFlight = false;
            isRequestInFlight = false;

            if (res != null && res.coinBalance >= 0)
            {
                currentCoinBalance = res.coinBalance;
                isBalanceSynced = true;
            }

            if (!ok || res == null)
            {
                string failure = string.IsNullOrEmpty(errMsg) ? "Penggunaan Coin gagal." : errMsg;
                RefreshUI();
                onDone?.Invoke(false, failure);
                return;
            }

            currentCoinBalance = res.coinBalance;
            isBalanceSynced = true;

            if (itemId == PaymentProcessor.DurabilityOptionId || res.rewardType == "wood_resource")
            {
                if (inventoryManager == null)
                {
                    RollbackFailedSpend(client, requestId, "InventoryManager tidak ditemukan", onDone);
                    return;
                }

                int woodToAdd = res.woodAmount > 0 ? res.woodAmount : 3;
                inventoryManager.AddItem(PickupItem.ItemType.Wood, woodToAdd);
                RefreshUI();
                onDone?.Invoke(true, $"Berhasil membeli +{woodToAdd} Wood menggunakan {res.coinsSpent} Coin! Sisa Coin: {res.coinBalance}.");
                return;
            }

            if (itemId == BandagePackOptionId || res.rewardType == "bandage_item")
            {
                if (inventoryManager == null)
                {
                    RollbackFailedSpend(client, requestId, "InventoryManager tidak ditemukan", onDone);
                    return;
                }

                int bandageToAdd = res.itemAmount > 0 ? res.itemAmount : 2;
                inventoryManager.AddItem(PickupItem.ItemType.Bandage, bandageToAdd);
                RefreshUI();
                onDone?.Invoke(true, $"Berhasil membeli +{bandageToAdd} Bandage menggunakan {res.coinsSpent} Coin! Sisa Coin: {res.coinBalance}.");
                return;
            }

            if (itemId == FoodCanPackOptionId || res.rewardType == "food_item")
            {
                if (inventoryManager == null)
                {
                    RollbackFailedSpend(client, requestId, "InventoryManager tidak ditemukan", onDone);
                    return;
                }

                int foodToAdd = res.itemAmount > 0 ? res.itemAmount : 2;
                inventoryManager.AddItem(PickupItem.ItemType.Food, foodToAdd);
                RefreshUI();
                onDone?.Invoke(true, $"Berhasil membeli +{foodToAdd} Food Can menggunakan {res.coinsSpent} Coin! Sisa Coin: {res.coinBalance}.");
                return;
            }

            if (itemId == AntiZombieShieldOptionId || res.rewardType == "anti_zombie_shield")
            {
                if (survivalStats == null || IsCurrentlyGameOver())
                {
                    RollbackFailedSpend(client, requestId, "Karakter tidak aktif untuk Shield Anti-Zombie", onDone);
                    return;
                }

                float shieldDuration = res.durationSeconds > 0f ? res.durationSeconds : 20f;
                survivalStats.ActivateAntiZombieShield(shieldDuration);
                RefreshUI();
                onDone?.Invoke(true, $"Shield Anti-Zombie aktif selama {Mathf.RoundToInt(shieldDuration)} detik (-{res.coinsSpent} Coin)! Sisa Coin: {res.coinBalance}.");
                return;
            }

            if (itemId == PaymentProcessor.ReviveOptionId)
            {
                if (survivalStats == null || !IsCurrentlyGameOver())
                {
                    RollbackFailedSpend(client, requestId, "Karakter tidak dalam status Game Over", onDone);
                    return;
                }

                openedFromGameOver = false;
                CloseShop();
                survivalStats.Revive(0.6f, 0.6f);

                if (gameOverManager != null)
                    gameOverManager.RefreshReviveUI();

                RefreshUI();
                onDone?.Invoke(true, $"Berhasil menggunakan {res.coinsSpent} Coin! Karakter di-revive. Sisa Coin: {res.coinBalance}.");
                return;
            }

            RefreshUI();
            onDone?.Invoke(true, $"Berhasil menggunakan {res.coinsSpent} Coin.");
        });
    }

    private void RollbackFailedSpend(MidtransPaymentClient client, string requestId, string reason, Action<bool, string> onDone)
    {
        client.RefundCoins(client.PlayerId, requestId, reason, (ok, refundRes, errMsg) =>
        {
            if (ok && refundRes != null)
            {
                currentCoinBalance = refundRes.coinBalance;
                isBalanceSynced = true;
            }
            RefreshUI();
            onDone?.Invoke(false, $"Pemberian manfaat gagal ({reason}). Saldo Coin dikembalikan: {currentCoinBalance} Coin.");
        });
    }

    // ==================== MIDTRANS POLLING & VERIFICATION ====================

    private IEnumerator PollMidtransStatusRoutine(string orderId)
    {
        int attempts = 0;
        float waitSec = Mathf.Max(1.5f, statusPollIntervalSeconds);

        while (attempts < maxAutoPollAttempts)
        {
            yield return new WaitForSecondsRealtime(waitSec);

            if (activeOrderId != orderId || topUpConfirmModal == null || !topUpConfirmModal.activeInHierarchy)
            {
                yield break;
            }

            if (!isRequestInFlight)
            {
                CheckOrderStatusAndProcess(orderId, isManual: false);
            }

            attempts++;
        }

        SetTopUpConfirmStatus(
            $"Order ID: {orderId}\n" +
            "Status: Polling otomatis selesai. Tekan Cek Status jika baru menyelesaikan pembayaran."
        );
    }

    private void CheckOrderStatusAndProcess(string orderId, bool isManual)
    {
        MidtransPaymentClient client = EnsureMidtransClient();
        if (client == null)
            return;

        isRequestInFlight = true;
        if (isManual)
        {
            SetTopUpConfirmStatus($"Order ID: {orderId}\nStatus: Memverifikasi status ke backend Midtrans...");
        }

        client.CheckStatus(orderId, (ok, tx, errMsg) =>
        {
            isRequestInFlight = false;

            if (activeOrderId != orderId)
                return;

            if (!ok || tx == null)
            {
                if (isManual)
                {
                    string failure = string.IsNullOrEmpty(errMsg) ? "Gagal memeriksa status." : errMsg;
                    SetTopUpConfirmStatus($"Order ID: {orderId}\nStatus: GAGAL CEK - {failure}");
                    SetTopUpBanner($"[{orderId}] Gagal memeriksa status: {failure}");
                }
                return;
            }

            HandleCheckedTransactionState(tx);
        });
    }

    private void HandleCheckedTransactionState(MidtransTransactionDto tx)
    {
        string state = string.IsNullOrEmpty(tx.paymentState) ? "unknown" : tx.paymentState.ToLowerInvariant();

        if (state == "paid")
        {
            ClaimVerifiedTopupCoins(tx.orderId);
            return;
        }

        if (state == "pending")
        {
            SetTopUpConfirmStatus(
                $"Order ID: {tx.orderId}\n" +
                $"Status: PENDING ({tx.midtransStatus})\n" +
                "Menunggu konfirmasi pembayaran di Midtrans Sandbox."
            );
            return;
        }

        if (state == "expired" || state == "cancelled" || state == "failed")
        {
            StopMidtransPolling();
            ClearPendingOrderById(tx.orderId);
            string label = state.ToUpperInvariant();
            SetTopUpConfirmStatus($"Order ID: {tx.orderId}\nStatus: {label} - {tx.statusMessage}");
            SetTopUpBanner($"[{tx.orderId}] {label}: {tx.statusMessage}");
            return;
        }

        SetTopUpConfirmStatus($"Order ID: {tx.orderId}\nStatus: {tx.statusMessage}");
    }

    private void ClaimVerifiedTopupCoins(string orderId)
    {
        MidtransPaymentClient client = EnsureMidtransClient();
        if (client == null)
            return;

        isRequestInFlight = true;
        SetTopUpConfirmStatus($"Order ID: {orderId}\nStatus: Pembayaran terverifikasi! Memastikan Coin masuk saldo...");

        client.ClaimTopupCoins(orderId, client.PlayerId, (ok, claimRes, errMsg) =>
        {
            isRequestInFlight = false;

            if (!ok || claimRes == null)
            {
                StopMidtransPolling();
                string failure = string.IsNullOrEmpty(errMsg) ? "Verifikasi Coin gagal." : errMsg;
                SetTopUpConfirmStatus($"Order ID: {orderId}\nStatus: GAGAL - {failure}");
                SetTopUpBanner($"[{orderId}] Gagal: {failure}");
                return;
            }

            StopMidtransPolling();
            ClearPendingOrderById(orderId);
            currentCoinBalance = claimRes.coinBalance;
            isBalanceSynced = true;

            if (topUpConfirmModal != null)
                topUpConfirmModal.SetActive(false);

            selectedPackage = null;
            string successMsg = $"[{orderId}] Top Up BERHASIL! +{claimRes.coinAdded} Coin masuk. Saldo sekarang: {claimRes.coinBalance} Coin.";
            SetTopUpBanner(successMsg);
            SetStatus(successMsg);
            RefreshUI();
        });
    }

    private void ExecutePendingWoodCheckout(bool isCancelled)
    {
        if (pendingWoodOption == null)
            return;

        int availableWood = inventoryManager != null ? inventoryManager.WoodCount : 0;
        int curDurability = inventoryManager != null ? inventoryManager.CurrentWoodDurability : 0;
        int maxDurability = inventoryManager != null ? inventoryManager.maxWoodDurability : 10;

        PaymentTransaction tx = processor.ProcessWoodPayment(
            pendingWoodOption.optionId,
            availableWood,
            curDurability,
            maxDurability,
            IsCurrentlyGameOver(),
            isCancelled
        );

        if (tx.status == PaymentStatus.Success)
        {
            ApplyWoodOptionEffect(pendingWoodOption, tx.woodSpent);
        }

        SetStatus($"[{tx.transactionId}] {tx.status}: {tx.message}");

        if (checkoutModal != null)
            checkoutModal.SetActive(false);

        pendingWoodOption = null;
        isSpendingWoodMode = false;
        RefreshUI();
    }

    private void ApplyWoodOptionEffect(WoodPaymentOption option, int woodSpent)
    {
        if (option == null || inventoryManager == null)
            return;

        if (option.type == WoodPaymentType.RepairWoodDurability)
        {
            inventoryManager.RepairWoodWithCost(woodSpent);
        }
        else if (option.type == WoodPaymentType.RevivePlayer)
        {
            if (inventoryManager.ConsumeWood(woodSpent) && survivalStats != null && IsCurrentlyGameOver())
            {
                openedFromGameOver = false;
                CloseShop();
                survivalStats.Revive(0.6f, 0.6f);
            }
        }
    }

    // ==================== BACKEND SYNC & HELPERS ====================

    public void SyncCatalogAndBalanceFromBackend()
    {
        MidtransPaymentClient client = EnsureMidtransClient();
        if (client == null)
            return;

        client.GetCatalog((ok, catalog, _err) =>
        {
            if (ok && catalog != null)
            {
                if (catalog.coinPackages != null && catalog.coinPackages.Length > 0)
                {
                    coinPackages.Clear();
                    coinPackages.AddRange(catalog.coinPackages);
                }
                if (catalog.coinItems != null && catalog.coinItems.Length > 0)
                {
                    coinItems.Clear();
                    coinItems.AddRange(catalog.coinItems);
                }
                RefreshCatalogLabels();
            }
        });

        SyncBalanceOnlyFromBackend();
    }

    private void SyncBalanceOnlyFromBackend()
    {
        MidtransPaymentClient client = EnsureMidtransClient();
        if (client == null)
            return;

        client.GetCoinBalance(client.PlayerId, (ok, res, _err) =>
        {
            if (ok && res != null)
            {
                currentCoinBalance = res.coinBalance;
                isBalanceSynced = true;
                RefreshUI();
            }
        });
    }

    private void RefreshHistoryFromBackend()
    {
        if (historyContentText == null)
            return;

        MidtransPaymentClient client = EnsureMidtransClient();
        if (client == null)
            return;

        historyContentText.text = "Memuat riwayat transaksi dari backend...";

        client.GetCoinHistory(client.PlayerId, (ok, res, errMsg) =>
        {
            if (!ok || res == null)
            {
                historyContentText.text = $"Gagal memuat riwayat: {errMsg}";
                return;
            }

            currentCoinBalance = res.coinBalance;
            isBalanceSynced = true;
            RefreshUI();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"<b>Saldo Coin Akun ({res.playerId}): {res.coinBalance} Coin</b>");
            sb.AppendLine();
            sb.AppendLine("<b>Riwayat Top Up Midtrans:</b>");
            if (res.topups == null || res.topups.Length == 0)
            {
                sb.AppendLine("- Belum ada transaksi Top Up.");
            }
            else
            {
                int count = Mathf.Min(res.topups.Length, 5);
                for (int i = 0; i < count; i++)
                {
                    MidtransTransactionDto t = res.topups[i];
                    string stateTag = t.rewardClaimed ? "BERHASIL" : t.paymentState.ToUpperInvariant();
                    sb.AppendLine($"- {t.orderId} | {t.productName} (+{t.coinAmount} Coin / Rp {t.grossAmount:N0}) | [{stateTag}]");
                }
            }

            sb.AppendLine();
            sb.AppendLine("<b>Mutasi Coin (Top Up & Pembelian In-Game):</b>");
            if (res.ledger == null || res.ledger.Length == 0)
            {
                sb.AppendLine("- Belum ada mutasi Coin.");
            }
            else
            {
                int count = Mathf.Min(res.ledger.Length, 8);
                for (int i = 0; i < count; i++)
                {
                    CoinLedgerEntryDto e = res.ledger[i];
                    string sign = e.amount >= 0 ? "+" : "";
                    string label = FormatLedgerLabel(e.type);
                    sb.AppendLine($"- [{label}] {sign}{e.amount} Coin -> Saldo: {e.balanceAfter} ({e.description})");
                }
            }

            historyContentText.text = sb.ToString();
        });
    }

    private static string FormatLedgerLabel(string type)
    {
        if (type == "TOPUP") return "TOP UP";
        if (type == "SPEND_REVIVE") return "REVIVE";
        if (type == "SPEND_WOOD") return "BELI WOOD";
        if (type == "SPEND_BANDAGE") return "BELI BANDAGE";
        if (type == "SPEND_FOOD") return "BELI FOOD CAN";
        if (type == "SPEND_SHIELD") return "SHIELD ANTI-ZOMBIE";
        if (type == "SPEND_DURABILITY") return "DURABILITY";
        if (type == "REFUND") return "REFUND";
        return type;
    }

    private void RefreshCatalogLabels()
    {
        CoinPackageDto small = FindCoinPackage("coin_small");
        CoinPackageDto med = FindCoinPackage("coin_medium");
        CoinPackageDto large = FindCoinPackage("coin_large");
        CoinItemDto woodItem = FindCoinItem(PaymentProcessor.DurabilityOptionId);
        CoinItemDto rev = FindCoinItem(PaymentProcessor.ReviveOptionId);
        CoinItemDto bandage = FindCoinItem(BandagePackOptionId);
        CoinItemDto food = FindCoinItem(FoodCanPackOptionId);
        CoinItemDto shield = FindCoinItem(AntiZombieShieldOptionId);

        if (smallPackageLabel != null && small != null)
            smallPackageLabel.text = $"{small.name}\n+{small.coinAmount} Coin\nRp {small.priceIdr:N0}";
        if (mediumPackageLabel != null && med != null)
            mediumPackageLabel.text = $"{med.name}\n+{med.coinAmount} Coin\nRp {med.priceIdr:N0}";
        if (largePackageLabel != null && large != null)
            largePackageLabel.text = $"{large.name}\n+{large.coinAmount} Coin\nRp {large.priceIdr:N0}";

        if (coinDurabilityLabel != null && woodItem != null)
        {
            coinDurabilityLabel.text = woodItem.woodAmount > 0
                ? $"{woodItem.name} (+{woodItem.woodAmount} Wood)\n{woodItem.coinCost} Coin"
                : $"{woodItem.name}\n{woodItem.coinCost} Coin";
        }
        if (coinReviveLabel != null && rev != null)
            coinReviveLabel.text = $"{rev.name}\n{rev.coinCost} Coin";

        if (coinBandageLabel != null && bandage != null)
        {
            int amt = bandage.itemAmount > 0 ? bandage.itemAmount : 2;
            coinBandageLabel.text = $"{bandage.name} (+{amt})\n{bandage.coinCost} Coin";
        }
        if (coinFoodCanLabel != null && food != null)
        {
            int amt = food.itemAmount > 0 ? food.itemAmount : 2;
            coinFoodCanLabel.text = $"{food.name} (+{amt})\n{food.coinCost} Coin";
        }
        if (coinShieldLabel != null && shield != null)
        {
            int secs = shield.durationSeconds > 0f ? Mathf.RoundToInt(shield.durationSeconds) : 20;
            coinShieldLabel.text = $"{shield.name} ({secs}s)\n{shield.coinCost} Coin";
        }
    }

    private void SeedDefaultCatalogFallback()
    {
        coinPackages.Clear();
        coinPackages.Add(new CoinPackageDto { id = "coin_small", name = "Paket Coin Kecil", description = "Cocok untuk membeli paket Wood atau cadangan Coin.", coinAmount = 100, priceIdr = 5000 });
        coinPackages.Add(new CoinPackageDto { id = "coin_medium", name = "Paket Coin Menengah", description = "Cukup untuk 2x Revive atau kombinasi Revive + Beli Wood.", coinAmount = 250, priceIdr = 10000 });
        coinPackages.Add(new CoinPackageDto { id = "coin_large", name = "Paket Coin Besar", description = "Paket hemat untuk bertahan hidup lebih lama di kampus ITK.", coinAmount = 600, priceIdr = 20000 });

        coinItems.Clear();
        coinItems.Add(new CoinItemDto { id = PaymentProcessor.DurabilityOptionId, name = "Beli Wood", description = "Menambahkan +3 Wood langsung ke inventory Anda sebagai resource bertahan hidup.", coinCost = 50, woodAmount = 3, rewardType = "wood_resource" });
        coinItems.Add(new CoinItemDto { id = PaymentProcessor.ReviveOptionId, name = "Revive Karakter", description = "Menghidupkan kembali karakter saat Game Over (Health 60% & Hunger 60%).", coinCost = 100, rewardType = PaymentProcessor.ReviveOptionId });
        coinItems.Add(new CoinItemDto { id = BandagePackOptionId, name = "Beli Bandage", description = "Menambahkan +2 Bandage langsung ke inventory untuk memulihkan Health.", coinCost = 40, itemAmount = 2, rewardType = "bandage_item" });
        coinItems.Add(new CoinItemDto { id = FoodCanPackOptionId, name = "Beli Food Can", description = "Menambahkan +2 Food Can langsung ke inventory untuk memulihkan Hunger.", coinCost = 40, itemAmount = 2, rewardType = "food_item" });
        coinItems.Add(new CoinItemDto { id = AntiZombieShieldOptionId, name = "Shield Anti-Zombie", description = "Melindungi karakter dari serangan zombie selama 20 detik (kebal damage zombie sementara).", coinCost = 75, itemAmount = 1, durationSeconds = 20f, rewardType = "anti_zombie_shield" });
    }

    private CoinPackageDto FindCoinPackage(string packageId)
    {
        for (int i = 0; i < coinPackages.Count; i++)
        {
            if (coinPackages[i].id == packageId)
                return coinPackages[i];
        }
        return null;
    }

    private CoinItemDto FindCoinItem(string itemId)
    {
        for (int i = 0; i < coinItems.Count; i++)
        {
            if (coinItems[i].id == itemId)
                return coinItems[i];
        }
        return null;
    }

    private MidtransPaymentClient EnsureMidtransClient()
    {
        if (midtransClient == null)
            midtransClient = FindAnyObjectByType<MidtransPaymentClient>();

        if (midtransClient == null)
            midtransClient = gameObject.AddComponent<MidtransPaymentClient>();

        return midtransClient;
    }

    private void HideAllPanels()
    {
        if (checkoutModal != null)
            checkoutModal.SetActive(false);
        if (topUpConfirmModal != null)
            topUpConfirmModal.SetActive(false);
        if (historyPanel != null)
            historyPanel.SetActive(false);
        if (shopPanel != null)
            shopPanel.SetActive(false);
        if (topUpPanel != null)
            topUpPanel.SetActive(false);
    }

    private static void LockCursorForUI()
    {
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void StopMidtransPolling()
    {
        if (pollCoroutine != null)
        {
            StopCoroutine(pollCoroutine);
            pollCoroutine = null;
        }
    }

    private void ClearPendingOrderById(string orderId)
    {
        if (string.IsNullOrEmpty(orderId))
            return;

        string matchedPkg = null;
        foreach (KeyValuePair<string, string> pair in pendingOrdersByPackage)
        {
            if (pair.Value == orderId)
            {
                matchedPkg = pair.Key;
                break;
            }
        }

        if (!string.IsNullOrEmpty(matchedPkg))
        {
            pendingOrdersByPackage.Remove(matchedPkg);
            pendingUrlsByPackage.Remove(matchedPkg);
        }

        if (activeOrderId == orderId)
        {
            activeOrderId = string.Empty;
            activeRedirectUrl = string.Empty;
        }
    }

    private void HideLegacyWoodRepairButton()
    {
        if (shopPanel == null)
            return;

        bool hidRepairButton = false;
        Button[] buttons = shopPanel.GetComponentsInChildren<Button>(true);
        for (int b = 0; b < buttons.Length; b++)
        {
            Button btn = buttons[b];
            if (btn == null)
                continue;

            bool isWoodRepairBtn = false;
            int listenerCount = btn.onClick.GetPersistentEventCount();
            for (int i = 0; i < listenerCount; i++)
            {
                if (btn.onClick.GetPersistentMethodName(i) == nameof(SelectWoodRepairOption))
                {
                    isWoodRepairBtn = true;
                    break;
                }
            }

            if (!isWoodRepairBtn)
            {
                TMP_Text lbl = btn.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null && !string.IsNullOrEmpty(lbl.text) &&
                    lbl.text.IndexOf("Repair Durability", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    isWoodRepairBtn = true;
                }
            }

            if (isWoodRepairBtn)
            {
                btn.gameObject.SetActive(false);
                hidRepairButton = true;
            }
        }

        if (hidRepairButton)
        {
            CenterButtonAnchor(coinDurabilityLabel, 0.33f, 0.56f);
            CenterButtonAnchor(coinReviveLabel, 0.67f, 0.56f);

            if (statusBannerText != null &&
                !string.IsNullOrEmpty(statusBannerText.text) &&
                statusBannerText.text.IndexOf("resource Wood", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                statusBannerText.text = "Pilih layanan di atas untuk membeli dengan Coin.";
            }
        }
    }

    private static void CenterButtonAnchor(TMP_Text buttonLabel, float anchorX, float anchorY)
    {
        if (buttonLabel == null)
            return;

        Button parentBtn = buttonLabel.GetComponentInParent<Button>(true);
        if (parentBtn == null)
            return;

        RectTransform rt = parentBtn.GetComponent<RectTransform>();
        if (rt == null)
            return;

        rt.anchorMin = new Vector2(anchorX, anchorY);
        rt.anchorMax = new Vector2(anchorX, anchorY);
        rt.anchoredPosition = Vector2.zero;
    }

    private void EnsureExtraCoinShopButtons()
    {
        if (extraCoinButtonsCreated || shopPanel == null || coinDurabilityLabel == null)
            return;

        Button templateBtn = coinDurabilityLabel.GetComponentInParent<Button>(true);
        if (templateBtn == null || templateBtn.transform.parent == null)
            return;

        Transform cardTransform = templateBtn.transform.parent;
        RectTransform cardRt = cardTransform as RectTransform;
        if (cardRt != null && cardRt.sizeDelta.y < 610f)
        {
            cardRt.sizeDelta = new Vector2(cardRt.sizeDelta.x, 610f);
        }

        SetSiblingAnchorY(creditsText != null ? creditsText.rectTransform : null, 0.86f);
        SetSiblingAnchorY(statusBannerText != null ? statusBannerText.rectTransform : null, 0.22f);

        CenterButtonAnchorAndSize(coinDurabilityLabel, 0.33f, 0.69f, 240f, 104f);
        CenterButtonAnchorAndSize(coinReviveLabel, 0.67f, 0.69f, 240f, 104f);

        for (int i = 0; i < cardTransform.childCount; i++)
        {
            RectTransform childRt = cardTransform.GetChild(i) as RectTransform;
            if (childRt == null)
                continue;

            string childName = childRt.gameObject.name;
            if (childName == "OpenTopUpFromShopButton" ||
                childName == "HistoryButton" ||
                childName == "CloseShopButton")
            {
                SetSiblingAnchorY(childRt, 0.09f);
            }
        }

        coinBandageLabel = CreateExtraCoinShopButton(
            templateBtn,
            cardTransform,
            "Btn_coin_bandage",
            BandagePackOptionId,
            "B",
            new Vector2(0.19f, 0.45f),
            new Color(0.16f, 0.42f, 0.30f, 1f)
        );
        coinFoodCanLabel = CreateExtraCoinShopButton(
            templateBtn,
            cardTransform,
            "Btn_coin_food_can",
            FoodCanPackOptionId,
            "F",
            new Vector2(0.50f, 0.45f),
            new Color(0.54f, 0.36f, 0.14f, 1f)
        );
        coinShieldLabel = CreateExtraCoinShopButton(
            templateBtn,
            cardTransform,
            "Btn_coin_anti_zombie_shield",
            AntiZombieShieldOptionId,
            "S",
            new Vector2(0.81f, 0.45f),
            new Color(0.14f, 0.38f, 0.56f, 1f)
        );

        extraCoinButtonsCreated = true;
    }

    private TMP_Text CreateExtraCoinShopButton(
        Button templateBtn,
        Transform parent,
        string objectName,
        string itemId,
        string badgeLetter,
        Vector2 anchorPos,
        Color tintColor)
    {
        GameObject obj = Instantiate(templateBtn.gameObject, parent, false);
        obj.name = objectName;
        obj.SetActive(true);

        RectTransform rt = obj.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = anchorPos;
            rt.anchorMax = anchorPos;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(218f, 104f);
        }

        Image bg = obj.GetComponent<Image>();
        if (bg != null)
        {
            bg.color = tintColor;
        }

        Transform badgeTransform = obj.transform.Find("IconBadge_W");
        if (badgeTransform != null)
        {
            badgeTransform.gameObject.name = $"IconBadge_{badgeLetter}";
            TMP_Text badgeTmp = badgeTransform.GetComponentInChildren<TMP_Text>(true);
            if (badgeTmp != null)
            {
                badgeTmp.text = badgeLetter;
            }
        }

        Button btn = obj.GetComponent<Button>();
        if (btn != null)
        {
            // Mengganti instance onClick agar persistent listener tombol template (Beli Wood) tidak ikut terpanggil.
            btn.onClick = new Button.ButtonClickedEvent();
            string capturedId = itemId;
            btn.onClick.AddListener(() => SelectCoinItemForPurchase(capturedId));
        }

        Transform labelTransform = obj.transform.Find("Label");
        if (labelTransform != null)
        {
            TMP_Text namedLabel = labelTransform.GetComponent<TMP_Text>();
            if (namedLabel != null)
                return namedLabel;
        }

        return obj.GetComponentInChildren<TMP_Text>(true);
    }

    private static void CenterButtonAnchorAndSize(TMP_Text buttonLabel, float anchorX, float anchorY, float width, float height)
    {
        if (buttonLabel == null)
            return;

        Button parentBtn = buttonLabel.GetComponentInParent<Button>(true);
        if (parentBtn == null)
            return;

        RectTransform rt = parentBtn.GetComponent<RectTransform>();
        if (rt == null)
            return;

        rt.anchorMin = new Vector2(anchorX, anchorY);
        rt.anchorMax = new Vector2(anchorX, anchorY);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(width, height);
    }

    private static void SetSiblingAnchorY(RectTransform rt, float anchorY)
    {
        if (rt == null)
            return;

        rt.anchorMin = new Vector2(rt.anchorMin.x, anchorY);
        rt.anchorMax = new Vector2(rt.anchorMax.x, anchorY);
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 0f);
    }

    private bool IsCurrentlyGameOver()
    {
        bool managerOver = gameOverManager != null && gameOverManager.IsGameOver();
        bool statsOver = survivalStats != null && survivalStats.IsGameOver;
        return managerOver || statsOver;
    }

    private void SetStatus(string message)
    {
        if (statusBannerText != null)
            statusBannerText.text = message;

        Debug.Log("[CoinShop] " + message);
    }

    private void SetCheckoutStatus(string message)
    {
        if (checkoutStatusText != null)
            checkoutStatusText.text = message;
    }

    private void SetTopUpBanner(string message)
    {
        if (topUpBannerText != null)
            topUpBannerText.text = message;
    }

    private void SetTopUpConfirmStatus(string message)
    {
        if (topUpConfirmStatusText != null)
            topUpConfirmStatusText.text = message;
    }

    private static void SetButtonLabel(TMP_Text label, string text)
    {
        if (label != null)
            label.text = text;
    }

    private void RefreshUI()
    {
        string coinStr = isBalanceSynced ? $"{currentCoinBalance} Coin" : $"{currentCoinBalance} Coin (Sync...)";

        if (hudCoinBalanceText != null)
        {
            hudCoinBalanceText.text = isBalanceSynced ? $"{currentCoinBalance}" : "...";
        }

        if (creditsText != null)
        {
            int wood = inventoryManager != null ? inventoryManager.WoodCount : 0;
            int curDur = inventoryManager != null ? inventoryManager.CurrentWoodDurability : 0;
            int maxDur = inventoryManager != null ? inventoryManager.maxWoodDurability : 10;
            creditsText.text = $"Saldo Coin: {coinStr}   |   Wood Gameplay: {wood} (Durability: {curDur}/{maxDur})";
        }

        if (topUpBalanceText != null)
        {
            topUpBalanceText.text = $"Saldo Coin Akun Anda: {coinStr}";
        }

        if (gameOverManager != null && IsCurrentlyGameOver())
        {
            gameOverManager.RefreshReviveUI();
        }
    }
}
