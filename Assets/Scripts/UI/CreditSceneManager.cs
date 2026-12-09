using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class CreditSceneManager : MonoBehaviour
{
    private const string PrefBgmVolumeKey = "ITK_BGM_Volume";
    private const string PrefBgmMutedKey = "ITK_BGM_Muted";

    [Header("Scene Transition")]
    public string mainMenuSceneName = "MainMenuu";

    [Header("Audio & Font")]
    public AudioClip creditBgmClip;
    public TMP_FontAsset creditFontAsset;
    [Range(0f, 1f)] public float defaultBgmVolume = 0.28f;

    [Header("Timing & Scroll")]
    public float fadeInDuration = 1.4f;
    public float scrollSpeed = 68f;
    public float finalHoldDuration = 2.8f;
    public float fadeOutDuration = 1.8f;

    private AudioSource bgmAudioSource;
    private float targetBgmVolume = 0.28f;

    private RectTransform scrollContainerRect;
    private RectTransform thankYouBlockRect;
    private CanvasGroup fadeCurtainGroup;
    private readonly List<AshSpeck> ashSpecks = new List<AshSpeck>();

    private struct AshSpeck
    {
        public RectTransform rect;
        public Vector2 velocity;
        public float phase;
    }

    void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        SetupBgmAudio();
        BuildCreditsUI();
        StartCoroutine(PlayCreditsSequence());
    }

    void Update()
    {
        // Gerakkan partikel abu halus agar latar tema survival terasa hidup dan sinematik
        float dt = Time.unscaledDeltaTime;
        for (int i = 0; i < ashSpecks.Count; i++)
        {
            AshSpeck speck = ashSpecks[i];
            if (speck.rect == null) continue;

            Vector2 pos = speck.rect.anchoredPosition;
            pos.x += (speck.velocity.x + Mathf.Sin(Time.unscaledTime * 0.9f + speck.phase) * 14f) * dt;
            pos.y += speck.velocity.y * dt;

            if (pos.y > 580f)
            {
                pos.y = -580f;
                pos.x = Random.Range(-940f, 940f);
            }

            speck.rect.anchoredPosition = pos;
        }
    }

    private void SetupBgmAudio()
    {
        if (creditBgmClip == null)
            return;

        bool ready = creditBgmClip.loadType == AudioClipLoadType.Streaming;
        if (!ready)
        {
            if (creditBgmClip.loadState == AudioDataLoadState.Unloaded)
                creditBgmClip.LoadAudioData();
            ready = creditBgmClip.loadState == AudioDataLoadState.Loaded;
        }

        bgmAudioSource = gameObject.AddComponent<AudioSource>();
        bgmAudioSource.clip = creditBgmClip;
        bgmAudioSource.loop = true;
        bgmAudioSource.playOnAwake = false;
        bgmAudioSource.spatialBlend = 0f;
        bgmAudioSource.priority = 128;
        bgmAudioSource.volume = 0f;

        bool isMuted = PlayerPrefs.GetInt(PrefBgmMutedKey, 0) == 1;
        float prefVol = PlayerPrefs.HasKey(PrefBgmVolumeKey)
            ? Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgmVolumeKey, defaultBgmVolume))
            : defaultBgmVolume;
        targetBgmVolume = isMuted ? 0f : prefVol;

        if (!isMuted && ready)
        {
            bgmAudioSource.Play();
        }
    }

    private void BuildCreditsUI()
    {
        GameObject canvasObj = new GameObject("CreditCanvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<GraphicRaycaster>();

        // 1. Background gelap tema zombie survival (#09080A)
        GameObject bgObj = CreateFullScreenObject("Background", canvasObj.transform);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.color = new Color(0.035f, 0.031f, 0.039f, 1f);
        bgImg.raycastTarget = false;

        // Subtle crimson bottom ambient glow
        GameObject glowObj = new GameObject("BottomCrimsonGlow", typeof(RectTransform), typeof(RawImage));
        glowObj.transform.SetParent(canvasObj.transform, false);
        RectTransform glowRect = glowObj.GetComponent<RectTransform>();
        glowRect.anchorMin = new Vector2(0f, 0f);
        glowRect.anchorMax = new Vector2(1f, 0f);
        glowRect.pivot = new Vector2(0.5f, 0f);
        glowRect.anchoredPosition = Vector2.zero;
        glowRect.sizeDelta = new Vector2(0f, 360f);

        RawImage glowRaw = glowObj.GetComponent<RawImage>();
        glowRaw.texture = CreateVerticalGradientTexture(new Color(0.28f, 0.03f, 0.03f, 0.34f), new Color(0.28f, 0.03f, 0.03f, 0f));
        glowRaw.raycastTarget = false;

        // Subtle drifting ash particles di background
        CreateAshSpecks(canvasObj.transform, 28);

        // 2. Scroll Container (anchored at canvas center horizontally)
        GameObject scrollObj = new GameObject("CreditsScrollContainer", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        scrollObj.transform.SetParent(canvasObj.transform, false);
        scrollContainerRect = scrollObj.GetComponent<RectTransform>();
        scrollContainerRect.anchorMin = new Vector2(0.5f, 0.5f);
        scrollContainerRect.anchorMax = new Vector2(0.5f, 0.5f);
        scrollContainerRect.pivot = new Vector2(0.5f, 1f);
        scrollContainerRect.sizeDelta = new Vector2(1300f, 0f);

        VerticalLayoutGroup vlg = scrollObj.GetComponent<VerticalLayoutGroup>();
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.spacing = 0f;
        vlg.padding = new RectOffset(40, 40, 40, 40);

        ContentSizeFitter csf = scrollObj.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Warna tema
        Color titleColor = new Color(0.96f, 0.94f, 0.92f, 1f);
        Color headerColor = new Color(0.84f, 0.22f, 0.22f, 1f);
        Color subHeaderColor = new Color(0.76f, 0.74f, 0.74f, 1f);
        Color nameColor = new Color(0.97f, 0.96f, 0.95f, 1f);
        Color noteColor = new Color(0.72f, 0.71f, 0.73f, 1f);
        Color thankYouColor = new Color(0.98f, 0.90f, 0.88f, 1f);

        // === ISI CREDIT HARUS PERSIS SESUAI KETENTUAN ===
        AddCreditLine(scrollContainerRect, "CREDITS", 62f, FontStyles.Bold, titleColor, characterSpacing: 12f, bottomGap: 20f);
        AddDividerLine(scrollContainerRect, 320f, 3f, new Color(0.72f, 0.14f, 0.14f, 0.95f), bottomGap: 78f);

        AddCreditLine(scrollContainerRect, "GAME DESIGN & DEVELOPMENT", 26f, FontStyles.Bold, headerColor, characterSpacing: 4f, bottomGap: 14f);
        AddCreditLine(scrollContainerRect, "Amalia Rahmanda", 40f, FontStyles.Bold, nameColor, characterSpacing: 1.5f, bottomGap: 76f);

        AddCreditLine(scrollContainerRect, "ENVIRONMENT & BUILDING ASSETS", 26f, FontStyles.Bold, headerColor, characterSpacing: 4f, bottomGap: 14f);
        AddCreditLine(scrollContainerRect, "Junnior Marcellino Polla", 40f, FontStyles.Bold, nameColor, characterSpacing: 1.5f, bottomGap: 8f);
        AddCreditLine(scrollContainerRect, "(Informatics Student '23)", 28f, FontStyles.Normal, noteColor, characterSpacing: 1f, bottomGap: 76f);

        AddCreditLine(scrollContainerRect, "MUSIC & AUDIO", 26f, FontStyles.Bold, headerColor, characterSpacing: 4f, bottomGap: 16f);
        AddCreditLine(scrollContainerRect, "Original Soundtrack Composed by", 26f, FontStyles.Normal, subHeaderColor, characterSpacing: 1f, bottomGap: 8f);
        AddCreditLine(scrollContainerRect, "faxjri", 42f, FontStyles.Bold, nameColor, characterSpacing: 2f, bottomGap: 36f);

        AddCreditLine(scrollContainerRect, "Featured Tracks:", 25f, FontStyles.Bold, subHeaderColor, characterSpacing: 1.5f, bottomGap: 12f);
        AddCreditLine(scrollContainerRect, "\"Fragile Carbon\"", 32f, FontStyles.Italic, nameColor, characterSpacing: 1f, bottomGap: 8f);
        AddCreditLine(scrollContainerRect, "\"Beyond The Flesh\"", 32f, FontStyles.Italic, nameColor, characterSpacing: 1f, bottomGap: 8f);
        AddCreditLine(scrollContainerRect, "\"Memory Of Me\"", 32f, FontStyles.Italic, nameColor, characterSpacing: 1f, bottomGap: 40f);

        AddCreditLine(scrollContainerRect, "Sound Effects (SFX)", 26f, FontStyles.Bold, subHeaderColor, characterSpacing: 1.5f, bottomGap: 8f);
        AddCreditLine(scrollContainerRect, "AI-Assisted Audio Generation", 30f, FontStyles.Normal, nameColor, characterSpacing: 1f, bottomGap: 110f);

        AddDividerLine(scrollContainerRect, 240f, 2f, new Color(0.72f, 0.14f, 0.14f, 0.7f), bottomGap: 48f);
        thankYouBlockRect = AddCreditLine(scrollContainerRect, "THANKIIIEES FOR PLAYING!", 52f, FontStyles.Bold, thankYouColor, characterSpacing: 5f, bottomGap: 60f);

        // 3. Soft vertical gradient edge masks (top & bottom) agar teks muncul & hilang secara halus
        CreateEdgeMask("TopEdgeFade", canvasObj.transform, isTop: true, height: 170f);
        CreateEdgeMask("BottomEdgeFade", canvasObj.transform, isTop: false, height: 170f);

        // 4. Full-screen black fade curtain
        GameObject curtainObj = CreateFullScreenObject("FadeCurtain", canvasObj.transform);
        Image curtainImg = curtainObj.AddComponent<Image>();
        curtainImg.color = Color.black;
        curtainImg.raycastTarget = false;

        fadeCurtainGroup = curtainObj.AddComponent<CanvasGroup>();
        fadeCurtainGroup.alpha = 1f;
        fadeCurtainGroup.blocksRaycasts = false;
        fadeCurtainGroup.interactable = false;

        // Paksa rebuild layout agar ukuran scrollContainerRect & posisi thankYouBlockRect akurat
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(scrollContainerRect);

        // Mulai sedikit di bawah layar agar CREDITS masuk halus dari bawah ke atas
        scrollContainerRect.anchoredPosition = new Vector2(0f, -540f);
    }

    private RectTransform AddCreditLine(
        Transform parent,
        string content,
        float fontSize,
        FontStyles fontStyle,
        Color color,
        float characterSpacing,
        float bottomGap)
    {
        GameObject rowObj = new GameObject("CreditRow_" + content, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        rowObj.transform.SetParent(parent, false);

        TextMeshProUGUI tmp = rowObj.GetComponent<TextMeshProUGUI>();
        if (creditFontAsset != null)
            tmp.font = creditFontAsset;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = fontStyle;
        tmp.color = color;
        tmp.characterSpacing = characterSpacing;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;

        LayoutElement le = rowObj.GetComponent<LayoutElement>();
        le.preferredHeight = fontSize * 1.32f;

        if (bottomGap > 0f)
        {
            GameObject spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(parent, false);
            spacer.GetComponent<LayoutElement>().preferredHeight = bottomGap;
        }

        return rowObj.GetComponent<RectTransform>();
    }

    private void AddDividerLine(Transform parent, float width, float height, Color color, float bottomGap)
    {
        GameObject wrapper = new GameObject("DividerWrapper", typeof(RectTransform), typeof(LayoutElement));
        wrapper.transform.SetParent(parent, false);
        wrapper.GetComponent<LayoutElement>().preferredHeight = height;

        GameObject line = new GameObject("Divider", typeof(RectTransform), typeof(Image));
        line.transform.SetParent(wrapper.transform, false);
        RectTransform rt = line.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(width, height);

        Image img = line.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;

        if (bottomGap > 0f)
        {
            GameObject spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(parent, false);
            spacer.GetComponent<LayoutElement>().preferredHeight = bottomGap;
        }
    }

    private void CreateEdgeMask(string name, Transform parent, bool isTop, float height)
    {
        GameObject maskObj = new GameObject(name, typeof(RectTransform), typeof(RawImage));
        maskObj.transform.SetParent(parent, false);

        RectTransform rt = maskObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, isTop ? 1f : 0f);
        rt.anchorMax = new Vector2(1f, isTop ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, height);

        RawImage raw = maskObj.GetComponent<RawImage>();
        Color opaqueBg = new Color(0.035f, 0.031f, 0.039f, 1f);
        Color transparentBg = new Color(0.035f, 0.031f, 0.039f, 0f);
        raw.texture = isTop
            ? CreateVerticalGradientTexture(transparentBg, opaqueBg)
            : CreateVerticalGradientTexture(opaqueBg, transparentBg);
        raw.raycastTarget = false;
    }

    private void CreateAshSpecks(Transform parent, int count)
    {
        for (int i = 0; i < count; i++)
        {
            GameObject speckObj = new GameObject($"AshSpeck_{i}", typeof(RectTransform), typeof(Image));
            speckObj.transform.SetParent(parent, false);
            RectTransform rt = speckObj.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(Random.Range(-940f, 940f), Random.Range(-560f, 560f));
            float size = Random.Range(2.5f, 6.5f);
            rt.sizeDelta = new Vector2(size, size);

            Image img = speckObj.GetComponent<Image>();
            img.color = Random.value > 0.35f
                ? new Color(0.85f, 0.80f, 0.78f, Random.Range(0.08f, 0.22f))
                : new Color(0.88f, 0.30f, 0.14f, Random.Range(0.10f, 0.24f));
            img.raycastTarget = false;

            ashSpecks.Add(new AshSpeck
            {
                rect = rt,
                velocity = new Vector2(Random.Range(-10f, 10f), Random.Range(14f, 34f)),
                phase = Random.Range(0f, Mathf.PI * 2f)
            });
        }
    }

    private static Texture2D CreateVerticalGradientTexture(Color bottomColor, Color topColor)
    {
        const int height = 32;
        Texture2D tex = new Texture2D(1, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;

        for (int y = 0; y < height; y++)
        {
            float t = y / (float)(height - 1);
            tex.SetPixel(0, y, Color.Lerp(bottomColor, topColor, t));
        }

        tex.Apply();
        return tex;
    }

    private static GameObject CreateFullScreenObject(string name, Transform parent)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return obj;
    }

    private IEnumerator PlayCreditsSequence()
    {
        // Hitung target Y container agar blok THANKIIIEES FOR PLAYING! berhenti tepat di tengah vertikal layar (Y = 0)
        float targetY = 1200f;
        if (thankYouBlockRect != null)
        {
            // Pada pivot Y = 1, posisi tengah baris THANKIIIEES terhadap top container adalah thankYouBlockRect.anchoredPosition.y
            // sehingga saat container.y = -thankYouBlockRect.anchoredPosition.y, elemen tsb tepat di pusat layar (0, 0).
            targetY = -thankYouBlockRect.anchoredPosition.y;
        }

        // 1. Fade in visual + audio
        float elapsed = 0f;
        float speed = Mathf.Max(20f, scrollSpeed);
        while (elapsed < fadeInDuration)
        {
            float dt = Time.unscaledDeltaTime;
            elapsed += dt;
            float p = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, fadeInDuration));

            if (fadeCurtainGroup != null)
                fadeCurtainGroup.alpha = 1f - Mathf.SmoothStep(0f, 1f, p);

            if (bgmAudioSource != null)
                bgmAudioSource.volume = Mathf.Lerp(0f, targetBgmVolume, p);

            // Scroll sudah mulai perlahan saat fade in selesai separuh
            if (p > 0.35f)
            {
                Vector2 pos = scrollContainerRect.anchoredPosition;
                pos.y = Mathf.MoveTowards(pos.y, targetY, speed * dt);
                scrollContainerRect.anchoredPosition = pos;
            }

            yield return null;
        }

        if (fadeCurtainGroup != null)
            fadeCurtainGroup.alpha = 0f;
        if (bgmAudioSource != null)
            bgmAudioSource.volume = targetBgmVolume;

        // 2. Scroll halus seluruh credit hingga THANKIIIEES FOR PLAYING! berada di tengah layar
        while (scrollContainerRect != null && scrollContainerRect.anchoredPosition.y < targetY - 0.5f)
        {
            float dt = Time.unscaledDeltaTime;
            Vector2 pos = scrollContainerRect.anchoredPosition;
            pos.y = Mathf.MoveTowards(pos.y, targetY, speed * dt);
            scrollContainerRect.anchoredPosition = pos;
            yield return null;
        }

        if (scrollContainerRect != null)
        {
            Vector2 finalPos = scrollContainerRect.anchoredPosition;
            finalPos.y = targetY;
            scrollContainerRect.anchoredPosition = finalPos;
        }

        // 3. Tahan sejenak di posisi penutup
        yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, finalHoldDuration));

        // 4. Fade out halus visual & musik sebelum kembali ke Main Menu
        elapsed = 0f;
        float startAudioVol = bgmAudioSource != null ? bgmAudioSource.volume : 0f;
        while (elapsed < fadeOutDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, fadeOutDuration));

            if (fadeCurtainGroup != null)
                fadeCurtainGroup.alpha = Mathf.SmoothStep(0f, 1f, p);

            if (bgmAudioSource != null)
                bgmAudioSource.volume = Mathf.Lerp(startAudioVol, 0f, p);

            yield return null;
        }

        if (fadeCurtainGroup != null)
            fadeCurtainGroup.alpha = 1f;
        if (bgmAudioSource != null)
            bgmAudioSource.Stop();

        LoadMainMenu();
    }

    private void LoadMainMenu()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (!string.IsNullOrEmpty(mainMenuSceneName) && Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
        {
            SceneManager.LoadScene(mainMenuSceneName);
        }
        else
        {
            SceneManager.LoadScene(0);
        }
    }
}
