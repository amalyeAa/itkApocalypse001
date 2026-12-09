using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Menyeragamkan seluruh elemen UI Canvas (Main Menu, HUD, Inventory, Pause, Game Over,
/// Notifikasi Stage, Supply/Wood Payment, Survival Guide, Ending) ke tema Putih - Merah - Hitam
/// tanpa warna biru serta memperbesar panel, font, tombol, dan padding.
/// </summary>
public static class ITKUIThemeTool
{
    public static readonly Color CrimsonRed = new Color(0.55f, 0.08f, 0.08f, 1f);
    public static readonly Color CrimsonBright = new Color(0.74f, 0.12f, 0.12f, 1f);
    public static readonly Color CrimsonDark = new Color(0.36f, 0.05f, 0.05f, 1f);
    public static readonly Color PanelWhite = new Color(0.97f, 0.96f, 0.96f, 0.97f);
    public static readonly Color PanelWhiteSoft = new Color(0.96f, 0.95f, 0.95f, 0.92f);
    public static readonly Color PanelWhiteSubtle = new Color(0.92f, 0.91f, 0.91f, 0.96f);
    public static readonly Color TextBlack = new Color(0.08f, 0.08f, 0.08f, 1f);
    public static readonly Color TextWhite = new Color(1.0f, 1.0f, 1.0f, 1f);
    public static readonly Color BackdropDim = new Color(0.05f, 0.02f, 0.02f, 0.72f);
    public static readonly Color BorderRed = new Color(0.62f, 0.09f, 0.09f, 1f);
    public static readonly Color DisabledGray = new Color(0.48f, 0.45f, 0.45f, 0.85f);

    [MenuItem("Tools/ITK Apocalypse/Apply Unified Red-White-Black UI Theme (Current Scene)")]
    public static void ApplyThemeToCurrentScene()
    {
        int styledObjects = ApplyThemeSilent();
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Unified UI Theme",
            $"Tema Putih-Merah-Hitam berhasil diterapkan ke {styledObjects} elemen UI di scene aktif (bar Health, Hunger, dan Stamina tetap dipertahankan).\n\nTekan Ctrl + S untuk menyimpan scene!",
            "OK"
        );
    }

    [MenuItem("Tools/ITK Apocalypse/Restore Original Health, Hunger & Stamina Bars")]
    public static void RestoreOriginalSurvivalBars()
    {
        SurvivalStats stats = Object.FindAnyObjectByType<SurvivalStats>();

        Slider healthBar = stats != null && stats.healthBar != null
            ? stats.healthBar
            : FindSliderByNames("HelathBar", "HealthBar");
        Slider hungerBar = stats != null && stats.hungerBar != null
            ? stats.hungerBar
            : FindSliderByNames("HungerBar");
        Slider staminaBar = stats != null && stats.staminaBar != null
            ? stats.staminaBar
            : FindSliderByNames("StaminaBar");

        int restored = 0;
        restored += RestoreSliderBar(healthBar, new Vector2(310f, 55f), new Color(0.2226925f, 0.7132075f, 0.19243142f, 1f));
        restored += RestoreSliderBar(hungerBar, new Vector2(310f, 55f), new Color(0.87169814f, 0.75658584f, 0.34045565f, 1f));
        restored += RestoreSliderBar(staminaBar, new Vector2(1909f, 55f), new Color(0.23899603f, 0.5013285f, 0.7584905f, 1f));

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Restore Survival Bars",
            $"Bar Health, Hunger, dan Stamina berhasil dikembalikan ke warna dan ukuran aslinya ({restored} bar dipulihkan).\n\nTekan Ctrl + S untuk menyimpan scene!",
            "OK"
        );
    }

    public static int ApplyThemeSilent()
    {
        int styled = 0;

        styled += NormalizeCanvasScalers();
        styled += StyleMainMenuIfPresent();
        styled += StyleGameplayHudAndModalsIfPresent();
        styled += PurgeBlueInScreenSpaceCanvases();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return styled;
    }

    public static void StylePrimaryButton(Button btn, float width, float height, float fontSize)
    {
        if (btn == null)
            return;

        Undo.RecordObject(btn, "Style Primary Button");
        Image img = btn.GetComponent<Image>();
        if (img != null)
        {
            Undo.RecordObject(img, "Style Primary Button Image");
            img.color = CrimsonRed;
            EditorUtility.SetDirty(img);
        }

        ColorBlock cb = btn.colors;
        cb.normalColor = TextWhite;
        cb.highlightedColor = new Color(1f, 0.82f, 0.82f, 1f);
        cb.pressedColor = new Color(0.75f, 0.55f, 0.55f, 1f);
        cb.selectedColor = TextWhite;
        cb.disabledColor = DisabledGray;
        cb.colorMultiplier = 1f;
        btn.colors = cb;

        Outline outline = EnsureOutline(btn.gameObject, TextWhite, 1.5f);
        if (outline != null)
            EditorUtility.SetDirty(outline);

        SetRectSize(btn.GetComponent<RectTransform>(), width, height);

        TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            Undo.RecordObject(label, "Style Primary Button Label");
            label.color = TextWhite;
            label.fontStyle = FontStyles.Bold;
            label.fontSize = fontSize;
            label.textWrappingMode = TextWrappingModes.Normal;
            EditorUtility.SetDirty(label);
        }

        EditorUtility.SetDirty(btn);
    }

    public static void StyleSecondaryButton(Button btn, float width, float height, float fontSize)
    {
        if (btn == null)
            return;

        Undo.RecordObject(btn, "Style Secondary Button");
        Image img = btn.GetComponent<Image>();
        if (img != null)
        {
            Undo.RecordObject(img, "Style Secondary Button Image");
            img.color = PanelWhite;
            EditorUtility.SetDirty(img);
        }

        ColorBlock cb = btn.colors;
        cb.normalColor = TextWhite;
        cb.highlightedColor = new Color(0.98f, 0.88f, 0.88f, 1f);
        cb.pressedColor = new Color(0.90f, 0.78f, 0.78f, 1f);
        cb.selectedColor = TextWhite;
        cb.disabledColor = DisabledGray;
        cb.colorMultiplier = 1f;
        btn.colors = cb;

        Outline outline = EnsureOutline(btn.gameObject, BorderRed, 2.5f);
        if (outline != null)
            EditorUtility.SetDirty(outline);

        SetRectSize(btn.GetComponent<RectTransform>(), width, height);

        TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            Undo.RecordObject(label, "Style Secondary Button Label");
            label.color = CrimsonRed;
            label.fontStyle = FontStyles.Bold;
            label.fontSize = fontSize;
            label.textWrappingMode = TextWrappingModes.Normal;
            EditorUtility.SetDirty(label);
        }

        EditorUtility.SetDirty(btn);
    }

    public static void StyleWhiteCard(GameObject card, Color bg, float outlineWidth = 2.5f)
    {
        if (card == null)
            return;

        Image img = card.GetComponent<Image>();
        if (img != null)
        {
            Undo.RecordObject(img, "Style White Card");
            img.color = bg;
            EditorUtility.SetDirty(img);
        }

        Outline outline = EnsureOutline(card, BorderRed, outlineWidth);
        if (outline != null)
            EditorUtility.SetDirty(outline);
    }

    public static bool IsBlueish(Color c)
    {
        return c.b > c.r + 0.04f && c.b > 0.12f;
    }

    private static int NormalizeCanvasScalers()
    {
        int count = 0;
        Canvas[] canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);

        foreach (Canvas canvas in canvases)
        {
            if (canvas == null || canvas.renderMode == RenderMode.WorldSpace)
                continue;

            CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler == null)
                scaler = canvas.gameObject.AddComponent<CanvasScaler>();

            Undo.RecordObject(scaler, "Normalize CanvasScaler");
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            EditorUtility.SetDirty(scaler);
            count++;
        }

        return count;
    }

    private static int StyleMainMenuIfPresent()
    {
        MainMenuManager menuManager = Object.FindAnyObjectByType<MainMenuManager>();
        if (menuManager == null)
            return 0;

        int count = 0;

        GameObject menuPanel = GameObject.Find("MainMenuPanel");
        if (menuPanel != null)
        {
            Image panelImg = menuPanel.GetComponent<Image>();
            if (panelImg != null)
            {
                Undo.RecordObject(panelImg, "Style MainMenuPanel");
                panelImg.color = new Color(0.55f, 0.55f, 0.55f, 1f);
                panelImg.raycastTarget = false;
                EditorUtility.SetDirty(panelImg);
                count++;
            }
        }

        // Biarkan teks judul lama nonaktif jika masih ada agar tidak menduplikasi gambar MainMenu-UI
        GameObject titleObj = GameObject.Find("GameTittle");
        if (titleObj != null && titleObj.activeSelf)
        {
            Undo.RecordObject(titleObj, "Hide Legacy Main Menu Title");
            titleObj.SetActive(false);
            EditorUtility.SetDirty(titleObj);
            count++;
        }

        GameObject subtitleObj = GameObject.Find("Subtittle");
        if (subtitleObj != null && subtitleObj.activeSelf)
        {
            Undo.RecordObject(subtitleObj, "Hide Legacy Main Menu Subtitle");
            subtitleObj.SetActive(false);
            EditorUtility.SetDirty(subtitleObj);
            count++;
        }

        Button[] buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include);
        foreach (Button btn in buttons)
        {
            if (btn == null || IsInsideModalPanel(btn.transform))
                continue;

            StylePrimaryButton(btn, 480f, 68f, 30f);

            RectTransform rt = btn.GetComponent<RectTransform>();
            if (rt != null)
            {
                Undo.RecordObject(rt, "Align Main Menu Button");
                rt.anchorMin = new Vector2(0f, 0.5f);
                rt.anchorMax = new Vector2(0f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);

                if (btn.gameObject.name == "PlayButton")
                    rt.anchoredPosition = new Vector2(70f, 20f);
                else if (btn.gameObject.name == "SurvivalGuideButton")
                    rt.anchoredPosition = new Vector2(70f, -70f);
                else if (btn.gameObject.name == "QuitButton")
                    rt.anchoredPosition = new Vector2(70f, -160f);

                EditorUtility.SetDirty(rt);
            }
            count++;
        }

        return count;
    }

    private static int StyleGameplayHudAndModalsIfPresent()
    {
        int count = 0;

        // 1. Inventory Panel & Uniform Slots (Health, Hunger, Stamina bars sengaja dipertahankan aslinya)
        InventoryManager inventory = Object.FindAnyObjectByType<InventoryManager>();
        GameObject invPanel = GameObject.Find("InventoryPanel");
        if (invPanel != null && inventory != null)
        {
            count += StyleInventoryPanelWithSlots(invPanel, inventory);
        }

        // 2. Survival Cycle HUD (Day, Time, Phase, Stage & Zombie Kill Progress, Completion Banner)
        SurvivalCycleManager cycle = Object.FindAnyObjectByType<SurvivalCycleManager>();
        if (cycle != null)
        {
            count += PlaceAndStyleHudText(cycle.dayText, TextWhite, 28f, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -142f), new Vector2(240f, 38f), TextAlignmentOptions.MidlineLeft);
            count += PlaceAndStyleHudText(cycle.survivalProgressText, TextWhite, 20f, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -186f), new Vector2(460f, 72f), TextAlignmentOptions.TopLeft);
            count += PlaceAndStyleHudText(cycle.zombieKillProgressText, CrimsonBright, 20f, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -262f), new Vector2(360f, 36f), TextAlignmentOptions.MidlineLeft);

            count += PlaceAndStyleHudText(cycle.phaseText, CrimsonBright, 22f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(240f, 36f), TextAlignmentOptions.Center);
            count += PlaceAndStyleHudText(cycle.timeText, PanelWhite, 28f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(240f, 40f), TextAlignmentOptions.Center);

            EnsureTextOutline(cycle.dayText);
            EnsureTextOutline(cycle.survivalProgressText);
            EnsureTextOutline(cycle.phaseText);
            EnsureTextOutline(cycle.timeText);

            if (cycle.completionPanel != null)
            {
                Image compImg = cycle.completionPanel.GetComponent<Image>();
                if (compImg != null)
                {
                    Undo.RecordObject(compImg, "Style Completion Panel");
                    compImg.color = CrimsonRed;
                    EditorUtility.SetDirty(compImg);
                }

                Outline compOutline = EnsureOutline(cycle.completionPanel, TextWhite, 2.5f);
                if (compOutline != null)
                    EditorUtility.SetDirty(compOutline);

                SetRectSize(cycle.completionPanel.GetComponent<RectTransform>(), 660f, 130f);
                count++;
            }

            if (cycle.completionText != null)
            {
                Undo.RecordObject(cycle.completionText, "Style Completion Text");
                cycle.completionText.color = TextWhite;
                cycle.completionText.fontSize = 22f;
                cycle.completionText.fontStyle = FontStyles.Bold;
                cycle.completionText.textWrappingMode = TextWrappingModes.Normal;
                SetRectSize(cycle.completionText.rectTransform, 610f, 100f);
                EditorUtility.SetDirty(cycle.completionText);
                count++;
            }
        }

        // 3. Interaction Prompt
        InteractionSystem interaction = Object.FindAnyObjectByType<InteractionSystem>();
        if (interaction != null && interaction.interactionText != null)
        {
            count += StyleInteractionPrompt(interaction.interactionText);
        }
        else
        {
            GameObject interactionObj = GameObject.Find("InteractionText");
            if (interactionObj != null)
                count += StyleInteractionPrompt(interactionObj);
        }

        // 4. Pause Menu sengaja TIDAK diubah agar susunan manual user tetap aman
        // (Gunakan menu 'Fix Pause Button Labels' jika label tombol Pause sempat bergeser)

        // 5. Game Over Panel + Wood Revive (bebas tumpang tindih)
        GameOverManager gameOver = Object.FindAnyObjectByType<GameOverManager>();
        if (gameOver != null && gameOver.gameOverPanel != null)
        {
            count += StyleGameOverPanel(gameOver.gameOverPanel);
        }

        return count;
    }

    private static int StyleInventoryPanelWithSlots(GameObject invPanel, InventoryManager inventory)
    {
        int count = 0;
        StyleWhiteCard(invPanel, PanelWhiteSoft, 2.5f);

        RectTransform panelRect = invPanel.GetComponent<RectTransform>();
        if (panelRect != null)
        {
            Undo.RecordObject(panelRect, "Position InventoryPanel Top-Right");
            panelRect.anchorMin = new Vector2(1f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(1f, 1f);
            panelRect.anchoredPosition = new Vector2(-16f, -16f);
            panelRect.sizeDelta = new Vector2(220f, 174f);
            EditorUtility.SetDirty(panelRect);
        }

        VerticalLayoutGroup vlg = invPanel.GetComponent<VerticalLayoutGroup>();
        if (vlg == null)
            vlg = Undo.AddComponent<VerticalLayoutGroup>(invPanel);
        else
            Undo.RecordObject(vlg, "Configure Inventory VerticalLayoutGroup");

        vlg.padding = new RectOffset(10, 10, 10, 10);
        vlg.spacing = 6f;
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        EditorUtility.SetDirty(vlg);

        ContentSizeFitter fitter = invPanel.GetComponent<ContentSizeFitter>();
        if (fitter == null)
            fitter = Undo.AddComponent<ContentSizeFitter>(invPanel);
        else
            Undo.RecordObject(fitter, "Configure Inventory ContentSizeFitter");

        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        EditorUtility.SetDirty(fitter);

        count += WrapAndStyleInventorySlot(invPanel.transform, "Slot_Food", inventory.foodCountText, TextBlack, 16f, 0);
        count += WrapAndStyleInventorySlot(invPanel.transform, "Slot_Bandage", inventory.bandageCountText, TextBlack, 16f, 1);
        count += WrapAndStyleInventorySlot(invPanel.transform, "Slot_Wood", inventory.woodCountText, TextBlack, 16f, 2);
        count += WrapAndStyleInventorySlot(invPanel.transform, "Slot_WoodDurability", inventory.woodDurabilityText, CrimsonRed, 14f, 3);

        if (panelRect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
        }

        return count;
    }

    private static int WrapAndStyleInventorySlot(
        Transform panelTransform,
        string slotName,
        TMP_Text textComp,
        Color textColor,
        float fontSize,
        int siblingIndex)
    {
        if (textComp == null)
            return 0;

        Transform slotTransform = panelTransform.Find(slotName);
        GameObject slotGo;

        if (slotTransform != null)
        {
            slotGo = slotTransform.gameObject;
        }
        else
        {
            slotGo = new GameObject(slotName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            Undo.RegisterCreatedObjectUndo(slotGo, "Create Inventory Slot");
            slotGo.transform.SetParent(panelTransform, false);
        }

        slotGo.transform.SetSiblingIndex(siblingIndex);

        Image slotImg = slotGo.GetComponent<Image>();
        if (slotImg == null)
            slotImg = Undo.AddComponent<Image>(slotGo);
        else
            Undo.RecordObject(slotImg, "Style Inventory Slot");

        slotImg.color = PanelWhiteSubtle;
        EditorUtility.SetDirty(slotImg);
        EnsureOutline(slotGo, BorderRed, 1.5f);

        LayoutElement le = slotGo.GetComponent<LayoutElement>();
        if (le == null)
            le = Undo.AddComponent<LayoutElement>(slotGo);
        else
            Undo.RecordObject(le, "Size Inventory Slot");

        le.minHeight = 34f;
        le.preferredHeight = 34f;
        EditorUtility.SetDirty(le);

        RectTransform slotRect = slotGo.GetComponent<RectTransform>();
        if (slotRect != null)
        {
            Undo.RecordObject(slotRect, "Set Slot Height");
            slotRect.sizeDelta = new Vector2(0f, 34f);
            EditorUtility.SetDirty(slotRect);
        }

        if (textComp.transform.parent != slotGo.transform)
        {
            Undo.SetTransformParent(textComp.transform, slotGo.transform, "Move Text Into Inventory Slot");
        }

        Undo.RecordObject(textComp.rectTransform, "Stretch Inventory Slot Text");
        textComp.rectTransform.anchorMin = Vector2.zero;
        textComp.rectTransform.anchorMax = Vector2.one;
        textComp.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        textComp.rectTransform.offsetMin = new Vector2(10f, 3f);
        textComp.rectTransform.offsetMax = new Vector2(-10f, -3f);
        EditorUtility.SetDirty(textComp.rectTransform);

        Undo.RecordObject(textComp, "Style Inventory Slot Text");
        textComp.color = textColor;
        textComp.fontSize = fontSize;
        textComp.fontStyle = FontStyles.Bold;
        textComp.alignment = TextAlignmentOptions.MidlineLeft;
        textComp.enableAutoSizing = true;
        textComp.fontSizeMin = 11f;
        textComp.fontSizeMax = fontSize;
        textComp.textWrappingMode = TextWrappingModes.NoWrap;
        EditorUtility.SetDirty(textComp);

        return 1;
    }

    private static int StyleInteractionPrompt(GameObject promptObj)
    {
        int count = 0;
        Image img = promptObj.GetComponent<Image>();
        if (img != null)
        {
            Undo.RecordObject(img, "Style Interaction Backdrop");
            img.color = PanelWhiteSoft;
            EditorUtility.SetDirty(img);
            EnsureOutline(promptObj, BorderRed, 2f);
            count++;
        }

        TMP_Text[] texts = promptObj.GetComponentsInChildren<TMP_Text>(true);
        foreach (TMP_Text txt in texts)
        {
            if (txt == null) continue;
            Undo.RecordObject(txt, "Style Interaction Text");
            txt.color = img != null ? TextBlack : TextWhite;
            txt.fontStyle = FontStyles.Bold;
            txt.fontSize = 22f;
            SetRectSize(txt.rectTransform, 380f, 44f);
            EnsureTextOutline(txt);
            EditorUtility.SetDirty(txt);
            count++;
        }

        return count;
    }

    [MenuItem("Tools/ITK Apocalypse/Fix Pause Button Labels (Restore Stretched Text)")]
    public static void FixPauseButtonLabels()
    {
        PauseMenu pauseMenu = Object.FindAnyObjectByType<PauseMenu>();
        if (pauseMenu == null || pauseMenu.pausePanel == null)
        {
            EditorUtility.DisplayDialog("ITK Apocalypse - Pause Menu", "PausePanel tidak ditemukan di scene aktif.", "OK");
            return;
        }

        int fixedCount = 0;
        Button[] buttons = pauseMenu.pausePanel.GetComponentsInChildren<Button>(true);
        foreach (Button btn in buttons)
        {
            if (btn == null) continue;
            TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
            if (label == null) continue;

            RectTransform rt = label.rectTransform;
            Undo.RecordObject(rt, "Restore Pause Button Label Rect");
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            EditorUtility.SetDirty(rt);

            Undo.RecordObject(label, "Restore Pause Button Label Style");
            label.color = TextWhite;
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = 26f;
            EditorUtility.SetDirty(label);
            fixedCount++;
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Pause Menu",
            $"Label pada {fixedCount} tombol Pause Menu berhasil dikembalikan ke tengah tombol.\nTekan Ctrl + S untuk menyimpan scene!",
            "OK"
        );
    }

    private static int StyleGameOverPanel(GameObject gameOverPanel)
    {
        int count = 0;

        RectTransform panelRect = gameOverPanel.GetComponent<RectTransform>();
        if (panelRect != null)
        {
            Undo.RecordObject(panelRect, "Resize GameOverPanel");
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            panelRect.sizeDelta = new Vector2(760f, 460f);
            EditorUtility.SetDirty(panelRect);
        }

        StyleWhiteCard(gameOverPanel, PanelWhite, 3f);
        count++;

        TMP_Text[] texts = gameOverPanel.GetComponentsInChildren<TMP_Text>(true);
        foreach (TMP_Text txt in texts)
        {
            if (txt == null || txt.GetComponentInParent<Button>() != null)
                continue;

            Undo.RecordObject(txt, "Style GameOver Text");
            RectTransform rt = txt.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            txt.alignment = TextAlignmentOptions.Center;
            txt.overflowMode = TextOverflowModes.Overflow;

            string n = txt.gameObject.name;
            if (n == "GameOverTittle")
            {
                txt.color = CrimsonRed;
                txt.fontStyle = FontStyles.Bold;
                txt.fontSize = 48f;
                txt.enableAutoSizing = true;
                txt.fontSizeMin = 32f;
                txt.fontSizeMax = 52f;
                txt.textWrappingMode = TextWrappingModes.NoWrap;
                rt.anchoredPosition = new Vector2(0f, 164f);
                rt.sizeDelta = new Vector2(680f, 60f);
            }
            else if (n == "GameOverDescription")
            {
                txt.color = TextBlack;
                txt.fontStyle = FontStyles.Normal;
                txt.fontSize = 22f;
                txt.enableAutoSizing = true;
                txt.fontSizeMin = 16f;
                txt.fontSizeMax = 24f;
                txt.textWrappingMode = TextWrappingModes.Normal;
                rt.anchoredPosition = new Vector2(0f, 108f);
                rt.sizeDelta = new Vector2(660f, 38f);
            }
            else if (n == "ReviveWoodStatusText")
            {
                txt.color = CrimsonRed;
                txt.fontStyle = FontStyles.Bold;
                txt.fontSize = 19f;
                txt.enableAutoSizing = true;
                txt.fontSizeMin = 14f;
                txt.fontSizeMax = 20f;
                txt.textWrappingMode = TextWrappingModes.Normal;
                rt.anchoredPosition = new Vector2(0f, -60f);
                rt.sizeDelta = new Vector2(660f, 68f);
            }

            EditorUtility.SetDirty(txt);
            count++;
        }

        Button[] buttons = gameOverPanel.GetComponentsInChildren<Button>(true);
        foreach (Button btn in buttons)
        {
            if (btn == null) continue;

            RectTransform rt = btn.GetComponent<RectTransform>();
            if (rt != null)
            {
                Undo.RecordObject(rt, "Position GameOver Button");
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);

                if (btn.gameObject.name == "RestartButtonGO")
                {
                    StylePrimaryButton(btn, 300f, 56f, 22f);
                    rt.anchoredPosition = new Vector2(-162f, 28f);
                    ConfigureGameOverButtonLabel(btn, 16f, 24f);
                }
                else if (btn.gameObject.name == "QuitButtonGO")
                {
                    StyleSecondaryButton(btn, 300f, 56f, 22f);
                    rt.anchoredPosition = new Vector2(162f, 28f);
                    ConfigureGameOverButtonLabel(btn, 16f, 24f);
                }
                else if (btn.gameObject.name == "ReviveWithWoodButton")
                {
                    StyleSecondaryButton(btn, 210f, 54f, 18f);
                    rt.anchoredPosition = new Vector2(-230f, -158f);
                    ConfigureGameOverButtonLabel(btn, 13f, 18f);
                }
                else if (btn.gameObject.name == "ReviveWithMidtransButton")
                {
                    StylePrimaryButton(btn, 220f, 54f, 18f);
                    rt.anchoredPosition = new Vector2(0f, -158f);
                    ConfigureGameOverButtonLabel(btn, 13f, 18f);
                }
                else if (btn.gameObject.name == "TopUpCoinGameOverButton")
                {
                    StyleSecondaryButton(btn, 210f, 54f, 18f);
                    rt.anchoredPosition = new Vector2(230f, -158f);
                    ConfigureGameOverButtonLabel(btn, 13f, 18f);
                }

                EditorUtility.SetDirty(rt);
            }
            count++;
        }

        return count;
    }

    private static void ConfigureGameOverButtonLabel(Button btn, float minSize, float maxSize)
    {
        TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
        if (label == null)
            return;

        Undo.RecordObject(label.rectTransform, "Stretch GameOver Button Label");
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        label.rectTransform.anchoredPosition = Vector2.zero;
        label.rectTransform.offsetMin = new Vector2(12f, 6f);
        label.rectTransform.offsetMax = new Vector2(-12f, -6f);
        EditorUtility.SetDirty(label.rectTransform);

        Undo.RecordObject(label, "Configure GameOver Button Label TMP");
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.enableAutoSizing = true;
        label.fontSizeMin = minSize;
        label.fontSizeMax = maxSize;
        EditorUtility.SetDirty(label);
    }

    private static int PlaceAndStyleHudText(
        TMP_Text txt,
        Color color,
        float fontSize,
        Vector2 anchor,
        Vector2 pivot,
        Vector2 anchoredPos,
        Vector2 sizeDelta,
        TextAlignmentOptions alignment)
    {
        if (txt == null)
            return 0;

        Undo.RecordObject(txt, "Style HUD Text");
        txt.color = color;
        txt.fontSize = fontSize;
        txt.fontStyle |= FontStyles.Bold;
        txt.alignment = alignment;
        txt.textWrappingMode = TextWrappingModes.Normal;

        RectTransform rt = txt.rectTransform;
        Undo.RecordObject(rt, "Position HUD Text");
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;

        EditorUtility.SetDirty(rt);
        EditorUtility.SetDirty(txt);
        return 1;
    }

    private static void EnsureTextOutline(TMP_Text txt)
    {
        if (txt == null)
            return;

        if (txt.GetComponentInParent<Image>() == null)
        {
            txt.outlineWidth = Mathf.Max(txt.outlineWidth, 0.18f);
            txt.outlineColor = TextBlack;
            EditorUtility.SetDirty(txt);
        }
    }

    private static void SetRectSize(RectTransform rect, float width, float height)
    {
        if (rect == null)
            return;

        bool stretchX = !Mathf.Approximately(rect.anchorMin.x, rect.anchorMax.x);
        bool stretchY = !Mathf.Approximately(rect.anchorMin.y, rect.anchorMax.y);

        Vector2 size = rect.sizeDelta;
        bool changed = false;

        if (!stretchX)
        {
            size.x = width;
            changed = true;
        }

        if (!stretchY)
        {
            size.y = height;
            changed = true;
        }

        if (changed)
        {
            Undo.RecordObject(rect, "Resize UI Element");
            rect.sizeDelta = size;
            EditorUtility.SetDirty(rect);
        }
    }

    private static Slider FindSliderByNames(params string[] names)
    {
        foreach (string n in names)
        {
            GameObject go = GameObject.Find(n);
            if (go != null)
            {
                Slider s = go.GetComponent<Slider>();
                if (s != null)
                    return s;
            }
        }
        return null;
    }

    private static int RestoreSliderBar(Slider slider, Vector2 originalSize, Color originalFillColor)
    {
        if (slider == null)
            return 0;

        RectTransform rect = slider.GetComponent<RectTransform>();
        if (rect != null)
        {
            Undo.RecordObject(rect, "Restore Survival Bar Size");
            rect.sizeDelta = originalSize;
            EditorUtility.SetDirty(rect);
        }

        Image[] images = slider.GetComponentsInChildren<Image>(true);
        foreach (Image img in images)
        {
            if (img == null)
                continue;

            Undo.RecordObject(img, "Restore Survival Bar Color");
            bool isFill = slider.fillRect != null &&
                          (img.rectTransform == slider.fillRect || img.transform.IsChildOf(slider.fillRect));
            img.color = isFill ? originalFillColor : Color.white;
            EditorUtility.SetDirty(img);
        }

        Outline[] outlines = slider.GetComponentsInChildren<Outline>(true);
        foreach (Outline ol in outlines)
        {
            if (ol != null)
                Undo.DestroyObjectImmediate(ol);
        }

        return 1;
    }

    private static int StyleHudText(TMP_Text txt, Color color, float minFontSize, float minWidth, float minHeight, bool bold)
    {
        if (txt == null)
            return 0;

        Undo.RecordObject(txt, "Style HUD Text");
        txt.color = color;
        txt.fontSize = Mathf.Max(txt.fontSize, minFontSize);
        if (bold)
            txt.fontStyle |= FontStyles.Bold;
        txt.textWrappingMode = TextWrappingModes.Normal;
        EnsureMinRectSize(txt.rectTransform, minWidth, minHeight);
        EditorUtility.SetDirty(txt);
        return 1;
    }

    private static void EnsureTextBackdropOrOutline(TMP_Text txt)
    {
        if (txt == null)
            return;

        if (txt.GetComponentInParent<Image>() == null)
        {
            txt.outlineWidth = Mathf.Max(txt.outlineWidth, 0.18f);
            txt.outlineColor = TextBlack;
            EditorUtility.SetDirty(txt);
        }
    }

    private static int PurgeBlueInScreenSpaceCanvases()
    {
        int count = 0;
        Canvas[] canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
        SurvivalStats stats = Object.FindAnyObjectByType<SurvivalStats>();

        foreach (Canvas canvas in canvases)
        {
            if (canvas == null || canvas.renderMode == RenderMode.WorldSpace)
                continue;

            Image[] images = canvas.GetComponentsInChildren<Image>(true);
            foreach (Image img in images)
            {
                if (img == null || IsInsideSurvivalStatusBar(img.transform, stats) || !IsBlueish(img.color))
                    continue;

                Undo.RecordObject(img, "Purge Blue UI Image");
                bool saturated = (img.color.b - Mathf.Min(img.color.r, img.color.g)) > 0.18f;
                img.color = saturated ? CrimsonRed : new Color(PanelWhite.r, PanelWhite.g, PanelWhite.b, img.color.a);
                EditorUtility.SetDirty(img);
                count++;
            }

            TMP_Text[] texts = canvas.GetComponentsInChildren<TMP_Text>(true);
            foreach (TMP_Text txt in texts)
            {
                if (txt == null || IsInsideSurvivalStatusBar(txt.transform, stats) || !IsBlueish(txt.color))
                    continue;

                Undo.RecordObject(txt, "Purge Blue UI Text");
                txt.color = CrimsonRed;
                EditorUtility.SetDirty(txt);
                count++;
            }

            Selectable[] selectables = canvas.GetComponentsInChildren<Selectable>(true);
            foreach (Selectable sel in selectables)
            {
                if (sel == null || IsInsideSurvivalStatusBar(sel.transform, stats))
                    continue;

                ColorBlock cb = sel.colors;
                if (IsBlueish(cb.normalColor) || IsBlueish(cb.highlightedColor) || IsBlueish(cb.pressedColor) || IsBlueish(cb.selectedColor))
                {
                    Undo.RecordObject(sel, "Purge Blue Selectable Colors");
                    if (IsBlueish(cb.normalColor)) cb.normalColor = TextWhite;
                    if (IsBlueish(cb.highlightedColor)) cb.highlightedColor = new Color(1f, 0.85f, 0.85f, 1f);
                    if (IsBlueish(cb.pressedColor)) cb.pressedColor = new Color(0.75f, 0.55f, 0.55f, 1f);
                    if (IsBlueish(cb.selectedColor)) cb.selectedColor = TextWhite;
                    sel.colors = cb;
                    EditorUtility.SetDirty(sel);
                    count++;
                }
            }

            Outline[] outlines = canvas.GetComponentsInChildren<Outline>(true);
            foreach (Outline ol in outlines)
            {
                if (ol == null || IsInsideSurvivalStatusBar(ol.transform, stats) || !IsBlueish(ol.effectColor))
                    continue;

                Undo.RecordObject(ol, "Purge Blue UI Outline");
                ol.effectColor = BorderRed;
                EditorUtility.SetDirty(ol);
                count++;
            }
        }

        return count;
    }

    private static bool IsInsideSurvivalStatusBar(Transform t, SurvivalStats stats)
    {
        Transform cur = t;
        while (cur != null)
        {
            if (stats != null)
            {
                if ((stats.healthBar != null && cur == stats.healthBar.transform) ||
                    (stats.hungerBar != null && cur == stats.hungerBar.transform) ||
                    (stats.staminaBar != null && cur == stats.staminaBar.transform))
                {
                    return true;
                }
            }

            string n = cur.name;
            if (n.Equals("HelathBar", System.StringComparison.OrdinalIgnoreCase) ||
                n.Equals("HealthBar", System.StringComparison.OrdinalIgnoreCase) ||
                n.Equals("HungerBar", System.StringComparison.OrdinalIgnoreCase) ||
                n.Equals("StaminaBar", System.StringComparison.OrdinalIgnoreCase) ||
                n.Equals("PausePanel", System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            cur = cur.parent;
        }
        return false;
    }

    private static bool IsInsideModalPanel(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n == "SurvivalGuidePanel" || n == "ShopAndPaymentPanel" || n == "TopUpCoinPanel" || n == "HistoryPanel" || n == "EvacuationEndingPanel" || n == "PausePanel" || n == "GameOverPanel" || n == "HudCoinPanel")
                return true;
            cur = cur.parent;
        }
        return false;
    }

    private static Outline EnsureOutline(GameObject go, Color color, float distance)
    {
        if (go == null)
            return null;

        Outline outline = go.GetComponent<Outline>();
        if (outline == null)
            outline = Undo.AddComponent<Outline>(go);
        else
            Undo.RecordObject(outline, "Update UI Outline");

        outline.effectColor = color;
        outline.effectDistance = new Vector2(distance, -distance);
        return outline;
    }

    private static void EnsureMinRectSize(RectTransform rect, float minW, float minH)
    {
        if (rect == null)
            return;

        // Jangan mengubah sizeDelta jika RectTransform sedang di-stretch penuh pada sumbu tersebut
        bool stretchX = !Mathf.Approximately(rect.anchorMin.x, rect.anchorMax.x);
        bool stretchY = !Mathf.Approximately(rect.anchorMin.y, rect.anchorMax.y);

        Vector2 size = rect.sizeDelta;
        bool changed = false;

        if (!stretchX && size.x < minW)
        {
            size.x = minW;
            changed = true;
        }

        if (!stretchY && size.y < minH)
        {
            size.y = minH;
            changed = true;
        }

        if (changed)
        {
            Undo.RecordObject(rect, "Enlarge UI Element");
            rect.sizeDelta = size;
            EditorUtility.SetDirty(rect);
        }
    }
}
