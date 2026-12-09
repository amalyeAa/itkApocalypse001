using System.Collections.Generic;
using System.Text;
using ITKApocalypse.Payment;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.UI;

[InitializeOnLoad]
public static class ITKApocalypseSetupTool
{
    private const string MainMenuScenePath = "Assets/Scenes/MainMenuu.unity";

    static ITKApocalypseSetupTool()
    {
        if (string.IsNullOrEmpty(SessionState.GetString("ITK_EndingPreview_PendingMode", string.Empty)))
        {
            SetPlayModeStartSceneToMainMenu();
        }
    }

    [MenuItem("Tools/ITK Apocalypse/Always Play From Main Menu")]
    public static void SetPlayModeStartSceneToMainMenu()
    {
        SceneAsset mainMenuScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuScenePath);
        if (mainMenuScene != null)
        {
            EditorSceneManager.playModeStartScene = mainMenuScene;
        }
    }

    [MenuItem("Tools/ITK Apocalypse/Play From Current Scene")]
    public static void ClearPlayModeStartScene()
    {
        EditorSceneManager.playModeStartScene = null;
    }
    [MenuItem("Tools/ITK Apocalypse/Setup Day 1 (Transition, Ending & Shop UI)")]
    public static void SetupDay1Systems()
    {
        SurvivalCycleManager cycleManager = Object.FindAnyObjectByType<SurvivalCycleManager>();
        SurvivalStats survivalStats = Object.FindAnyObjectByType<SurvivalStats>();

        Canvas rootCanvas = EnsureOverlayCanvas("ITK_Day1_OverlayCanvas");

        // 1. Transition Fade Overlay
        CanvasGroup fadeGroup = CreateTransitionFade(rootCanvas.transform, out TMP_Text bannerText);
        BuildingTransition[] transitions = Object.FindObjectsByType<BuildingTransition>();
        foreach (BuildingTransition transition in transitions)
        {
            Undo.RecordObject(transition, "Link Transition Fade UI");
            transition.transitionFadeCanvas = fadeGroup;
            transition.transitionBannerText = bannerText;
            EditorUtility.SetDirty(transition);
        }

        // 2. Evacuation Ending Manager & UI
        EvacuationEndingManager endingManager = CreateOrGetEndingUI(rootCanvas.transform, survivalStats);
        if (cycleManager != null)
        {
            Undo.RecordObject(cycleManager, "Link EvacuationEndingManager");
            cycleManager.evacuationEndingManager = endingManager;
            EditorUtility.SetDirty(cycleManager);
        }

        // 3. Shop & Payment Manager & UI (Wood-Only)
        ShopAndPaymentManager shopManager = CreateOrGetShopUI(rootCanvas.transform, endingManager);

        // 4. Wire Wood Revive UI on GameOverPanel if present
        SetupGameOverWoodRevive(shopManager);

        // 5. Survival Guide UI (MainMap)
        CreateOrGetSurvivalGuideUI(rootCanvas.transform, isMainMenu: false);

        // 6. Apply unified White-Red-Black theme across the whole scene (HUD, Pause, GameOver, etc.)
        ITKUIThemeTool.ApplyThemeSilent();

        Debug.Log("[ITKApocalypseSetupTool] Setup Day 1 selesai! Silakan atur posisi NextBuildingSpawnPoint pada tiap BuildingTransition.");
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Setup Day 1",
            "Seluruh UI & Manager (HUD, Transisi Gedung, Ending Evakuasi, Wood Payment, Game Over Revive, Pause Menu, dan Survival Guide [H]) berhasil diperbarui dengan tema Putih-Merah-Hitam!\n\n" +
            "Tekan [B] untuk menu Wood Durability / Revive, dan tekan [H] (atau lewat Pause Menu) untuk membuka Survival Guide.\n" +
            "Jangan lupa tekan Ctrl + S untuk menyimpan scene!",
            "OK"
        );
    }

    [MenuItem("Tools/ITK Apocalypse/Setup Survival Guide UI (Current Scene)")]
    public static void SetupSurvivalGuideCurrentScene()
    {
        MainMenuManager mainMenu = Object.FindAnyObjectByType<MainMenuManager>();
        bool isMainMenu = mainMenu != null;

        Canvas targetCanvas = isMainMenu
            ? Object.FindAnyObjectByType<Canvas>()
            : EnsureOverlayCanvas("ITK_Day1_OverlayCanvas");

        if (targetCanvas == null)
        {
            targetCanvas = EnsureOverlayCanvas("SurvivalGuideCanvas");
        }

        SurvivalGuideUI guide = CreateOrGetSurvivalGuideUI(targetCanvas.transform, isMainMenu);
        ITKUIThemeTool.ApplyThemeSilent();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        string modeLabel = isMainMenu ? "Main Menu (tombol di MainMenuPanel)" : "Gameplay (tombol [H] & Pause Menu)";
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Survival Guide",
            $"Survival Guide UI & tema Putih-Merah-Hitam berhasil dipasang untuk scene ini ({modeLabel})!\n\nTekan Ctrl + S untuk menyimpan scene.",
            "OK"
        );

        if (guide != null)
            Selection.activeGameObject = guide.gameObject;
    }

    private static SurvivalGuideUI CreateOrGetSurvivalGuideUI(Transform canvasTransform, bool isMainMenu)
    {
        SurvivalGuideUI guide = Object.FindAnyObjectByType<SurvivalGuideUI>();
        if (guide == null)
        {
            GameObject go = new GameObject("SurvivalGuideManager");
            Undo.RegisterCreatedObjectUndo(go, "Create SurvivalGuideManager");
            guide = go.AddComponent<SurvivalGuideUI>();
        }

        Transform oldPanel = canvasTransform.Find("SurvivalGuidePanel");
        if (oldPanel != null)
        {
            Undo.DestroyObjectImmediate(oldPanel.gameObject);
        }

        // Dimmed warm backdrop + large white card with crimson header bar
        GameObject backdrop = CreatePanel("SurvivalGuidePanel", canvasTransform, ITKUIThemeTool.BackdropDim);
        Undo.RegisterCreatedObjectUndo(backdrop, "Create SurvivalGuidePanel");

        GameObject card = CreatePanel("GuideCard", backdrop.transform, ITKUIThemeTool.PanelWhite);
        SetAnchoredRect(card.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(840f, 560f));
        ITKUIThemeTool.StyleWhiteCard(card, ITKUIThemeTool.PanelWhite, 3f);

        GameObject headerBar = CreateHeaderBar("HeaderBar", card.transform, 64f);
        TMP_Text title = CreateTMPText("GuideTitleText", headerBar.transform, SurvivalGuideUI.GuideTitle, 26f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        title.fontStyle = FontStyles.Bold;
        StretchRect(title.rectTransform, new Vector2(20f, 6f), new Vector2(-20f, -6f));

        // Scrollable compact body (RectMask2D + VerticalLayoutGroup on Content so ScrollRect height computes accurately)
        GameObject scrollGo = new GameObject("GuideScrollView", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        scrollGo.transform.SetParent(card.transform, false);
        RectTransform scrollRectTransform = scrollGo.GetComponent<RectTransform>();
        scrollRectTransform.anchorMin = new Vector2(0f, 0f);
        scrollRectTransform.anchorMax = new Vector2(1f, 1f);
        scrollRectTransform.offsetMin = new Vector2(28f, 84f);
        scrollRectTransform.offsetMax = new Vector2(-28f, -78f);
        scrollGo.GetComponent<Image>().color = ITKUIThemeTool.PanelWhiteSubtle;

        GameObject contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(scrollGo.transform, false);
        RectTransform contentRect = contentGo.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 0f);

        VerticalLayoutGroup contentLayout = contentGo.GetComponent<VerticalLayoutGroup>();
        contentLayout.padding = new RectOffset(22, 22, 16, 16);
        contentLayout.childAlignment = TextAnchor.UpperLeft;
        contentLayout.childControlWidth = true;
        contentLayout.childControlHeight = true;
        contentLayout.childForceExpandWidth = true;
        contentLayout.childForceExpandHeight = false;

        ContentSizeFitter fitter = contentGo.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        TMP_Text body = CreateTMPText("GuideBodyText", contentGo.transform, SurvivalGuideUI.GuideBody, 19f, TextAlignmentOptions.TopLeft, ITKUIThemeTool.TextBlack);
        body.textWrappingMode = TextWrappingModes.Normal;
        LayoutElement bodyLayout = body.gameObject.AddComponent<LayoutElement>();
        bodyLayout.flexibleWidth = 1f;

        ScrollRect scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.viewport = scrollRectTransform;
        scroll.content = contentRect;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 35f;

        string closeLabel = isMainMenu ? "Tutup" : "Tutup [H]";
        Button closeBtn = CreateButton("CloseGuideButton", card.transform, closeLabel, new Vector2(0.5f, 0.08f), new Vector2(220f, 50f), 21f);
        BindButton(closeBtn, guide.CloseGuide);

        backdrop.SetActive(false);

        Undo.RecordObject(guide, "Wire SurvivalGuideUI");
        guide.guidePanel = backdrop;
        guide.titleText = title;
        guide.contentText = body;
        guide.allowHotkeyToggle = !isMainMenu;
        guide.pauseGameWhenOpen = !isMainMenu;
        guide.ApplyDefaultText();
        EditorUtility.SetDirty(guide);

        if (isMainMenu)
        {
            GameObject menuPanel = GameObject.Find("MainMenuPanel");
            Transform buttonParent = menuPanel != null ? menuPanel.transform : canvasTransform;
            Transform oldBtn = buttonParent.Find("SurvivalGuideButton");
            if (oldBtn != null)
                Undo.DestroyObjectImmediate(oldBtn.gameObject);

            Button openBtn = CreateButton("SurvivalGuideButton", buttonParent, "Survival Guide", new Vector2(0f, 0.5f), new Vector2(480f, 68f), 30f);
            RectTransform guideBtnRect = openBtn.GetComponent<RectTransform>();
            guideBtnRect.pivot = new Vector2(0f, 0.5f);
            guideBtnRect.anchoredPosition = new Vector2(70f, -70f);
            Undo.RegisterCreatedObjectUndo(openBtn.gameObject, "Create SurvivalGuideButton");
            BindButton(openBtn, guide.OpenGuide);
        }
        else
        {
            PauseMenu pauseMenu = Object.FindAnyObjectByType<PauseMenu>();
            if (pauseMenu != null)
            {
                Undo.RecordObject(pauseMenu, "Link SurvivalGuideUI to PauseMenu");
                pauseMenu.survivalGuideUI = guide;
                EditorUtility.SetDirty(pauseMenu);

                if (pauseMenu.pausePanel != null && pauseMenu.pausePanel.transform.Find("SurvivalGuideButton") == null)
                {
                    Button openBtn = CreateButton("SurvivalGuideButton", pauseMenu.pausePanel.transform, "Survival Guide [H]", new Vector2(0.5f, 0.5f), new Vector2(280f, 56f), 24f);
                    openBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -108f);
                    Undo.RegisterCreatedObjectUndo(openBtn.gameObject, "Create Pause SurvivalGuideButton");
                    BindButton(openBtn, guide.OpenGuide);
                }
            }
        }

        return guide;
    }

    private static Canvas EnsureOverlayCanvas(string name)
    {
        GameObject existing = GameObject.Find(name);
        if (existing != null)
        {
            Canvas existingCanvas = existing.GetComponent<Canvas>();
            if (existingCanvas != null)
                return existingCanvas;
        }

        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(go, "Create Overlay Canvas");

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        return canvas;
    }

    private static CanvasGroup CreateTransitionFade(Transform parent, out TMP_Text bannerText)
    {
        Transform existing = parent.Find("TransitionFadePanel");
        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing.gameObject);
        }

        GameObject panel = CreatePanel("TransitionFadePanel", parent, new Color(0.05f, 0.01f, 0.01f, 1f));
        CanvasGroup cg = panel.AddComponent<CanvasGroup>();
        cg.alpha = 0f;

        bannerText = CreateTMPText("TransitionBannerText", panel.transform, "Berpindah Gedung...", 36f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        bannerText.fontStyle = FontStyles.Bold;
        StretchRect(bannerText.rectTransform, new Vector2(120f, 120f), new Vector2(-120f, -120f));

        panel.SetActive(false);
        return cg;
    }

    private static EvacuationEndingManager CreateOrGetEndingUI(Transform parent, SurvivalStats survivalStats)
    {
        EvacuationEndingManager manager = Object.FindAnyObjectByType<EvacuationEndingManager>();
        if (manager == null)
        {
            GameObject go = new GameObject("EvacuationEndingManager");
            Undo.RegisterCreatedObjectUndo(go, "Create EvacuationEndingManager");
            manager = go.AddComponent<EvacuationEndingManager>();
        }

        Transform existing = parent.Find("EvacuationEndingPanel");
        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing.gameObject);
        }

        GameObject panel = CreatePanel("EvacuationEndingPanel", parent, ITKUIThemeTool.BackdropDim);
        CanvasGroup cg = panel.AddComponent<CanvasGroup>();

        GameObject card = CreatePanel("EndingCard", panel.transform, ITKUIThemeTool.PanelWhite);
        SetAnchoredRect(card.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(840f, 520f));
        ITKUIThemeTool.StyleWhiteCard(card, ITKUIThemeTool.PanelWhite, 3f);

        GameObject headerBar = CreateHeaderBar("HeaderBar", card.transform, 66f);
        TMP_Text title = CreateTMPText("EndingTitleText", headerBar.transform, "EVAKUASI BERHASIL", 28f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        title.fontStyle = FontStyles.Bold;
        StretchRect(title.rectTransform, new Vector2(20f, 6f), new Vector2(-20f, -6f));

        TMP_Text body = CreateTMPText("EndingBodyText", card.transform, "", 21f, TextAlignmentOptions.Center, ITKUIThemeTool.TextBlack);
        body.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(body.rectTransform, new Vector2(0.5f, 0.62f), new Vector2(740f, 150f));

        TMP_Text stats = CreateTMPText("EndingStatsText", card.transform, "", 20f, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
        stats.fontStyle = FontStyles.Bold;
        stats.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(stats.rectTransform, new Vector2(0.5f, 0.36f), new Vector2(720f, 120f));

        Button nextBtn = CreateButton("NextSlideButton", card.transform, "Lanjut >>", new Vector2(0.5f, 0.14f), new Vector2(230f, 52f), 21f);
        BindButton(nextBtn, manager.NextSlide);

        GameObject actions = new GameObject("FinalActionsContainer", typeof(RectTransform));
        actions.transform.SetParent(card.transform, false);
        SetAnchoredRect(actions.GetComponent<RectTransform>(), new Vector2(0.5f, 0.14f), new Vector2(540f, 68f));

        Button restartBtn = CreateButton("RestartButton", actions.transform, "Main Lagi", new Vector2(0.25f, 0.5f), new Vector2(230f, 52f), 21f);
        BindButton(restartBtn, manager.RestartGame);

        Button menuBtn = CreateSecondaryButton("MainMenuButton", actions.transform, "Main Menu", new Vector2(0.75f, 0.5f), new Vector2(230f, 52f), 21f);
        BindButton(menuBtn, manager.BackToMainMenu);

        manager.endingPanel = panel;
        manager.endingCanvasGroup = cg;
        manager.narrativeTitleText = title;
        manager.narrativeBodyText = body;
        manager.summaryStatsText = stats;
        manager.nextSlideButton = nextBtn.gameObject;
        manager.finalActionsContainer = actions;

        manager.survivalStats = survivalStats;
        manager.mainCamera = Camera.main;
        panel.SetActive(false);
        EditorUtility.SetDirty(manager);
        return manager;
    }

    private static ShopAndPaymentManager CreateOrGetShopUI(Transform parent, EvacuationEndingManager endingManager)
    {
        ShopAndPaymentManager shopManager = Object.FindAnyObjectByType<ShopAndPaymentManager>();
        if (shopManager == null)
        {
            GameObject go = new GameObject("ShopAndPaymentManager");
            Undo.RegisterCreatedObjectUndo(go, "Create ShopAndPaymentManager");
            shopManager = go.AddComponent<ShopAndPaymentManager>();
        }

        MidtransPaymentClient midtransClient = shopManager.GetComponent<MidtransPaymentClient>();
        if (midtransClient == null)
            midtransClient = Object.FindAnyObjectByType<MidtransPaymentClient>();
        if (midtransClient == null)
            midtransClient = Undo.AddComponent<MidtransPaymentClient>(shopManager.gameObject);

        // 1. HUD Coin Panel (Top-Right)
        Transform existingHudCoin = parent.Find("HudCoinPanel");
        if (existingHudCoin != null)
            Undo.DestroyObjectImmediate(existingHudCoin.gameObject);

        GameObject hudCoinPanel = CreatePanel("HudCoinPanel", parent, ITKUIThemeTool.PanelWhite);
        RectTransform hudCoinRect = hudCoinPanel.GetComponent<RectTransform>();
        hudCoinRect.anchorMin = new Vector2(1f, 1f);
        hudCoinRect.anchorMax = new Vector2(1f, 1f);
        hudCoinRect.pivot = new Vector2(1f, 1f);
        hudCoinRect.anchoredPosition = new Vector2(-252f, -16f);
        hudCoinRect.sizeDelta = new Vector2(264f, 52f);
        ITKUIThemeTool.StyleWhiteCard(hudCoinPanel, ITKUIThemeTool.PanelWhite, 2.5f);

        GameObject coinBadge = CreatePanel("CoinIconBadge", hudCoinPanel.transform, ITKUIThemeTool.CrimsonRed);
        RectTransform badgeRect = coinBadge.GetComponent<RectTransform>();
        badgeRect.anchorMin = new Vector2(0f, 0.5f);
        badgeRect.anchorMax = new Vector2(0f, 0.5f);
        badgeRect.pivot = new Vector2(0f, 0.5f);
        badgeRect.anchoredPosition = new Vector2(10f, 0f);
        badgeRect.sizeDelta = new Vector2(34f, 34f);

        TMP_Text badgeTxt = CreateTMPText("CoinBadgeLetter", coinBadge.transform, "C", 20f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        badgeTxt.fontStyle = FontStyles.Bold;
        StretchRect(badgeTxt.rectTransform, Vector2.zero, Vector2.zero);

        TMP_Text hudCoinBalance = CreateTMPText("HudCoinBalanceText", hudCoinPanel.transform, "0", 21f, TextAlignmentOptions.Left, ITKUIThemeTool.TextBlack);
        hudCoinBalance.fontStyle = FontStyles.Bold;
        hudCoinBalance.enableAutoSizing = true;
        hudCoinBalance.fontSizeMin = 14f;
        hudCoinBalance.fontSizeMax = 21f;
        hudCoinBalance.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform balRect = hudCoinBalance.rectTransform;
        balRect.anchorMin = new Vector2(0f, 0.5f);
        balRect.anchorMax = new Vector2(0f, 0.5f);
        balRect.pivot = new Vector2(0f, 0.5f);
        balRect.anchoredPosition = new Vector2(52f, 0f);
        balRect.sizeDelta = new Vector2(96f, 36f);

        Button hudTopUpBtn = CreateButton("HudTopUpButton", hudCoinPanel.transform, "Top Up", new Vector2(1f, 0.5f), new Vector2(100f, 36f), 16f);
        RectTransform topUpBtnRect = hudTopUpBtn.GetComponent<RectTransform>();
        topUpBtnRect.pivot = new Vector2(1f, 0.5f);
        topUpBtnRect.anchoredPosition = new Vector2(-10f, 0f);
        TMP_Text topUpBtnLabel = hudTopUpBtn.GetComponentInChildren<TMP_Text>(true);
        if (topUpBtnLabel != null)
        {
            StretchRect(topUpBtnLabel.rectTransform, new Vector2(8f, 4f), new Vector2(-8f, -4f));
            topUpBtnLabel.enableAutoSizing = true;
            topUpBtnLabel.fontSizeMin = 13f;
            topUpBtnLabel.fontSizeMax = 17f;
            topUpBtnLabel.textWrappingMode = TextWrappingModes.NoWrap;
        }
        UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(hudTopUpBtn.onClick, shopManager.OpenTopUpPanel, false);

        // 2. Panel 1: Pembelian Dalam Game (Coin & Wood Only, Tanpa Rupiah / Midtrans)
        Transform existingShop = parent.Find("ShopAndPaymentPanel");
        if (existingShop != null)
            Undo.DestroyObjectImmediate(existingShop.gameObject);

        GameObject shopPanel = CreatePanel("ShopAndPaymentPanel", parent, ITKUIThemeTool.BackdropDim);
        GameObject shopCard = CreatePanel("ShopCard", shopPanel.transform, ITKUIThemeTool.PanelWhite);
        SetAnchoredRect(shopCard.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(760f, 500f));
        ITKUIThemeTool.StyleWhiteCard(shopCard, ITKUIThemeTool.PanelWhite, 3f);

        GameObject shopHeaderBar = CreateHeaderBar("HeaderBar", shopCard.transform, 60f);
        TMP_Text shopHeader = CreateTMPText("ShopHeader", shopHeaderBar.transform, "PEMBELIAN DALAM GAME [B]", 24f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        shopHeader.fontStyle = FontStyles.Bold;
        StretchRect(shopHeader.rectTransform, new Vector2(20f, 6f), new Vector2(-20f, -6f));

        TMP_Text credits = CreateTMPText("CreditsText", shopCard.transform, "Saldo Coin: 0 Coin   |   Wood Gameplay: 0 (Durability: 0/10)", 19f, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
        credits.fontStyle = FontStyles.Bold;
        SetAnchoredRect(credits.rectTransform, new Vector2(0.5f, 0.80f), new Vector2(700f, 36f));

        TMP_Text durLbl = CreateCoinSpendButton(shopCard.transform, shopManager, "wood_durability", "Beli Wood (+3 Wood)\n50 Coin", new Vector2(0.33f, 0.56f), "W");
        TMP_Text revLbl = CreateCoinSpendButton(shopCard.transform, shopManager, "wood_revive", "Revive Karakter\n100 Coin", new Vector2(0.67f, 0.56f), "R");

        TMP_Text status = CreateTMPText("StatusBannerText", shopCard.transform, "Pilih layanan di atas untuk membeli dengan Coin.", 17f, TextAlignmentOptions.Center, ITKUIThemeTool.TextBlack);
        status.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(status.rectTransform, new Vector2(0.5f, 0.28f), new Vector2(680f, 56f));

        Button openTopUpBtn = CreateButton("OpenTopUpFromShopButton", shopCard.transform, "Top Up Coin", new Vector2(0.22f, 0.11f), new Vector2(190f, 44f), 18f);
        BindButton(openTopUpBtn, shopManager.OpenTopUpFromPurchase);

        Button historyBtn = CreateSecondaryButton("HistoryButton", shopCard.transform, "Riwayat", new Vector2(0.50f, 0.11f), new Vector2(190f, 44f), 18f);
        BindButton(historyBtn, shopManager.ToggleHistoryPanel);

        Button closeBtn = CreateSecondaryButton("CloseShopButton", shopCard.transform, "Tutup [B]", new Vector2(0.78f, 0.11f), new Vector2(190f, 44f), 18f);
        BindButton(closeBtn, shopManager.CloseShop);

        // Purchase Confirmation Modal
        GameObject purchaseModal = CreatePanel("CheckoutModal", shopPanel.transform, ITKUIThemeTool.PanelWhite);
        SetAnchoredRect(purchaseModal.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(640f, 400f));
        ITKUIThemeTool.StyleWhiteCard(purchaseModal, ITKUIThemeTool.PanelWhite, 3.5f);

        GameObject modalHeader = CreateHeaderBar("ModalHeaderBar", purchaseModal.transform, 54f);
        TMP_Text cTitle = CreateTMPText("CheckoutTitle", modalHeader.transform, "Konfirmasi Pembelian", 22f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        cTitle.fontStyle = FontStyles.Bold;
        StretchRect(cTitle.rectTransform, new Vector2(18f, 6f), new Vector2(-18f, -6f));

        TMP_Text cDesc = CreateTMPText("CheckoutDesc", purchaseModal.transform, "", 17f, TextAlignmentOptions.Center, ITKUIThemeTool.TextBlack);
        cDesc.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(cDesc.rectTransform, new Vector2(0.5f, 0.71f), new Vector2(560f, 60f));

        TMP_Text cPrice = CreateTMPText("CheckoutPrice", purchaseModal.transform, "", 19f, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
        cPrice.fontStyle = FontStyles.Bold;
        SetAnchoredRect(cPrice.rectTransform, new Vector2(0.5f, 0.56f), new Vector2(560f, 36f));

        TMP_Text cStatus = CreateTMPText("CheckoutStatusText", purchaseModal.transform, "", 16f, TextAlignmentOptions.Center, ITKUIThemeTool.TextBlack);
        cStatus.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(cStatus.rectTransform, new Vector2(0.5f, 0.40f), new Vector2(560f, 66f));

        Button confirmCoinBtn = CreateButton("ConfirmCoinBuyButton", purchaseModal.transform, "Beli (50 Coin)", new Vector2(0.22f, 0.16f), new Vector2(175f, 46f), 17f);
        BindButton(confirmCoinBtn, shopManager.ConfirmCoinPurchase);

        Button goToTopUpBtn = CreateButton("GoToTopUpFromPurchaseButton", purchaseModal.transform, "Top Up Coin", new Vector2(0.50f, 0.16f), new Vector2(170f, 46f), 17f);
        BindButton(goToTopUpBtn, shopManager.OpenTopUpFromPurchase);

        Button cancelPurchaseBtn = CreateSecondaryButton("CancelCheckoutButton", purchaseModal.transform, "Batal", new Vector2(0.78f, 0.16f), new Vector2(160f, 46f), 17f);
        BindButton(cancelPurchaseBtn, shopManager.CancelPurchaseModal);

        // 3. Panel 2: Top Up Coin Panel (Rupiah & Midtrans Sandbox Only)
        Transform existingTopUp = parent.Find("TopUpCoinPanel");
        if (existingTopUp != null)
            Undo.DestroyObjectImmediate(existingTopUp.gameObject);

        GameObject topUpPanel = CreatePanel("TopUpCoinPanel", parent, ITKUIThemeTool.BackdropDim);
        GameObject topUpCard = CreatePanel("TopUpCard", topUpPanel.transform, ITKUIThemeTool.PanelWhite);
        SetAnchoredRect(topUpCard.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(780f, 500f));
        ITKUIThemeTool.StyleWhiteCard(topUpCard, ITKUIThemeTool.PanelWhite, 3.5f);

        GameObject topUpHeaderBar = CreateHeaderBar("TopUpHeaderBar", topUpCard.transform, 60f);
        TMP_Text topUpHeader = CreateTMPText("TopUpHeader", topUpHeaderBar.transform, "TOP UP COIN (MIDTRANS SANDBOX)", 23f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        topUpHeader.fontStyle = FontStyles.Bold;
        StretchRect(topUpHeader.rectTransform, new Vector2(20f, 6f), new Vector2(-20f, -6f));

        TMP_Text topUpBalance = CreateTMPText("TopUpBalanceText", topUpCard.transform, "Saldo Coin Akun Anda: 0 Coin", 20f, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
        topUpBalance.fontStyle = FontStyles.Bold;
        SetAnchoredRect(topUpBalance.rectTransform, new Vector2(0.5f, 0.80f), new Vector2(700f, 36f));

        TMP_Text smallLbl = CreateCoinPackageButton(topUpCard.transform, shopManager, "coin_small", "Paket Coin Kecil\n+100 Coin\nRp 5.000", new Vector2(0.19f, 0.54f));
        TMP_Text medLbl = CreateCoinPackageButton(topUpCard.transform, shopManager, "coin_medium", "Paket Coin Menengah\n+250 Coin\nRp 10.000", new Vector2(0.50f, 0.54f));
        TMP_Text largeLbl = CreateCoinPackageButton(topUpCard.transform, shopManager, "coin_large", "Paket Coin Besar\n+600 Coin\nRp 20.000", new Vector2(0.81f, 0.54f));

        TMP_Text topUpBanner = CreateTMPText("TopUpBannerText", topUpCard.transform, "Pilih paket Coin di atas untuk membayar dengan Rupiah via Midtrans Sandbox.", 17f, TextAlignmentOptions.Center, ITKUIThemeTool.TextBlack);
        topUpBanner.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(topUpBanner.rectTransform, new Vector2(0.5f, 0.25f), new Vector2(700f, 52f));

        Button goToShopBtn = CreateSecondaryButton("GoToShopFromTopUpButton", topUpCard.transform, "Toko Item [B]", new Vector2(0.22f, 0.10f), new Vector2(190f, 44f), 18f);
        UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(goToShopBtn.onClick, shopManager.OpenPurchaseShop, false);

        Button topUpHistoryBtn = CreateSecondaryButton("TopUpHistoryButton", topUpCard.transform, "Riwayat", new Vector2(0.50f, 0.10f), new Vector2(190f, 44f), 18f);
        BindButton(topUpHistoryBtn, shopManager.ToggleHistoryPanel);

        Button closeTopUpBtn = CreateSecondaryButton("CloseTopUpButton", topUpCard.transform, "Tutup", new Vector2(0.78f, 0.10f), new Vector2(190f, 44f), 18f);
        BindButton(closeTopUpBtn, shopManager.CloseShop);

        // Top Up Confirmation Modal (Midtrans)
        GameObject topUpModal = CreatePanel("TopUpConfirmModal", topUpPanel.transform, ITKUIThemeTool.PanelWhite);
        SetAnchoredRect(topUpModal.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(660f, 430f));
        ITKUIThemeTool.StyleWhiteCard(topUpModal, ITKUIThemeTool.PanelWhite, 3.5f);

        GameObject topUpModalHeader = CreateHeaderBar("TopUpModalHeaderBar", topUpModal.transform, 54f);
        TMP_Text tuTitle = CreateTMPText("TopUpPackageTitleText", topUpModalHeader.transform, "Konfirmasi Top Up Coin", 22f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        tuTitle.fontStyle = FontStyles.Bold;
        StretchRect(tuTitle.rectTransform, new Vector2(18f, 6f), new Vector2(-18f, -6f));

        TMP_Text tuDesc = CreateTMPText("TopUpPackageDescText", topUpModal.transform, "", 17f, TextAlignmentOptions.Center, ITKUIThemeTool.TextBlack);
        tuDesc.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(tuDesc.rectTransform, new Vector2(0.5f, 0.72f), new Vector2(580f, 62f));

        TMP_Text tuPrice = CreateTMPText("TopUpPackagePriceText", topUpModal.transform, "", 20f, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
        tuPrice.fontStyle = FontStyles.Bold;
        SetAnchoredRect(tuPrice.rectTransform, new Vector2(0.5f, 0.57f), new Vector2(580f, 36f));

        TMP_Text tuStatus = CreateTMPText("TopUpConfirmStatusText", topUpModal.transform, "Siap membayar via Midtrans Sandbox.", 16f, TextAlignmentOptions.Center, ITKUIThemeTool.TextBlack);
        tuStatus.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(tuStatus.rectTransform, new Vector2(0.5f, 0.41f), new Vector2(580f, 70f));

        Button payMidtransBtn = CreateButton("PayMidtransButton", topUpModal.transform, "Bayar via Midtrans", new Vector2(0.30f, 0.22f), new Vector2(230f, 46f), 18f);
        BindButton(payMidtransBtn, shopManager.StartMidtransPayment);

        Button checkStatusBtn = CreateSecondaryButton("CheckMidtransStatusButton", topUpModal.transform, "Cek Status", new Vector2(0.70f, 0.22f), new Vector2(210f, 46f), 18f);
        BindButton(checkStatusBtn, shopManager.CheckPendingMidtransStatusManual);

        Button cancelTopUpBtn = CreateSecondaryButton("CancelTopUpModalButton", topUpModal.transform, "Tutup", new Vector2(0.50f, 0.09f), new Vector2(200f, 42f), 18f);
        BindButton(cancelTopUpBtn, shopManager.CancelTopUpModal);

        // 4. Shared Transaction History Overlay
        Transform existingHist = parent.Find("HistoryPanel");
        if (existingHist != null)
            Undo.DestroyObjectImmediate(existingHist.gameObject);

        GameObject histPanel = CreatePanel("HistoryPanel", parent, ITKUIThemeTool.BackdropDim);
        GameObject histCard = CreatePanel("HistoryCard", histPanel.transform, ITKUIThemeTool.PanelWhite);
        SetAnchoredRect(histCard.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(740f, 480f));
        ITKUIThemeTool.StyleWhiteCard(histCard, ITKUIThemeTool.PanelWhite, 3.5f);

        GameObject histHeader = CreateHeaderBar("HistoryHeaderBar", histCard.transform, 54f);
        TMP_Text histTitle = CreateTMPText("HistoryTitle", histHeader.transform, "RIWAYAT TOP UP & PENGGUNAAN COIN", 21f, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        histTitle.fontStyle = FontStyles.Bold;
        StretchRect(histTitle.rectTransform, new Vector2(18f, 6f), new Vector2(-18f, -6f));

        TMP_Text histContent = CreateTMPText("HistoryContentText", histCard.transform, "Memuat riwayat...", 15f, TextAlignmentOptions.TopLeft, ITKUIThemeTool.TextBlack);
        histContent.textWrappingMode = TextWrappingModes.Normal;
        SetAnchoredRect(histContent.rectTransform, new Vector2(0.5f, 0.51f), new Vector2(670f, 310f));

        Button closeHistBtn = CreateSecondaryButton("CloseHistoryButton", histCard.transform, "Tutup Riwayat", new Vector2(0.5f, 0.09f), new Vector2(210f, 44f), 18f);
        BindButton(closeHistBtn, shopManager.CloseHistoryPanel);

        histPanel.SetActive(false);
        purchaseModal.SetActive(false);
        topUpModal.SetActive(false);
        shopPanel.SetActive(false);
        topUpPanel.SetActive(false);

        shopManager.hudCoinBalanceText = hudCoinBalance;
        shopManager.shopPanel = shopPanel;
        shopManager.creditsText = credits;
        shopManager.statusBannerText = status;
        shopManager.coinDurabilityLabel = durLbl;
        shopManager.coinReviveLabel = revLbl;

        shopManager.checkoutModal = purchaseModal;
        shopManager.checkoutProductTitle = cTitle;
        shopManager.checkoutProductDesc = cDesc;
        shopManager.checkoutPriceText = cPrice;
        shopManager.checkoutStatusText = cStatus;
        shopManager.confirmCoinBuyButton = confirmCoinBtn;
        shopManager.confirmCoinBuyButtonLabel = confirmCoinBtn.GetComponentInChildren<TMP_Text>(true);
        shopManager.goToTopUpFromPurchaseButton = goToTopUpBtn;

        shopManager.topUpPanel = topUpPanel;
        shopManager.topUpBalanceText = topUpBalance;
        shopManager.topUpBannerText = topUpBanner;
        shopManager.smallPackageLabel = smallLbl;
        shopManager.mediumPackageLabel = medLbl;
        shopManager.largePackageLabel = largeLbl;

        shopManager.topUpConfirmModal = topUpModal;
        shopManager.topUpPackageTitleText = tuTitle;
        shopManager.topUpPackageDescText = tuDesc;
        shopManager.topUpPackagePriceText = tuPrice;
        shopManager.topUpConfirmStatusText = tuStatus;
        shopManager.payWithMidtransButton = payMidtransBtn;
        shopManager.checkStatusButton = checkStatusBtn;

        shopManager.midtransClient = midtransClient;
        shopManager.historyPanel = histPanel;
        shopManager.historyContentText = histContent;

        shopManager.evacuationEndingManager = endingManager;
        EditorUtility.SetDirty(shopManager);
        return shopManager;
    }

    private static void SetupGameOverWoodRevive(ShopAndPaymentManager shopManager)
    {
        GameOverManager gameOverManager = Object.FindAnyObjectByType<GameOverManager>();
        if (gameOverManager == null)
            return;

        InventoryManager inventoryManager = Object.FindAnyObjectByType<InventoryManager>();
        Undo.RecordObject(gameOverManager, "Wire GameOver Wood & Coin Revive");
        gameOverManager.shopAndPaymentManager = shopManager;
        gameOverManager.inventoryManager = inventoryManager;

        if (gameOverManager.gameOverPanel != null)
        {
            Transform panelTransform = gameOverManager.gameOverPanel.transform;

            Transform oldBtn = panelTransform.Find("ReviveWithWoodButton");
            if (oldBtn != null)
                Undo.DestroyObjectImmediate(oldBtn.gameObject);

            Transform oldMidtransBtn = panelTransform.Find("ReviveWithMidtransButton");
            if (oldMidtransBtn != null)
                Undo.DestroyObjectImmediate(oldMidtransBtn.gameObject);

            Transform oldTopUpBtn = panelTransform.Find("TopUpCoinGameOverButton");
            if (oldTopUpBtn != null)
                Undo.DestroyObjectImmediate(oldTopUpBtn.gameObject);

            Transform oldTxt = panelTransform.Find("ReviveWoodStatusText");
            if (oldTxt != null)
                Undo.DestroyObjectImmediate(oldTxt.gameObject);

            TMP_Text statusText = CreateTMPText("ReviveWoodStatusText", panelTransform, "Saldo Coin: 0/100 Coin — Klik 'Top Up Coin' atau pakai 2 Wood.", 18f, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
            statusText.fontStyle = FontStyles.Bold;
            statusText.textWrappingMode = TextWrappingModes.Normal;
            SetAnchoredRect(statusText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(660f, 48f));
            statusText.rectTransform.anchoredPosition = new Vector2(0f, -64f);

            Button reviveWoodBtn = CreateSecondaryButton("ReviveWithWoodButton", panelTransform, "Revive (2 Wood)", new Vector2(0.5f, 0.5f), new Vector2(210f, 54f), 18f);
            reviveWoodBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(-230f, -158f);
            BindButton(reviveWoodBtn, gameOverManager.ReviveWithWood);

            Button reviveCoinBtn = CreateButton("ReviveWithMidtransButton", panelTransform, "Revive (100 Coin)", new Vector2(0.5f, 0.5f), new Vector2(220f, 54f), 18f);
            reviveCoinBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -158f);
            BindButton(reviveCoinBtn, gameOverManager.ReviveWithMidtrans);

            Button topUpBtn = CreateSecondaryButton("TopUpCoinGameOverButton", panelTransform, "Top Up Coin", new Vector2(0.5f, 0.5f), new Vector2(210f, 54f), 18f);
            topUpBtn.GetComponent<RectTransform>().anchoredPosition = new Vector2(230f, -158f);
            BindButton(topUpBtn, gameOverManager.OpenTopUpCoin);

            gameOverManager.reviveWithWoodButton = reviveWoodBtn;
            gameOverManager.reviveWithMidtransButton = reviveCoinBtn;
            gameOverManager.topUpCoinFromGameOverButton = topUpBtn;
            gameOverManager.reviveStatusText = statusText;
        }

        EditorUtility.SetDirty(gameOverManager);
    }

    private static TMP_Text CreateCoinPackageButton(Transform parent, ShopAndPaymentManager manager, string packageId, string label, Vector2 anchor)
    {
        Button btn = CreateButton("Btn_" + packageId, parent, label, anchor, new Vector2(228f, 136f), 16f);
        UnityEditor.Events.UnityEventTools.AddStringPersistentListener(
            btn.onClick,
            manager.SelectTopupPackage,
            packageId
        );

        GameObject coinBadge = CreatePanel("CoinBadge_" + packageId, btn.transform, ITKUIThemeTool.PanelWhite);
        RectTransform iconRt = coinBadge.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0.5f, 1f);
        iconRt.anchorMax = new Vector2(0.5f, 1f);
        iconRt.pivot = new Vector2(0.5f, 1f);
        iconRt.anchoredPosition = new Vector2(0f, -8f);
        iconRt.sizeDelta = new Vector2(28f, 28f);

        TMP_Text glyph = CreateTMPText("Glyph", coinBadge.transform, "C", 16f, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
        glyph.fontStyle = FontStyles.Bold;
        StretchRect(glyph.rectTransform, Vector2.zero, Vector2.zero);

        TMP_Text btnLabel = btn.GetComponentInChildren<TMP_Text>(true);
        if (btnLabel != null && btnLabel.transform != coinBadge.transform)
        {
            StretchRect(btnLabel.rectTransform, new Vector2(10f, 8f), new Vector2(-10f, -40f));
        }

        return btnLabel;
    }

    private static TMP_Text CreateCoinSpendButton(Transform parent, ShopAndPaymentManager manager, string itemId, string label, Vector2 anchor, string iconGlyph)
    {
        Button btn = CreateButton("Btn_use_" + itemId, parent, label, anchor, new Vector2(218f, 120f), 16f);
        UnityEditor.Events.UnityEventTools.AddStringPersistentListener(
            btn.onClick,
            manager.SelectCoinItemForPurchase,
            itemId
        );

        GameObject iconBadge = CreatePanel("IconBadge_" + iconGlyph, btn.transform, ITKUIThemeTool.PanelWhite);
        RectTransform iconRt = iconBadge.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0.5f, 1f);
        iconRt.anchorMax = new Vector2(0.5f, 1f);
        iconRt.pivot = new Vector2(0.5f, 1f);
        iconRt.anchoredPosition = new Vector2(0f, -8f);
        iconRt.sizeDelta = new Vector2(26f, 26f);

        TMP_Text glyph = CreateTMPText("Glyph", iconBadge.transform, iconGlyph, 15f, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
        glyph.fontStyle = FontStyles.Bold;
        StretchRect(glyph.rectTransform, Vector2.zero, Vector2.zero);

        TMP_Text btnLabel = btn.GetComponentInChildren<TMP_Text>(true);
        if (btnLabel != null && btnLabel.transform != iconBadge.transform)
        {
            StretchRect(btnLabel.rectTransform, new Vector2(10f, 8f), new Vector2(-10f, -38f));
        }

        return btnLabel;
    }

    private static void BindButton(Button button, UnityAction action)
    {
        UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, action);
    }

    private static GameObject CreateHeaderBar(string name, Transform parent, float height)
    {
        GameObject bar = CreatePanel(name, parent, ITKUIThemeTool.CrimsonRed);
        RectTransform rect = bar.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, height);
        return bar;
    }

    private static GameObject CreatePanel(string name, Transform parent, Color color)
    {
        GameObject panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);
        StretchRect(panel.GetComponent<RectTransform>(), Vector2.zero, Vector2.zero);
        panel.GetComponent<Image>().color = color;
        return panel;
    }

    private static TMP_Text CreateTMPText(string name, Transform parent, string text, float fontSize, TextAlignmentOptions alignment, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = alignment;
        tmp.color = color;
        return tmp;
    }

    private static Button CreateButton(string name, Transform parent, string label, Vector2 anchor, Vector2 size, float fontSize = 26f)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        SetAnchoredRect(go.GetComponent<RectTransform>(), anchor, size);

        TMP_Text txt = CreateTMPText("Label", go.transform, label, fontSize, TextAlignmentOptions.Center, ITKUIThemeTool.TextWhite);
        StretchRect(txt.rectTransform, new Vector2(16f, 6f), new Vector2(-16f, -6f));

        Button btn = go.GetComponent<Button>();
        ITKUIThemeTool.StylePrimaryButton(btn, size.x, size.y, fontSize);
        return btn;
    }

    private static Button CreateSecondaryButton(string name, Transform parent, string label, Vector2 anchor, Vector2 size, float fontSize = 26f)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        SetAnchoredRect(go.GetComponent<RectTransform>(), anchor, size);

        TMP_Text txt = CreateTMPText("Label", go.transform, label, fontSize, TextAlignmentOptions.Center, ITKUIThemeTool.CrimsonRed);
        StretchRect(txt.rectTransform, new Vector2(16f, 6f), new Vector2(-16f, -6f));

        Button btn = go.GetComponent<Button>();
        ITKUIThemeTool.StyleSecondaryButton(btn, size.x, size.y, fontSize);
        return btn;
    }

    private static void StretchRect(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void SetAnchoredRect(RectTransform rect, Vector2 anchor, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;
    }

    [MenuItem("Tools/ITK Apocalypse/Setup Audio System (Auto-Assign All 10 Clips)")]
    public static void SetupAudioSystem()
    {
        const string basePath =
            "Assets/Audio/ITK_Apocalypse_Audio_Pack_Hungry_Zombie/ITK_Apocalypse_Audio_Pack_Hungry_Zombie/ITK_Apocalypse_Audio_Pack_Zombie_Deep";

        AudioClip dayAmbience = LoadClip($"{basePath}/Environment/Day_Campus_Ambience.wav");
        AudioClip nightAmbience = LoadClip($"{basePath}/Environment/Night_Campus_Ambience.wav");
        AudioClip doorOpen = LoadClip($"{basePath}/Environment/Door_Open_Wood.wav");
        AudioClip doorClose = LoadClip($"{basePath}/Environment/Door_Close_Wood.wav");
        AudioClip foodEat = LoadClip($"{basePath}/Items/Eating_Crunch_Chew.wav");
        AudioClip bandageUse = LoadClip($"{basePath}/Items/Bandage_Cloth_Clean.wav");
        AudioClip walkClip = LoadClip($"{basePath}/Player/Walk_Concrete_Clean.wav");
        AudioClip runClip = LoadClip($"{basePath}/Player/Run_Concrete_Clean.wav");
        AudioClip woodSwing = LoadClip($"{basePath}/Weapon/Wood_Swing_Clean.wav");
        AudioClip zombieGrowl = LoadClip($"{basePath}/Zombie/Zombie_Growl_Hungry_Guttural.wav");

        AudioClip[] allClips =
        {
            dayAmbience, nightAmbience, doorOpen, doorClose, foodEat,
            bandageUse, walkClip, runClip, woodSwing, zombieGrowl
        };

        int loadedCount = 0;
        foreach (AudioClip clip in allClips)
        {
            if (clip != null)
                loadedCount++;
        }

        GameAudioManager audioManager = Object.FindAnyObjectByType<GameAudioManager>();
        if (audioManager == null)
        {
            GameObject go = new GameObject("GameAudioManager");
            Undo.RegisterCreatedObjectUndo(go, "Create GameAudioManager");
            audioManager = go.AddComponent<GameAudioManager>();
        }

        Undo.RecordObject(audioManager, "Assign Audio Clips to GameAudioManager");
        audioManager.dayAmbienceClip = dayAmbience;
        audioManager.nightAmbienceClip = nightAmbience;
        audioManager.doorOpenClip = doorOpen;
        audioManager.doorCloseClip = doorClose;
        audioManager.foodEatClip = foodEat;
        audioManager.bandageUseClip = bandageUse;
        audioManager.walkClip = walkClip;
        audioManager.runClip = runClip;
        audioManager.woodSwingClip = woodSwing;
        audioManager.zombieGrowlClip = zombieGrowl;
        if (audioManager.explorationBgmClip == null)
            audioManager.explorationBgmClip = LoadClip("Assets/SourceFiles/SoundFX/Music_Suspenseful.ogg");
        audioManager.chaseBgmClip = LoadClip("Assets/Audio/BeyondTheFlesh-PengejaranZombie-BGM.wav");
        audioManager.cutsceneBgmClip = LoadClip("Assets/Audio/MemoryOfMe-CutScene-BGM.wav");
        audioManager.survivalCycleManager = Object.FindAnyObjectByType<SurvivalCycleManager>();
        audioManager.evacuationEndingManager = Object.FindAnyObjectByType<EvacuationEndingManager>();
        EditorUtility.SetDirty(audioManager);

        PlayerMovement playerMovement = Object.FindAnyObjectByType<PlayerMovement>();
        if (playerMovement != null)
        {
            Undo.RecordObject(playerMovement, "Assign Footstep Clips");
            playerMovement.walkClip = walkClip;
            playerMovement.runClip = runClip;
            EditorUtility.SetDirty(playerMovement);
        }

        PlayerAttack playerAttack = Object.FindAnyObjectByType<PlayerAttack>();
        if (playerAttack != null)
        {
            Undo.RecordObject(playerAttack, "Assign Wood Swing Clip");
            playerAttack.woodSwingClip = woodSwing;
            EditorUtility.SetDirty(playerAttack);
        }

        InventoryManager inventoryManager = Object.FindAnyObjectByType<InventoryManager>();
        if (inventoryManager != null)
        {
            Undo.RecordObject(inventoryManager, "Assign Item Audio Clips");
            inventoryManager.foodEatClip = foodEat;
            inventoryManager.bandageUseClip = bandageUse;
            EditorUtility.SetDirty(inventoryManager);
        }

        ZombieAI[] zombies = Object.FindObjectsByType<ZombieAI>();
        foreach (ZombieAI zombie in zombies)
        {
            Undo.RecordObject(zombie, "Assign Zombie Growl Clip");
            zombie.zombieGrowlClip = zombieGrowl;
            EditorUtility.SetDirty(zombie);
        }

        Debug.Log($"[ITKApocalypseSetupTool] Setup Audio selesai! {loadedCount}/10 clip terpasang ke GameAudioManager, Player, Inventory, dan {zombies.Length} Zombie.");
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Setup Audio System",
            $"Berhasil memuat {loadedCount}/10 clip audio dan menghubungkannya ke:\n" +
            "- GameAudioManager (Ambience Siang/Malam + fallback semua SFX)\n" +
            "- PlayerMovement (Walk & Run)\n" +
            "- PlayerAttack (Wood Swing)\n" +
            "- InventoryManager (Food & Bandage)\n" +
            $"- {zombies.Length} ZombieAI (Growl 3D)\n" +
            "- DoorInteraction (otomatis ambil Door Open/Close 3D dari GameAudioManager)\n\n" +
            "Jangan lupa tekan Ctrl + S untuk menyimpan scene!",
            "OK"
        );
    }

    private static AudioClip LoadClip(string assetPath)
    {
        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
        if (clip == null)
        {
            Debug.LogWarning($"[ITKApocalypseSetupTool] AudioClip tidak ditemukan: {assetPath}");
        }
        return clip;
    }

    private struct BuildingRegion
    {
        public string name;
        public Bounds bounds;
        public List<Bounds> classroomAnchors;
    }

    private struct StageSpawnConfig
    {
        public int stageNumber;
        public int zombies;
        public int food;
        public int bandages;
        public int wood;
    }

    [MenuItem("Tools/ITK Apocalypse/Spread Zombies Only (Indoor Corridors, No Roof & No Classrooms)")]
    public static void SpreadZombiesOnly()
    {
        const string containerName = "ITK_Distributed_Spawns";

        GameObject root = GameObject.Find(containerName);
        if (root != null)
        {
            Transform oldZombies = root.transform.Find("Distributed_Zombies");
            if (oldZombies != null)
                Undo.DestroyObjectImmediate(oldZombies.gameObject);
        }
        else
        {
            root = new GameObject(containerName);
            Undo.RegisterCreatedObjectUndo(root, "Create Distributed Spawns Root");
        }

        ZombieAI zombieTemplate = Object.FindAnyObjectByType<ZombieAI>();
        if (zombieTemplate == null)
        {
            EditorUtility.DisplayDialog("ITK Apocalypse - Spread Zombies", "Template ZombieAI tidak ditemukan di scene aktif.", "OK");
            return;
        }

        PlayerMovement player = Object.FindAnyObjectByType<PlayerMovement>();
        Transform playerTransform = player != null ? player.transform : null;

        List<Vector3> safeSpawnAnchors = new List<Vector3>();
        if (playerTransform != null)
            safeSpawnAnchors.Add(playerTransform.position);

        GameObject spawnF = GameObject.Find("SpawnPoint_F");
        if (spawnF != null)
            safeSpawnAnchors.Add(spawnF.transform.position);

        GameObject spawnG = GameObject.Find("SpawnPoint_G");
        if (spawnG != null)
            safeSpawnAnchors.Add(spawnG.transform.position);

        GameAudioManager audioManager = Object.FindAnyObjectByType<GameAudioManager>();
        AudioClip growlClip = zombieTemplate.zombieGrowlClip != null
            ? zombieTemplate.zombieGrowlClip
            : (audioManager != null ? audioManager.zombieGrowlClip : null);

        List<BuildingRegion> regions = CollectBuildingRegions(playerTransform);
        if (regions.Count == 0)
        {
            EditorUtility.DisplayDialog("ITK Apocalypse - Spread Zombies", "Area gedung tidak ditemukan.", "OK");
            return;
        }

        Undo.RecordObject(zombieTemplate, "Set Stage 1 Difficulty on Base Zombie");
        zombieTemplate.applyStageScalingOnStart = true;
        zombieTemplate.ApplyStageDifficulty(1);
        EditorUtility.SetDirty(zombieTemplate);

        DoorInteraction[] doors = Object.FindObjectsByType<DoorInteraction>();
        List<Bounds> doorwayBounds = new List<Bounds>();
        foreach (DoorInteraction door in doors)
        {
            if (door == null) continue;
            if (!door.blockZombiesAtDoorway)
            {
                Undo.RecordObject(door, "Enable Door Zombie Blocker");
                door.blockZombiesAtDoorway = true;
                EditorUtility.SetDirty(door);
            }
            if (TryComputeDoorBounds(door.gameObject, out Bounds dBounds))
            {
                dBounds.Expand(0.44f);
                doorwayBounds.Add(dBounds);
            }
        }

        GameObject zombieParent = CreateChildGroup(root.transform, "Distributed_Zombies");
        List<Vector3> allZombiePositions = new List<Vector3>();
        foreach (ZombieAI existingZombie in Object.FindObjectsByType<ZombieAI>())
        {
            allZombiePositions.Add(existingZombie.transform.position);
        }

        int totalZombies = 0;
        StringBuilder report = new StringBuilder();

        for (int r = 0; r < regions.Count; r++)
        {
            BuildingRegion region = regions[r];
            StageSpawnConfig config = GetStageSpawnConfig(region.name, r);
            Vector3 corridorAnchor = GetBuildingCorridorAnchor(config.stageNumber, playerTransform, spawnF, spawnG, region);
            int zCount = 0;

            for (int i = 0; i < config.zombies; i++)
            {
                bool found = TryFindCorridorNavMeshPoint(region, corridorAnchor, doorwayBounds, allZombiePositions, 3.5f, safeSpawnAnchors, 7f, 90, true, out Vector3 spawnPos);
                if (!found)
                {
                    found = TryFindCorridorNavMeshPoint(region, corridorAnchor, doorwayBounds, allZombiePositions, 2.5f, safeSpawnAnchors, 6f, 60, true, out spawnPos);
                }
                if (!found)
                {
                    found = TryFindCorridorNavMeshPoint(region, corridorAnchor, doorwayBounds, allZombiePositions, 2.5f, safeSpawnAnchors, 6f, 80, false, out spawnPos);
                }

                if (found)
                {
                    GameObject clone = Object.Instantiate(zombieTemplate.gameObject, spawnPos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), zombieParent.transform);
                    clone.name = $"Zombie_Stage{config.stageNumber}_{region.name}_{i + 1}";
                    Undo.RegisterCreatedObjectUndo(clone, "Spawn Distributed Zombie");

                    ZombieAI ai = clone.GetComponent<ZombieAI>();
                    if (ai != null)
                    {
                        ai.player = playerTransform;
                        ai.enablePatrol = true;
                        ai.applyStageScalingOnStart = true;
                        ai.ApplyStageDifficulty(config.stageNumber);
                        if (growlClip != null)
                            ai.zombieGrowlClip = growlClip;
                        EditorUtility.SetDirty(ai);
                    }

                    NavMeshAgent agent = clone.GetComponent<NavMeshAgent>();
                    if (agent != null)
                        agent.enabled = true;

                    allZombiePositions.Add(spawnPos);
                    zCount++;
                    totalZombies++;
                }
            }

            report.AppendLine($"- Stage {config.stageNumber} ({region.name}): {zCount} Zombie");
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Spread Zombies Only",
            $"Berhasil menyebar {totalZombies} Zombie khusus di dalam koridor gedung (tidak di atap & tidak di dalam kelas):\n\n" +
            report.ToString() +
            "\nTekan Ctrl + S untuk menyimpan scene!",
            "OK"
        );
    }

    [MenuItem("Tools/ITK Apocalypse/Spread Zombies, Food, Bandages & Wood Across Buildings")]
    public static void SpreadZombiesAndSupplies()
    {
        const string containerName = "ITK_Distributed_Spawns";

        GameObject existingContainer = GameObject.Find(containerName);
        if (existingContainer != null)
        {
            Undo.DestroyObjectImmediate(existingContainer);
        }

        ZombieAI zombieTemplate = Object.FindAnyObjectByType<ZombieAI>();
        PickupItem foodTemplate = FindPickupTemplate(PickupItem.ItemType.Food);
        PickupItem bandageTemplate = FindPickupTemplate(PickupItem.ItemType.Bandage);
        PickupItem woodTemplate = FindPickupTemplate(PickupItem.ItemType.Wood);

        if (zombieTemplate == null || foodTemplate == null || bandageTemplate == null || woodTemplate == null)
        {
            EditorUtility.DisplayDialog(
                "ITK Apocalypse - Spread Spawns Gagal",
                "Template tidak lengkap di scene aktif:\n" +
                $"- ZombieAI: {(zombieTemplate != null ? "OK" : "TIDAK DITEMUKAN")}\n" +
                $"- Food (PickupItem): {(foodTemplate != null ? "OK" : "TIDAK DITEMUKAN")}\n" +
                $"- Bandage (PickupItem): {(bandageTemplate != null ? "OK" : "TIDAK DITEMUKAN")}\n" +
                $"- Wood (PickupItem): {(woodTemplate != null ? "OK" : "TIDAK DITEMUKAN")}\n\n" +
                "Pastikan minimal ada 1 Zombie, 1 Food, 1 Bandage, dan 1 Wood di scene sebelum menjalankan tool ini.",
                "OK"
            );
            return;
        }

        PlayerMovement player = Object.FindAnyObjectByType<PlayerMovement>();
        Transform playerTransform = player != null ? player.transform : null;

        List<Vector3> safeSpawnAnchors = new List<Vector3>();
        if (playerTransform != null)
            safeSpawnAnchors.Add(playerTransform.position);

        GameObject spawnF = GameObject.Find("SpawnPoint_F");
        if (spawnF != null)
            safeSpawnAnchors.Add(spawnF.transform.position);

        GameObject spawnG = GameObject.Find("SpawnPoint_G");
        if (spawnG != null)
            safeSpawnAnchors.Add(spawnG.transform.position);

        GameAudioManager audioManager = Object.FindAnyObjectByType<GameAudioManager>();
        AudioClip growlClip = zombieTemplate.zombieGrowlClip != null
            ? zombieTemplate.zombieGrowlClip
            : (audioManager != null ? audioManager.zombieGrowlClip : null);

        List<BuildingRegion> regions = CollectBuildingRegions(playerTransform);
        if (regions.Count == 0)
        {
            EditorUtility.DisplayDialog(
                "ITK Apocalypse - Spread Spawns Gagal",
                "Tidak dapat menemukan area gedung (Campus_Buildings maupun SpawnPoint_F/G).",
                "OK"
            );
            return;
        }

        // Pastikan zombie asli di Stage 1 memakai scaling Stage 1
        Undo.RecordObject(zombieTemplate, "Set Stage 1 Difficulty on Base Zombie");
        zombieTemplate.applyStageScalingOnStart = true;
        zombieTemplate.ApplyStageDifficulty(1);
        EditorUtility.SetDirty(zombieTemplate);

        DoorInteraction[] doors = Object.FindObjectsByType<DoorInteraction>();
        List<Bounds> doorwayBounds = new List<Bounds>();
        foreach (DoorInteraction door in doors)
        {
            if (door == null)
                continue;

            if (!door.blockZombiesAtDoorway)
            {
                Undo.RecordObject(door, "Enable Door Zombie Blocker");
                door.blockZombiesAtDoorway = true;
                EditorUtility.SetDirty(door);
            }

            if (TryComputeDoorBounds(door.gameObject, out Bounds dBounds))
            {
                dBounds.Expand(0.44f);
                doorwayBounds.Add(dBounds);
            }
        }

        GameObject root = new GameObject(containerName);
        Undo.RegisterCreatedObjectUndo(root, "Create Distributed Spawns Root");

        GameObject zombieParent = CreateChildGroup(root.transform, "Distributed_Zombies");
        GameObject foodParent = CreateChildGroup(root.transform, "Distributed_Food");
        GameObject bandageParent = CreateChildGroup(root.transform, "Distributed_Bandages");
        GameObject woodParent = CreateChildGroup(root.transform, "Distributed_Wood");

        List<Vector3> allZombiePositions = new List<Vector3>();
        foreach (ZombieAI existingZombie in Object.FindObjectsByType<ZombieAI>())
        {
            allZombiePositions.Add(existingZombie.transform.position);
        }

        List<Vector3> allItemPositions = new List<Vector3>();
        foreach (PickupItem existingItem in Object.FindObjectsByType<PickupItem>())
        {
            allItemPositions.Add(existingItem.transform.position);
        }

        float foodBottomOffset = GetBottomOffsetFromPivot(foodTemplate.gameObject);
        float bandageBottomOffset = GetBottomOffsetFromPivot(bandageTemplate.gameObject);
        float woodBottomOffset = GetBottomOffsetFromPivot(woodTemplate.gameObject);

        int totalZombies = 0;
        int totalFood = 0;
        int totalBandages = 0;
        int totalWood = 0;
        bool anyZeroZombieBuilding = false;
        StringBuilder report = new StringBuilder();

        for (int r = 0; r < regions.Count; r++)
        {
            BuildingRegion region = regions[r];
            StageSpawnConfig config = GetStageSpawnConfig(region.name, r);
            Vector3 corridorAnchor = GetBuildingCorridorAnchor(config.stageNumber, playerTransform, spawnF, spawnG, region);
            int zCount = 0;

            for (int i = 0; i < config.zombies; i++)
            {
                bool found = TryFindCorridorNavMeshPoint(region, corridorAnchor, doorwayBounds, allZombiePositions, 3.5f, safeSpawnAnchors, 7f, 90, true, out Vector3 spawnPos);
                if (!found)
                {
                    found = TryFindCorridorNavMeshPoint(region, corridorAnchor, doorwayBounds, allZombiePositions, 2.5f, safeSpawnAnchors, 6f, 60, true, out spawnPos);
                }
                if (!found)
                {
                    found = TryFindCorridorNavMeshPoint(region, corridorAnchor, doorwayBounds, allZombiePositions, 2.5f, safeSpawnAnchors, 6f, 80, false, out spawnPos);
                }

                if (found)
                {
                    GameObject clone = Object.Instantiate(zombieTemplate.gameObject, spawnPos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), zombieParent.transform);
                    clone.name = $"Zombie_Stage{config.stageNumber}_{region.name}_{i + 1}";
                    Undo.RegisterCreatedObjectUndo(clone, "Spawn Distributed Zombie");

                    ZombieAI ai = clone.GetComponent<ZombieAI>();
                    if (ai != null)
                    {
                        ai.player = playerTransform;
                        ai.enablePatrol = true;
                        ai.applyStageScalingOnStart = true;
                        ai.ApplyStageDifficulty(config.stageNumber);
                        if (growlClip != null)
                            ai.zombieGrowlClip = growlClip;
                        EditorUtility.SetDirty(ai);
                    }

                    NavMeshAgent agent = clone.GetComponent<NavMeshAgent>();
                    if (agent != null)
                    {
                        agent.enabled = true;
                    }

                    allZombiePositions.Add(spawnPos);
                    zCount++;
                    totalZombies++;
                }
            }

            if (zCount == 0)
                anyZeroZombieBuilding = true;

            int fCount = SpawnSuppliesInRegion(
                region,
                foodTemplate.gameObject,
                foodBottomOffset,
                config.food,
                Mathf.Max(1, config.food - 3),
                $"FoodCan_S{config.stageNumber}",
                foodParent.transform,
                allItemPositions
            );

            int bCount = SpawnSuppliesInRegion(
                region,
                bandageTemplate.gameObject,
                bandageBottomOffset,
                config.bandages,
                Mathf.Max(1, config.bandages - 2),
                $"Bandage_S{config.stageNumber}",
                bandageParent.transform,
                allItemPositions
            );

            int wCount = SpawnSuppliesInRegion(
                region,
                woodTemplate.gameObject,
                woodBottomOffset,
                config.wood,
                config.wood,
                $"Wood_S{config.stageNumber}",
                woodParent.transform,
                allItemPositions
            );

            totalFood += fCount;
            totalBandages += bCount;
            totalWood += wCount;

            report.AppendLine($"- Stage {config.stageNumber} ({region.name}): {zCount} Zombie, {fCount} Food, {bCount} Bandage, {wCount} Wood (terbatas)");
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        string navMeshNote = anyZeroZombieBuilding
            ? "\nPERHATIAN: Ada gedung yang menghasilkan 0 Zombie karena belum ada NavMesh yang ter-bake di area koridor gedung tersebut. Bake NavMesh terlebih dahulu lalu jalankan ulang menu ini.\n"
            : string.Empty;

        string summary =
            $"Distribusi Stage 1-3 selesai!\nTotal tambahan: {totalZombies} Zombie (koridor), {totalFood} Food, {totalBandages} Bandage, {totalWood} Wood.\n" +
            $"Door Blocker aktif pada {doors.Length} pintu (zombie terhalang masuk kelas).\n\n" +
            report.ToString() +
            navMeshNote +
            "\nTekan Ctrl + S untuk menyimpan scene!";

        Debug.Log("[ITKApocalypseSetupTool] " + summary);
        EditorUtility.DisplayDialog("ITK Apocalypse - Spread Spawns (Stage 1-3)", summary, "OK");
    }

    private static StageSpawnConfig GetStageSpawnConfig(string regionName, int fallbackIndex)
    {
        int stage = fallbackIndex + 1;
        string upper = regionName != null ? regionName.ToUpperInvariant() : string.Empty;

        if (upper.Contains("GEDUNG_E") || upper.Contains("GEDUNGE") || upper.EndsWith("E"))
            stage = 1;
        else if (upper.Contains("GEDUNG_F") || upper.Contains("GEDUNGF") || upper.EndsWith("F"))
            stage = 2;
        else if (upper.Contains("GEDUNG_G") || upper.Contains("GEDUNGG") || upper.EndsWith("G"))
            stage = 3;

        stage = Mathf.Clamp(stage, 1, 3);

        switch (stage)
        {
            case 1:
                return new StageSpawnConfig { stageNumber = 1, zombies = 12, food = 14, bandages = 10, wood = 3 };
            case 2:
                return new StageSpawnConfig { stageNumber = 2, zombies = 18, food = 15, bandages = 11, wood = 3 };
            default:
                return new StageSpawnConfig { stageNumber = 3, zombies = 24, food = 12, bandages = 10, wood = 2 };
        }
    }

    private static int SpawnSuppliesInRegion(
        BuildingRegion region,
        GameObject template,
        float bottomOffset,
        int targetCount,
        int classroomQuota,
        string prefix,
        Transform parent,
        List<Vector3> existingItemPositions)
    {
        int spawned = 0;
        List<Bounds> shuffledClassrooms = new List<Bounds>(region.classroomAnchors);
        ShuffleList(shuffledClassrooms);
        int anchorCursor = 0;

        for (int i = 0; i < targetCount; i++)
        {
            bool placed = false;
            Vector3 spawnSurface = Vector3.zero;

            if (i < classroomQuota && shuffledClassrooms.Count > 0)
            {
                for (int tries = 0; tries < shuffledClassrooms.Count; tries++)
                {
                    Bounds deskBounds = shuffledClassrooms[anchorCursor % shuffledClassrooms.Count];
                    anchorCursor++;

                    if (TryFindClassroomSupplyPoint(deskBounds, existingItemPositions, 2.0f, out spawnSurface))
                    {
                        placed = true;
                        break;
                    }
                }
            }

            if (!placed)
            {
                placed = TryFindFloorPoint(region.bounds, existingItemPositions, 2.5f, out spawnSurface);
            }

            if (!placed)
                continue;

            Vector3 spawnPos = spawnSurface + Vector3.up * (bottomOffset + 0.02f);
            GameObject clone = Object.Instantiate(template, spawnPos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), parent);
            clone.name = $"{prefix}_{region.name}_{spawned + 1}";
            Undo.RegisterCreatedObjectUndo(clone, $"Spawn Distributed {prefix}");

            existingItemPositions.Add(spawnPos);
            spawned++;
        }

        return spawned;
    }

    private static GameObject CreateChildGroup(Transform parent, string name)
    {
        GameObject group = new GameObject(name);
        group.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(group, "Create Spawn Group");
        return group;
    }

    private static PickupItem FindPickupTemplate(PickupItem.ItemType targetType)
    {
        PickupItem[] items = Object.FindObjectsByType<PickupItem>();
        foreach (PickupItem item in items)
        {
            if (item != null && item.itemType == targetType)
                return item;
        }
        return null;
    }

    private static List<BuildingRegion> CollectBuildingRegions(Transform playerTransform)
    {
        List<BuildingRegion> regions = new List<BuildingRegion>();

        GameObject campusBuildings = GameObject.Find("Campus_Buildings");
        if (campusBuildings != null)
        {
            foreach (Transform child in campusBuildings.transform)
            {
                if (TryComputeRendererBounds(child.gameObject, out Bounds b))
                {
                    regions.Add(new BuildingRegion
                    {
                        name = child.name,
                        bounds = b,
                        classroomAnchors = CollectClassroomAnchors(child)
                    });
                }
            }
        }

        if (regions.Count > 0)
            return regions;

        if (playerTransform != null)
        {
            regions.Add(new BuildingRegion
            {
                name = "Gedung_E",
                bounds = new Bounds(playerTransform.position, new Vector3(30f, 12f, 30f)),
                classroomAnchors = new List<Bounds>()
            });
        }

        GameObject spawnF = GameObject.Find("SpawnPoint_F");
        if (spawnF != null)
        {
            regions.Add(new BuildingRegion
            {
                name = "Gedung_F",
                bounds = new Bounds(spawnF.transform.position, new Vector3(30f, 12f, 30f)),
                classroomAnchors = new List<Bounds>()
            });
        }

        GameObject spawnG = GameObject.Find("SpawnPoint_G");
        if (spawnG != null)
        {
            regions.Add(new BuildingRegion
            {
                name = "Gedung_G",
                bounds = new Bounds(spawnG.transform.position, new Vector3(30f, 12f, 30f)),
                classroomAnchors = new List<Bounds>()
            });
        }

        return regions;
    }

    private static List<Bounds> CollectClassroomAnchors(Transform buildingRoot)
    {
        List<Bounds> anchors = new List<Bounds>();
        Transform[] descendants = buildingRoot.GetComponentsInChildren<Transform>(true);

        foreach (Transform t in descendants)
        {
            if (t == null)
                continue;

            if (t.name.IndexOf("chairdesk", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (TryComputeRendererBounds(t.gameObject, out Bounds deskBounds))
                {
                    anchors.Add(deskBounds);
                }
                else
                {
                    anchors.Add(new Bounds(t.position, new Vector3(2f, 1.5f, 2f)));
                }
            }
        }

        return anchors;
    }

    private static bool TryComputeRendererBounds(GameObject root, out Bounds combined)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            combined = new Bounds(root.transform.position, new Vector3(25f, 10f, 25f));
            return false;
        }

        combined = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            combined.Encapsulate(renderers[i].bounds);
        }
        return true;
    }

    private static float GetBottomOffsetFromPivot(GameObject obj)
    {
        Renderer[] renderers = obj.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return 0f;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }

        return Mathf.Max(0f, obj.transform.position.y - b.min.y);
    }

    private static bool TryFindClassroomSupplyPoint(
        Bounds deskBounds,
        List<Vector3> existingPoints,
        float minSpacing,
        out Vector3 result)
    {
        const int maxAttempts = 12;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(0.2f, 2.8f);
            float x = deskBounds.center.x + offset.x;
            float z = deskBounds.center.z + offset.y;
            float rayStartY = deskBounds.max.y + 1.2f;

            if (Physics.Raycast(new Vector3(x, rayStartY, z), Vector3.down, out RaycastHit hit, 4.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y >= 0.88f && HasMinSpacing(hit.point, existingPoints, minSpacing))
                {
                    result = hit.point;
                    return true;
                }
            }

            if (NavMesh.SamplePosition(new Vector3(x, deskBounds.min.y + 0.5f, z), out NavMeshHit navHit, 2.5f, NavMesh.AllAreas) &&
                Mathf.Abs(navHit.position.y - deskBounds.min.y) < 1.5f &&
                HasMinSpacing(navHit.position, existingPoints, minSpacing))
            {
                result = navHit.position;
                return true;
            }
        }

        result = Vector3.zero;
        return false;
    }

    private static Vector3 GetBuildingCorridorAnchor(
        int stageNumber,
        Transform playerTransform,
        GameObject spawnF,
        GameObject spawnG,
        BuildingRegion region)
    {
        if (stageNumber == 1 && playerTransform != null)
            return playerTransform.position;
        if (stageNumber == 2 && spawnF != null)
            return spawnF.transform.position;
        if (stageNumber == 3 && spawnG != null)
            return spawnG.transform.position;

        return region.bounds.center;
    }

    private static bool TryComputeDoorBounds(GameObject doorObject, out Bounds combined)
    {
        if (TryComputeRendererBounds(doorObject, out combined))
            return true;

        Collider[] colliders = doorObject.GetComponentsInChildren<Collider>(true);
        if (colliders.Length > 0)
        {
            combined = colliders[0].bounds;
            for (int i = 1; i < colliders.Length; i++)
            {
                combined.Encapsulate(colliders[i].bounds);
            }
            return true;
        }

        combined = new Bounds(doorObject.transform.position, Vector3.one);
        return false;
    }

    private static bool TryFindCorridorNavMeshPoint(
        BuildingRegion region,
        Vector3 corridorAnchor,
        List<Bounds> doorwayBounds,
        List<Vector3> existingPoints,
        float minSpacing,
        List<Vector3> safeSpawnAnchors,
        float minSafeSpawnDistance,
        int maxAttempts,
        bool useDoorwayPathCheck,
        out Vector3 result)
    {
        Bounds bounds = region.bounds;
        float marginX = Mathf.Min(2f, bounds.extents.x * 0.2f);
        float marginZ = Mathf.Min(2f, bounds.extents.z * 0.2f);
        float minY = bounds.min.y + 0.5f;
        // Atap berada di bagian paling atas bounds; batasi di bawah atap agar hanya koridor dalam gedung yang ter-sample
        float maxY = Mathf.Max(minY + 1.0f, bounds.max.y - 3.8f);

        bool hasAnchorNav = NavMesh.SamplePosition(corridorAnchor, out NavMeshHit anchorNav, 4.5f, NavMesh.AllAreas);
        NavMeshPath navPath = new NavMeshPath();

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            float rx = Random.Range(bounds.min.x + marginX, bounds.max.x - marginX);
            float rz = Random.Range(bounds.min.z + marginZ, bounds.max.z - marginZ);
            float ry = Random.Range(minY, maxY);
            Vector3 probe = new Vector3(rx, ry, rz);

            if (!NavMesh.SamplePosition(probe, out NavMeshHit navHit, 4.5f, NavMesh.AllAreas))
                continue;

            if (!IsInsideXZ(navHit.position, bounds))
                continue;

            if (navHit.position.y > maxY)
                continue;

            // Layer 1: Eksklusi area meja/kursi kelas yang lebih luas
            if (IsNearAnyClassroomAnchor(navHit.position, region.classroomAnchors, 5.0f, 2.5f))
                continue;

            // Layer 2: Pastikan tidak melewati pintu ruang kelas dari koridor utama stage
            if (useDoorwayPathCheck && hasAnchorNav)
            {
                if (!NavMesh.CalculatePath(anchorNav.position, navHit.position, NavMesh.AllAreas, navPath) ||
                    navPath.status != NavMeshPathStatus.PathComplete)
                {
                    continue;
                }

                if (DoesPathCrossAnyDoorway(navPath, doorwayBounds))
                    continue;
            }

            // Layer 3: Pastikan cukup jauh dari tepi NavMesh, tidak menembus dinding/kolom, dan berpijak di lantai datar
            if (NavMesh.FindClosestEdge(navHit.position, out NavMeshHit edgeHit, NavMesh.AllAreas) &&
                edgeHit.distance < 0.45f)
            {
                continue;
            }

            Vector3 capsuleBottom = navHit.position + Vector3.up * 0.55f;
            Vector3 capsuleTop = navHit.position + Vector3.up * 1.75f;
            if (Physics.CheckCapsule(capsuleBottom, capsuleTop, 0.42f, ~0, QueryTriggerInteraction.Ignore))
                continue;

            if (!Physics.Raycast(navHit.position + Vector3.up * 0.6f, Vector3.down, out RaycastHit floorHit, 1.5f, ~0, QueryTriggerInteraction.Ignore) ||
                floorHit.normal.y < 0.85f)
            {
                continue;
            }

            if (IsRoofSurface(floorHit.collider))
                continue;

            if (!HasMinSpacing(navHit.position, safeSpawnAnchors, minSafeSpawnDistance))
                continue;

            if (!HasMinSpacing(navHit.position, existingPoints, minSpacing))
                continue;

            result = navHit.position;
            return true;
        }

        result = Vector3.zero;
        return false;
    }

    private static bool IsRoofSurface(Collider col)
    {
        if (col == null)
            return false;

        if (col.gameObject.name.IndexOf("atap", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        Renderer rend = col.GetComponent<Renderer>();
        if (rend != null && rend.sharedMaterials != null)
        {
            for (int i = 0; i < rend.sharedMaterials.Length; i++)
            {
                Material mat = rend.sharedMaterials[i];
                if (mat != null && mat.name.IndexOf("atap", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
        }

        return false;
    }

    private static bool DoesPathCrossAnyDoorway(NavMeshPath path, List<Bounds> doorwayBounds)
    {
        Vector3[] corners = path.corners;
        if (corners == null || corners.Length < 2 || doorwayBounds == null || doorwayBounds.Count == 0)
            return false;

        for (int i = 0; i < corners.Length - 1; i++)
        {
            Vector3 a = corners[i] + Vector3.up * 0.6f;
            Vector3 b = corners[i + 1] + Vector3.up * 0.6f;

            for (int d = 0; d < doorwayBounds.Count; d++)
            {
                if (SegmentIntersectsBounds(a, b, doorwayBounds[d]))
                    return true;
            }
        }

        return false;
    }

    private static bool SegmentIntersectsBounds(Vector3 a, Vector3 b, Bounds bounds)
    {
        Vector3 dir = b - a;
        float tMin = 0f;
        float tMax = 1f;

        for (int axis = 0; axis < 3; axis++)
        {
            float origin = a[axis];
            float delta = dir[axis];
            float min = bounds.min[axis];
            float max = bounds.max[axis];

            if (Mathf.Abs(delta) < 1e-6f)
            {
                if (origin < min || origin > max)
                    return false;
            }
            else
            {
                float inv = 1f / delta;
                float t1 = (min - origin) * inv;
                float t2 = (max - origin) * inv;
                if (t1 > t2)
                {
                    float tmp = t1;
                    t1 = t2;
                    t2 = tmp;
                }

                tMin = Mathf.Max(tMin, t1);
                tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax)
                    return false;
            }
        }

        return true;
    }

    private static bool IsNearAnyClassroomAnchor(Vector3 point, List<Bounds> anchors, float horizontalRadius, float verticalTolerance)
    {
        float radiusSqr = horizontalRadius * horizontalRadius;
        for (int i = 0; i < anchors.Count; i++)
        {
            Bounds a = anchors[i];
            if (Mathf.Abs(point.y - a.center.y) > verticalTolerance)
                continue;

            float dx = point.x - a.center.x;
            float dz = point.z - a.center.z;
            if (dx * dx + dz * dz <= radiusSqr)
                return true;
        }
        return false;
    }

    private static bool TryFindFloorPoint(
        Bounds bounds,
        List<Vector3> existingPoints,
        float minSpacing,
        out Vector3 result)
    {
        const int maxAttempts = 50;
        float marginX = Mathf.Min(1.5f, bounds.extents.x * 0.18f);
        float marginZ = Mathf.Min(1.5f, bounds.extents.z * 0.18f);
        float minY = bounds.min.y + 0.8f;
        float maxY = Mathf.Max(minY + 0.5f, bounds.max.y - 1.0f);

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            float rx = Random.Range(bounds.min.x + marginX, bounds.max.x - marginX);
            float rz = Random.Range(bounds.min.z + marginZ, bounds.max.z - marginZ);
            float ry = Random.Range(minY, maxY);
            Vector3 probe = new Vector3(rx, ry, rz);

            if (NavMesh.SamplePosition(probe, out NavMeshHit navHit, 4f, NavMesh.AllAreas) &&
                IsInsideXZ(navHit.position, bounds) &&
                HasMinSpacing(navHit.position, existingPoints, minSpacing))
            {
                result = navHit.position;
                return true;
            }

            if (Physics.Raycast(probe, Vector3.down, out RaycastHit floorHit, 6f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (floorHit.normal.y >= 0.85f && HasMinSpacing(floorHit.point, existingPoints, minSpacing))
                {
                    result = floorHit.point;
                    return true;
                }
            }
        }

        result = Vector3.zero;
        return false;
    }

    private static void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            T temp = list[i];
            list[i] = list[swapIndex];
            list[swapIndex] = temp;
        }
    }

    private static bool IsInsideXZ(Vector3 point, Bounds bounds)
    {
        return point.x >= bounds.min.x && point.x <= bounds.max.x &&
               point.z >= bounds.min.z && point.z <= bounds.max.z;
    }

    private static bool HasMinSpacing(Vector3 candidate, List<Vector3> existingPoints, float minSpacing)
    {
        float minSqr = minSpacing * minSpacing;
        for (int i = 0; i < existingPoints.Count; i++)
        {
            if ((candidate - existingPoints[i]).sqrMagnitude < minSqr)
                return false;
        }
        return true;
    }
}
