
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameOverManager : MonoBehaviour
{
    [Header("Game Over UI")]
    public GameObject gameOverPanel;

    [Header("Wood & Coin Revive")]
    public ShopAndPaymentManager shopAndPaymentManager;
    public InventoryManager inventoryManager;
    public Button reviveWithWoodButton;
    public Button reviveWithMidtransButton;
    public Button topUpCoinFromGameOverButton;
    public TMP_Text reviveStatusText;

    private bool isGameOver = false;
    private bool isTimeLimitGameOver = false;

    public bool IsTimeLimitGameOver => isTimeLimitGameOver;

    void Start()
    {
        if (shopAndPaymentManager == null)
            shopAndPaymentManager = FindAnyObjectByType<ShopAndPaymentManager>();

        if (inventoryManager == null)
            inventoryManager = FindAnyObjectByType<InventoryManager>();
    }

    public void TriggerGameOver()
    {
        TriggerGameOverInternal(allowRevive: true, customReason: null);
    }

    public void TriggerTimeLimitGameOver(string reason = null)
    {
        string finalReason = string.IsNullOrEmpty(reason)
            ? "Batas waktu survival 5 hari telah berakhir! Kamu gagal menyelesaikan evakuasi."
            : reason;

        TriggerGameOverInternal(allowRevive: false, customReason: finalReason);
    }

    private void TriggerGameOverInternal(bool allowRevive, string customReason)
    {
        if (isGameOver) return;

        SurvivalCycleManager cycle = FindAnyObjectByType<SurvivalCycleManager>();
        if (cycle != null && cycle.GameCompleted) return;

        EvacuationEndingManager ending = FindAnyObjectByType<EvacuationEndingManager>();
        if (ending != null && ending.IsEndingActive) return;

        isGameOver = true;
        isTimeLimitGameOver = !allowRevive;

        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(true);
        }

        if (allowRevive)
        {
            RefreshReviveUI();
        }
        else
        {
            if (reviveWithWoodButton != null)
                reviveWithWoodButton.interactable = false;
            if (reviveWithMidtransButton != null)
                reviveWithMidtransButton.interactable = false;
            if (topUpCoinFromGameOverButton != null)
                topUpCoinFromGameOverButton.interactable = false;
            if (reviveStatusText != null)
                reviveStatusText.text = customReason;
        }

        Time.timeScale = 0f;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Debug.Log(allowRevive ? "GAME OVER!" : $"GAME OVER! ({customReason})");
    }

    public void ReviveWithWood()
    {
        if (!isGameOver || isTimeLimitGameOver) return;

        if (shopAndPaymentManager == null)
            shopAndPaymentManager = FindAnyObjectByType<ShopAndPaymentManager>();

        if (shopAndPaymentManager != null)
        {
            if (!shopAndPaymentManager.TryReviveWithWoodDirect(out string message) && reviveStatusText != null)
            {
                reviveStatusText.text = message;
            }
            return;
        }

        if (inventoryManager == null)
            inventoryManager = FindAnyObjectByType<InventoryManager>();

        SurvivalStats stats = FindAnyObjectByType<SurvivalStats>();
        if (inventoryManager != null && stats != null && inventoryManager.ConsumeWood(2))
        {
            stats.Revive(0.6f, 0.6f);
        }
        else if (reviveStatusText != null)
        {
            int wood = inventoryManager != null ? inventoryManager.WoodCount : 0;
            reviveStatusText.text = $"Wood tidak cukup untuk Revive (butuh 2 Wood, tersedia {wood}).";
        }
    }

    public void ReviveWithMidtrans()
    {
        if (!isGameOver || isTimeLimitGameOver) return;

        if (shopAndPaymentManager == null)
            shopAndPaymentManager = FindAnyObjectByType<ShopAndPaymentManager>();

        if (shopAndPaymentManager == null)
        {
            if (reviveStatusText != null)
                reviveStatusText.text = "ShopAndPaymentManager belum tersedia.";
            return;
        }

        if (shopAndPaymentManager.IsSpendInFlight)
            return;

        int cost = shopAndPaymentManager.ReviveCoinCost;
        if (shopAndPaymentManager.CurrentCoinBalance < cost)
        {
            if (reviveStatusText != null)
            {
                reviveStatusText.text = $"Saldo Coin kurang ({shopAndPaymentManager.CurrentCoinBalance}/{cost} Coin). Klik 'Top Up Coin' untuk mengisi saldo.";
            }
            return;
        }

        if (reviveWithMidtransButton != null)
            reviveWithMidtransButton.interactable = false;

        if (reviveStatusText != null)
            reviveStatusText.text = $"Memproses Revive ({cost} Coin) di backend...";

        shopAndPaymentManager.TryReviveWithCoinDirect((ok, msg) =>
        {
            if (!ok)
            {
                if (reviveStatusText != null)
                    reviveStatusText.text = msg;
                RefreshReviveUI();
            }
        });
    }

    public void OpenTopUpCoin()
    {
        if (!isGameOver || isTimeLimitGameOver) return;

        if (shopAndPaymentManager == null)
            shopAndPaymentManager = FindAnyObjectByType<ShopAndPaymentManager>();

        if (shopAndPaymentManager != null)
        {
            shopAndPaymentManager.OpenTopUpFromGameOver();
        }
    }

    public void RefreshReviveUI()
    {
        if (inventoryManager == null)
            inventoryManager = FindAnyObjectByType<InventoryManager>();

        if (shopAndPaymentManager == null)
            shopAndPaymentManager = FindAnyObjectByType<ShopAndPaymentManager>();

        int wood = inventoryManager != null ? inventoryManager.WoodCount : 0;
        bool canReviveWithWood = wood >= 2;

        int coins = shopAndPaymentManager != null ? shopAndPaymentManager.CurrentCoinBalance : 0;
        int coinCost = shopAndPaymentManager != null ? shopAndPaymentManager.ReviveCoinCost : 100;
        bool canReviveWithCoin = shopAndPaymentManager != null && coins >= coinCost;

        if (reviveWithWoodButton != null)
            reviveWithWoodButton.interactable = canReviveWithWood;

        if (reviveWithMidtransButton != null)
            reviveWithMidtransButton.interactable = canReviveWithCoin;

        if (topUpCoinFromGameOverButton != null)
            topUpCoinFromGameOverButton.interactable = shopAndPaymentManager != null;

        if (reviveStatusText != null)
        {
            reviveStatusText.text = canReviveWithCoin
                ? $"Saldo Coin: {coins} Coin (Revive: {coinCost} Coin)  |  Wood: {wood}/2"
                : $"Saldo Coin: {coins}/{coinCost} Coin (Kurang) — Klik 'Top Up Coin' atau pakai 2 Wood ({wood}/2)";
        }
    }

    public bool IsGameOver()
    {
        return isGameOver;
    }

    public void ResetGameOver()
    {
        isGameOver = false;
        isTimeLimitGameOver = false;

        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(false);
        }

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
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

        Debug.Log("Returning to Main Menu...");

        SceneManager.LoadScene(0);
    }
}
