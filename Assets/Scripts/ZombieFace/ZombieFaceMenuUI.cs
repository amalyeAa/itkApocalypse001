using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public class ZombieFaceMenuUI : MonoBehaviour
{
    [Header("Backend Configuration (No API Keys in Unity)")]
    public string backendBaseUrl = "http://127.0.0.1:3001";

    [Header("UI Font")]
    public TMP_FontAsset uiFontAsset;

    [Serializable]
    private class DetectFaceRequest
    {
        public string imageBase64;
        public string mimeType;
    }

    [Serializable]
    private class DetectedFaceBox
    {
        public int id;
        public float x;
        public float y;
        public float width;
        public float height;
        public float confidence;
        public bool isBlurry;
        public bool isOccluded;
        public bool isTooSmall;
        public bool qualityOk;
        public string rejectionReason;
    }

    [Serializable]
    private class DetectFaceResponse
    {
        public bool ok;
        public bool valid;
        public string code;
        public bool requiresSelection;
        public DetectedFaceBox[] faces;
        public DetectedFaceBox selectedFace;
        public string message;
        public string error;
    }

    [Serializable]
    private class GenerateFaceRequest
    {
        public string croppedFaceBase64;
        public string mimeType;
    }

    [Serializable]
    private class GenerateFaceResponse
    {
        public bool ok;
        public string code;
        public string imageBase64;
        public string mimeType;
        public string message;
        public string error;
    }

    // UI elements
    private GameObject modalRoot;
    private RawImage sourcePreviewImage;
    private AspectRatioFitter sourceAspectFitter;
    private RectTransform faceHighlightBox;
    private RawImage resultPreviewImage;
    private TMP_Text statusText;
    private Button pickPhotoButton;
    private Button processButton;
    private Button applyButton;
    private Button clearButton;
    private Transform multiFaceRow;
    private GameObject multiFaceContainer;

    // Runtime state (source photo is kept in memory only, never saved to disk)
    private Texture2D sourceTexture;
    private Texture2D generatedTexture;
    private byte[] generatedPngBytes;
    private readonly List<DetectedFaceBox> detectedFaces = new List<DetectedFaceBox>();
    private int selectedFaceIndex = -1;
    private bool isBusy = false;

    private static readonly Color CrimsonColor = new Color(0.60f, 0.08f, 0.08f, 1f);
    private static readonly Color DarkCharcoal = new Color(0.11f, 0.11f, 0.12f, 1f);
    private static readonly Color CardWhite = new Color(0.97f, 0.96f, 0.96f, 0.99f);
    private static readonly Color TextDark = new Color(0.10f, 0.10f, 0.11f, 1f);

    void Start()
    {
        Canvas menuCanvas = FindMainMenuCanvas();
        if (menuCanvas == null)
        {
            Debug.LogWarning("[ZombieFaceMenuUI] MainMenuCanvas tidak ditemukan.");
            return;
        }

        if (uiFontAsset == null)
        {
            TMP_Text existingTmp = menuCanvas.GetComponentInChildren<TMP_Text>(true);
            if (existingTmp != null)
                uiFontAsset = existingTmp.font;
        }

        CreateMainMenuEntryButton(menuCanvas.transform);
        BuildModalUI(menuCanvas.transform);
        LoadExistingActivePreview();
    }

    void OnDestroy()
    {
        if (sourceTexture != null) Destroy(sourceTexture);
        if (generatedTexture != null) Destroy(generatedTexture);
    }

    private Canvas FindMainMenuCanvas()
    {
        GameObject named = GameObject.Find("MainMenuCanvas");
        if (named != null)
        {
            Canvas c = named.GetComponent<Canvas>();
            if (c != null) return c;
        }

        return FindAnyObjectByType<Canvas>();
    }

    private void CreateMainMenuEntryButton(Transform canvasTransform)
    {
        if (canvasTransform.Find("AiZombieFaceButton") != null)
            return;

        Button btn = CreateStyledButton(
            "AiZombieFaceButton",
            canvasTransform,
            "AI ZOMBIE FACE",
            new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f),
            new Vector2(70f, -250f),
            new Vector2(480f, 68f),
            CrimsonColor,
            Color.white,
            24f
        );

        Outline outline = btn.gameObject.AddComponent<Outline>();
        outline.effectColor = Color.white;
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        btn.onClick.AddListener(OpenModal);
    }

    private void BuildModalUI(Transform canvasTransform)
    {
        // Full-screen dim backdrop
        modalRoot = new GameObject("AiZombieFaceModal", typeof(RectTransform), typeof(Image));
        modalRoot.transform.SetParent(canvasTransform, false);
        RectTransform rootRect = modalRoot.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        Image backdrop = modalRoot.GetComponent<Image>();
        backdrop.color = new Color(0.04f, 0.02f, 0.02f, 0.78f);

        // Main card
        GameObject card = new GameObject("ZombieFaceCard", typeof(RectTransform), typeof(Image), typeof(Outline));
        card.transform.SetParent(modalRoot.transform, false);
        RectTransform cardRect = card.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.5f, 0.5f);
        cardRect.anchorMax = new Vector2(0.5f, 0.5f);
        cardRect.pivot = new Vector2(0.5f, 0.5f);
        cardRect.sizeDelta = new Vector2(1080f, 760f);

        card.GetComponent<Image>().color = CardWhite;
        Outline cardOutline = card.GetComponent<Outline>();
        cardOutline.effectColor = CrimsonColor;
        cardOutline.effectDistance = new Vector2(3f, -3f);

        // Header bar
        GameObject header = new GameObject("HeaderBar", typeof(RectTransform), typeof(Image));
        header.transform.SetParent(card.transform, false);
        RectTransform headerRect = header.GetComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0.5f, 1f);
        headerRect.anchoredPosition = Vector2.zero;
        headerRect.sizeDelta = new Vector2(0f, 66f);
        header.GetComponent<Image>().color = CrimsonColor;

        CreateText("Title", header.transform, "AI ZOMBIE FACE", 28f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        // Privacy notice banner
        GameObject privacyBar = new GameObject("PrivacyNotice", typeof(RectTransform), typeof(Image));
        privacyBar.transform.SetParent(card.transform, false);
        RectTransform privRect = privacyBar.GetComponent<RectTransform>();
        privRect.anchorMin = new Vector2(0.5f, 1f);
        privRect.anchorMax = new Vector2(0.5f, 1f);
        privRect.pivot = new Vector2(0.5f, 1f);
        privRect.anchoredPosition = new Vector2(0f, -78f);
        privRect.sizeDelta = new Vector2(1010f, 52f);
        privacyBar.GetComponent<Image>().color = new Color(0.93f, 0.90f, 0.90f, 1f);

        CreateText(
            "PrivacyText",
            privacyBar.transform,
            "Privasi: Foto wajah hanya diproses sementara untuk membuat tekstur wajah zombie di dalam game, tidak digunakan untuk pengenalan identitas, dan tidak disimpan permanen. Fitur ini bersifat opsional.",
            15f,
            FontStyles.Normal,
            TextDark,
            TextAlignmentOptions.Center,
            Vector2.zero,
            Vector2.one,
            new Vector2(16f, 4f),
            new Vector2(-16f, -4f)
        );

        // Left Column: Source Photo Preview
        CreateText("SourceLabel", card.transform, "1. FOTO WAJAH SUMBER", 18f, FontStyles.Bold, CrimsonColor, TextAlignmentOptions.Center,
            new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(30f, -172f), new Vector2(-15f, -142f));

        GameObject sourceFrame = CreatePreviewBox("SourcePreviewFrame", card.transform, new Vector2(-255f, 42f), new Vector2(360f, 320f));
        GameObject srcImgObj = new GameObject("SourceRawImage", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        srcImgObj.transform.SetParent(sourceFrame.transform, false);
        RectTransform srcImgRect = srcImgObj.GetComponent<RectTransform>();
        srcImgRect.anchorMin = Vector2.zero;
        srcImgRect.anchorMax = Vector2.one;
        srcImgRect.offsetMin = Vector2.zero;
        srcImgRect.offsetMax = Vector2.zero;

        sourcePreviewImage = srcImgObj.GetComponent<RawImage>();
        sourcePreviewImage.color = new Color(1f, 1f, 1f, 0f);
        sourceAspectFitter = srcImgObj.GetComponent<AspectRatioFitter>();
        sourceAspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        sourceAspectFitter.aspectRatio = 1f;

        // Highlight box for selected detected face
        GameObject hlObj = new GameObject("FaceHighlightBox", typeof(RectTransform), typeof(Image), typeof(Outline));
        hlObj.transform.SetParent(srcImgObj.transform, false);
        faceHighlightBox = hlObj.GetComponent<RectTransform>();
        hlObj.GetComponent<Image>().color = new Color(0.95f, 0.15f, 0.15f, 0.12f);
        Outline hlOutline = hlObj.GetComponent<Outline>();
        hlOutline.effectColor = new Color(0.95f, 0.2f, 0.15f, 0.95f);
        hlOutline.effectDistance = new Vector2(2.5f, -2.5f);
        hlObj.SetActive(false);

        // Multi-face selection bar (shown only when >1 face is detected)
        multiFaceContainer = new GameObject("MultiFaceSelector", typeof(RectTransform));
        multiFaceContainer.transform.SetParent(card.transform, false);
        RectTransform mfRect = multiFaceContainer.GetComponent<RectTransform>();
        mfRect.anchorMin = new Vector2(0.5f, 0.5f);
        mfRect.anchorMax = new Vector2(0.5f, 0.5f);
        mfRect.anchoredPosition = new Vector2(-255f, -142f);
        mfRect.sizeDelta = new Vector2(440f, 40f);

        HorizontalLayoutGroup hlg = multiFaceContainer.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.spacing = 8f;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        multiFaceRow = multiFaceContainer.transform;
        multiFaceContainer.SetActive(false);

        pickPhotoButton = CreateStyledButton(
            "PickPhotoButton",
            card.transform,
            "Pilih Foto Wajah",
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(-345f, -196f),
            new Vector2(200f, 46f),
            DarkCharcoal,
            Color.white,
            17f
        );
        pickPhotoButton.onClick.AddListener(OnPickPhotoClicked);

        clearButton = CreateStyledButton(
            "ClearPhotoButton",
            card.transform,
            "Hapus / Ganti",
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(-135f, -196f),
            new Vector2(180f, 46f),
            new Color(0.32f, 0.30f, 0.31f, 1f),
            Color.white,
            17f
        );
        clearButton.onClick.AddListener(OnClearClicked);

        // Right Column: Generated Zombie Face Preview
        CreateText("ResultLabel", card.transform, "2. HASIL AI ZOMBIE FACE", 18f, FontStyles.Bold, CrimsonColor, TextAlignmentOptions.Center,
            new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(15f, -172f), new Vector2(-30f, -142f));

        GameObject resultFrame = CreatePreviewBox("ResultPreviewFrame", card.transform, new Vector2(255f, 42f), new Vector2(320f, 320f));
        GameObject resImgObj = new GameObject("ResultRawImage", typeof(RectTransform), typeof(RawImage));
        resImgObj.transform.SetParent(resultFrame.transform, false);
        RectTransform resImgRect = resImgObj.GetComponent<RectTransform>();
        resImgRect.anchorMin = Vector2.zero;
        resImgRect.anchorMax = Vector2.one;
        resImgRect.offsetMin = Vector2.zero;
        resImgRect.offsetMax = Vector2.zero;

        resultPreviewImage = resImgObj.GetComponent<RawImage>();
        resultPreviewImage.color = new Color(1f, 1f, 1f, 0f);

        processButton = CreateStyledButton(
            "ProcessZombieFaceButton",
            card.transform,
            "Proses Zombie Face",
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(155f, -196f),
            new Vector2(215f, 46f),
            CrimsonColor,
            Color.white,
            17f
        );
        processButton.onClick.AddListener(OnProcessZombieFaceClicked);

        applyButton = CreateStyledButton(
            "ApplyZombieFaceButton",
            card.transform,
            "Gunakan Hasil",
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(365f, -196f),
            new Vector2(175f, 46f),
            new Color(0.14f, 0.45f, 0.22f, 1f),
            Color.white,
            17f
        );
        applyButton.onClick.AddListener(OnApplyZombieFaceClicked);

        // Status message area
        GameObject statusBox = new GameObject("StatusBox", typeof(RectTransform), typeof(Image));
        statusBox.transform.SetParent(card.transform, false);
        RectTransform stRect = statusBox.GetComponent<RectTransform>();
        stRect.anchorMin = new Vector2(0.5f, 0f);
        stRect.anchorMax = new Vector2(0.5f, 0f);
        stRect.pivot = new Vector2(0.5f, 0f);
        stRect.anchoredPosition = new Vector2(0f, 84f);
        stRect.sizeDelta = new Vector2(1010f, 64f);
        statusBox.GetComponent<Image>().color = new Color(0.92f, 0.91f, 0.91f, 1f);

        statusText = CreateText(
            "StatusText",
            statusBox.transform,
            "Pilih foto wajah manusia yang jelas (PNG/JPG) untuk mulai membuat Zombie Face.",
            16f,
            FontStyles.Bold,
            TextDark,
            TextAlignmentOptions.Center,
            Vector2.zero,
            Vector2.one,
            new Vector2(16f, 6f),
            new Vector2(-16f, -6f)
        );

        // Close button
        Button closeBtn = CreateStyledButton(
            "CloseModalButton",
            card.transform,
            "Tutup",
            new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f),
            new Vector2(0f, 20f),
            new Vector2(220f, 48f),
            DarkCharcoal,
            Color.white,
            19f
        );
        closeBtn.onClick.AddListener(CloseModal);

        modalRoot.SetActive(false);
        RefreshButtonStates();
    }

    private void LoadExistingActivePreview()
    {
        Texture2D active = ZombieFaceStorage.LoadActiveFaceTexture();
        if (active != null && resultPreviewImage != null)
        {
            resultPreviewImage.texture = active;
            resultPreviewImage.color = Color.white;
            SetStatus("Zombie Face aktif tersimpan dan akan digunakan pada zombie di dalam game.", false);
        }
    }

    public void OpenModal()
    {
        if (modalRoot != null)
        {
            modalRoot.SetActive(true);
            modalRoot.transform.SetAsLastSibling();
            LoadExistingActivePreview();
            RefreshButtonStates();
        }
    }

    public void CloseModal()
    {
        if (modalRoot != null)
            modalRoot.SetActive(false);
    }

    private void OnPickPhotoClicked()
    {
        if (isBusy) return;

        string path = WindowsFilePicker.OpenImageFileDialog("Pilih Foto Wajah (PNG / JPG)");
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return;

        byte[] fileBytes;
        try
        {
            fileBytes = File.ReadAllBytes(path);
        }
        catch (Exception ex)
        {
            SetStatus($"Gagal membaca file gambar: {ex.Message}", true);
            return;
        }

        if (fileBytes.Length > 6 * 1024 * 1024)
        {
            SetStatus("Ukuran file terlalu besar (maksimal 6 MB). Pilih foto lain yang lebih kecil.", true);
            return;
        }

        Texture2D loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!loaded.LoadImage(fileBytes, markNonReadable: false))
        {
            Destroy(loaded);
            SetStatus("File yang dipilih bukan gambar valid (PNG/JPG).", true);
            return;
        }

        if (sourceTexture != null) Destroy(sourceTexture);
        sourceTexture = loaded;
        sourcePreviewImage.texture = sourceTexture;
        sourcePreviewImage.color = Color.white;
        sourceAspectFitter.aspectRatio = (float)sourceTexture.width / Mathf.Max(1, sourceTexture.height);

        detectedFaces.Clear();
        selectedFaceIndex = -1;
        faceHighlightBox.gameObject.SetActive(false);
        ClearMultiFaceButtons();

        string ext = Path.GetExtension(path).ToLowerInvariant();
        string mime = ext == ".png" ? "image/png" : "image/jpeg";
        StartCoroutine(ValidateFaceOnBackendRoutine(fileBytes, mime));
    }

    private IEnumerator ValidateFaceOnBackendRoutine(byte[] imageBytes, string mimeType)
    {
        isBusy = true;
        RefreshButtonStates();
        SetStatus("Memvalidasi wajah dengan Face Detection lokal...", false);

        DetectFaceRequest reqObj = new DetectFaceRequest
        {
            imageBase64 = Convert.ToBase64String(imageBytes),
            mimeType = mimeType
        };

        string url = backendBaseUrl.TrimEnd('/') + "/api/zombie-face/detect";
        byte[] bodyBytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(reqObj));

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(bodyBytes);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 45;

            yield return req.SendWebRequest();

            isBusy = false;

            if (req.result == UnityWebRequest.Result.ConnectionError)
            {
                SetStatus("Backend AI belum berjalan di " + backendBaseUrl + ". Jalankan PaymentBackend terlebih dahulu (game tetap bisa dimainkan tanpa fitur ini).", true);
                RefreshButtonStates();
                yield break;
            }

            string rawJson = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            DetectFaceResponse resp = null;
            try
            {
                resp = JsonUtility.FromJson<DetectFaceResponse>(rawJson);
            }
            catch (Exception)
            {
                resp = null;
            }

            if (resp == null || !resp.ok)
            {
                string errMsg = resp != null && !string.IsNullOrEmpty(resp.error)
                    ? resp.error
                    : $"Validasi wajah gagal (HTTP {req.responseCode}).";
                SetStatus(errMsg, true);
                RefreshButtonStates();
                yield break;
            }

            if (!resp.valid || resp.faces == null || resp.faces.Length == 0)
            {
                string msg = !string.IsNullOrEmpty(resp.message)
                    ? resp.message
                    : "Wajah tidak terdeteksi. Silakan unggah foto wajah yang jelas.";
                SetStatus(msg, true);
                RefreshButtonStates();
                yield break;
            }

            detectedFaces.Clear();
            detectedFaces.AddRange(resp.faces);
            SelectFaceIndex(0);

            if (resp.requiresSelection && detectedFaces.Count > 1)
            {
                BuildMultiFaceButtons();
                SetStatus(resp.message, false);
            }
            else
            {
                SetStatus(resp.message, false);
            }

            RefreshButtonStates();
        }
    }

    private void BuildMultiFaceButtons()
    {
        ClearMultiFaceButtons();
        multiFaceContainer.SetActive(true);

        for (int i = 0; i < detectedFaces.Count; i++)
        {
            int faceIdx = i;
            Button faceBtn = CreateStyledButton(
                $"SelectFace_{i + 1}",
                multiFaceRow,
                $"Wajah {i + 1}",
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                new Vector2(96f, 34f),
                faceIdx == selectedFaceIndex ? CrimsonColor : DarkCharcoal,
                Color.white,
                14f
            );
            faceBtn.onClick.AddListener(() =>
            {
                SelectFaceIndex(faceIdx);
                BuildMultiFaceButtons();
                SetStatus($"Wajah {faceIdx + 1} dipilih. Klik \"Proses Zombie Face\" untuk membuat wajah zombie.", false);
            });
        }
    }

    private void ClearMultiFaceButtons()
    {
        if (multiFaceRow == null) return;
        for (int i = multiFaceRow.childCount - 1; i >= 0; i--)
        {
            Destroy(multiFaceRow.GetChild(i).gameObject);
        }
        multiFaceContainer.SetActive(false);
    }

    private void SelectFaceIndex(int idx)
    {
        if (idx < 0 || idx >= detectedFaces.Count)
        {
            selectedFaceIndex = -1;
            faceHighlightBox.gameObject.SetActive(false);
            return;
        }

        selectedFaceIndex = idx;
        DetectedFaceBox box = detectedFaces[idx];

        // Konversi koordinat normalisasi top-left (Gemini) -> anchor bottom-left (Unity UI)
        float minX = Mathf.Clamp01(box.x);
        float maxX = Mathf.Clamp01(box.x + box.width);
        float maxY = Mathf.Clamp01(1f - box.y);
        float minY = Mathf.Clamp01(1f - (box.y + box.height));

        faceHighlightBox.anchorMin = new Vector2(minX, minY);
        faceHighlightBox.anchorMax = new Vector2(maxX, maxY);
        faceHighlightBox.offsetMin = Vector2.zero;
        faceHighlightBox.offsetMax = Vector2.zero;
        faceHighlightBox.gameObject.SetActive(true);
    }

    private void OnProcessZombieFaceClicked()
    {
        if (isBusy || sourceTexture == null || selectedFaceIndex < 0 || selectedFaceIndex >= detectedFaces.Count)
            return;

        DetectedFaceBox face = detectedFaces[selectedFaceIndex];
        byte[] croppedPng = CropSquareFacePng(sourceTexture, face, outputSize: 512);
        if (croppedPng == null || croppedPng.Length == 0)
        {
            SetStatus("Gagal memotong area wajah dari foto.", true);
            return;
        }

        StartCoroutine(GenerateZombieFaceRoutine(croppedPng));
    }

    private static byte[] CropSquareFacePng(Texture2D source, DetectedFaceBox face, int outputSize)
    {
        if (source == null || face == null)
            return null;

        // Perluas sedikit (~16%) agar dahi, dagu, & pipi punya margin rapi untuk blending tekstur kepala zombie
        float cx = (face.x + face.width * 0.5f) * source.width;
        float cyTop = (face.y + face.height * 0.5f) * source.height;
        float side = Mathf.Max(face.width * source.width, face.height * source.height) * 1.16f;
        side = Mathf.Clamp(side, 64f, Mathf.Min(source.width, source.height));

        float left = Mathf.Clamp(cx - side * 0.5f, 0f, source.width - side);
        float top = Mathf.Clamp(cyTop - side * 0.5f, 0f, source.height - side);

        // Konversi top-left pixel -> bottom-left UV untuk Graphics.Blit
        float uvX = left / source.width;
        float uvW = side / source.width;
        float uvH = side / source.height;
        float uvY = 1f - ((top + side) / source.height);

        RenderTexture rt = RenderTexture.GetTemporary(outputSize, outputSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture prev = RenderTexture.active;
        try
        {
            Graphics.Blit(source, rt, new Vector2(uvW, uvH), new Vector2(uvX, uvY));
            RenderTexture.active = rt;
            Texture2D cropped = new Texture2D(outputSize, outputSize, TextureFormat.RGBA32, false);
            cropped.ReadPixels(new Rect(0, 0, outputSize, outputSize), 0, 0);
            cropped.Apply();
            byte[] png = cropped.EncodeToPNG();
            Destroy(cropped);
            return png;
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    private IEnumerator GenerateZombieFaceRoutine(byte[] croppedFacePng)
    {
        isBusy = true;
        RefreshButtonStates();
        SetStatus("Memproses foto menjadi Zombie Face secara lokal...", false);

        GenerateFaceRequest reqObj = new GenerateFaceRequest
        {
            croppedFaceBase64 = Convert.ToBase64String(croppedFacePng),
            mimeType = "image/png"
        };

        string url = backendBaseUrl.TrimEnd('/') + "/api/zombie-face/generate";
        byte[] bodyBytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(reqObj));

        using (UnityWebRequest req = new UnityWebRequest(url, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(bodyBytes);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 90;

            yield return req.SendWebRequest();

            isBusy = false;

            if (req.result == UnityWebRequest.Result.ConnectionError)
            {
                SetStatus("Koneksi ke backend AI gagal. Pastikan PaymentBackend aktif.", true);
                RefreshButtonStates();
                yield break;
            }

            string rawJson = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            GenerateFaceResponse resp = null;
            try
            {
                resp = JsonUtility.FromJson<GenerateFaceResponse>(rawJson);
            }
            catch (Exception)
            {
                resp = null;
            }

            if (resp == null || !resp.ok || string.IsNullOrEmpty(resp.imageBase64))
            {
                string errMsg = resp != null && !string.IsNullOrEmpty(resp.error)
                    ? resp.error
                    : $"Gagal membuat Zombie Face (HTTP {req.responseCode}).";
                SetStatus(errMsg, true);
                RefreshButtonStates();
                yield break;
            }

            byte[] outBytes;
            try
            {
                outBytes = Convert.FromBase64String(resp.imageBase64);
            }
            catch (Exception)
            {
                SetStatus("Data gambar hasil AI tidak valid.", true);
                RefreshButtonStates();
                yield break;
            }

            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(outBytes, markNonReadable: false))
            {
                Destroy(tex);
                SetStatus("Gagal memuat tekstur hasil AI Zombie Face.", true);
                RefreshButtonStates();
                yield break;
            }

            if (generatedTexture != null) Destroy(generatedTexture);
            generatedTexture = tex;
            generatedPngBytes = outBytes;
            resultPreviewImage.texture = generatedTexture;
            resultPreviewImage.color = Color.white;

            SetStatus("Zombie Face berhasil dibuat! Klik \"Gunakan Hasil\" untuk menerapkannya di gameplay.", false);
            RefreshButtonStates();
        }
    }

    private void OnApplyZombieFaceClicked()
    {
        if (isBusy || generatedPngBytes == null || generatedPngBytes.Length == 0)
            return;

        if (ZombieFaceStorage.SaveActiveFace(generatedPngBytes))
        {
            SetStatus("Berhasil! Zombie Face aktif dan akan digunakan pada wajah zombie saat kamu mulai bermain.", false);
        }
        else
        {
            SetStatus("Gagal menyimpan Zombie Face sementara. Game akan menggunakan wajah default.", true);
        }

        RefreshButtonStates();
    }

    private void OnClearClicked()
    {
        if (isBusy) return;

        if (sourceTexture != null)
        {
            Destroy(sourceTexture);
            sourceTexture = null;
        }
        if (generatedTexture != null)
        {
            Destroy(generatedTexture);
            generatedTexture = null;
        }

        generatedPngBytes = null;
        detectedFaces.Clear();
        selectedFaceIndex = -1;

        sourcePreviewImage.texture = null;
        sourcePreviewImage.color = new Color(1f, 1f, 1f, 0f);
        resultPreviewImage.texture = null;
        resultPreviewImage.color = new Color(1f, 1f, 1f, 0f);
        faceHighlightBox.gameObject.SetActive(false);
        ClearMultiFaceButtons();

        ZombieFaceStorage.ClearActiveFace();
        SetStatus("Foto & Zombie Face dihapus. Game akan menggunakan wajah zombie default.", false);
        RefreshButtonStates();
    }

    private void RefreshButtonStates()
    {
        if (pickPhotoButton != null) pickPhotoButton.interactable = !isBusy;
        if (clearButton != null) clearButton.interactable = !isBusy;
        if (processButton != null) processButton.interactable = !isBusy && sourceTexture != null && selectedFaceIndex >= 0;
        if (applyButton != null) applyButton.interactable = !isBusy && generatedPngBytes != null && generatedPngBytes.Length > 0;
    }

    private void SetStatus(string msg, bool isError)
    {
        if (statusText == null) return;
        statusText.text = msg;
        statusText.color = isError ? CrimsonColor : TextDark;
    }

    private GameObject CreatePreviewBox(string name, Transform parent, Vector2 anchoredPos, Vector2 size)
    {
        GameObject box = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline));
        box.transform.SetParent(parent, false);
        RectTransform rt = box.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        box.GetComponent<Image>().color = new Color(0.14f, 0.14f, 0.15f, 1f);
        Outline outline = box.GetComponent<Outline>();
        outline.effectColor = new Color(0.55f, 0.10f, 0.10f, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);
        return box;
    }

    private Button CreateStyledButton(
        string name,
        Transform parent,
        string label,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPos,
        Vector2 size,
        Color bgColor,
        Color textColor,
        float fontSize)
    {
        GameObject btnObj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        btnObj.transform.SetParent(parent, false);
        RectTransform rt = btnObj.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = btnObj.GetComponent<Image>();
        img.color = bgColor;

        Button btn = btnObj.GetComponent<Button>();
        btn.targetGraphic = img;

        CreateText("Label", btnObj.transform, label, fontSize, FontStyles.Bold, textColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f));
        return btn;
    }

    private TMP_Text CreateText(
        string name,
        Transform parent,
        string content,
        float fontSize,
        FontStyles style,
        Color color,
        TextAlignmentOptions alignment,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;

        TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
        if (uiFontAsset != null) tmp.font = uiFontAsset;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        return tmp;
    }
}
