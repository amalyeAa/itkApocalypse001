using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class EvacuationEndingManager : MonoBehaviour
{
    [Header("Cutscene & Ending UI (Fallback Summary Card)")]
    public GameObject endingPanel;
    public CanvasGroup endingCanvasGroup;
    public TMP_Text narrativeTitleText;
    public TMP_Text narrativeBodyText;
    public TMP_Text summaryStatsText;
    public GameObject nextSlideButton;
    public GameObject finalActionsContainer;

    [Header("Optional References")]
    public GameObject gameplayHUD;
    public Camera mainCamera;
    public Transform evacuationCameraPoint;
    public SurvivalStats survivalStats;
    public string mainMenuSceneName = "MainMenuu";

    [Header("Evacuation Vehicle")]
    public GameObject evacuationVehicleRig;
    public GameObject evacuationVehiclePrefab;
    public Vector3[] vehicleRouteWaypoints =
    {
        new Vector3(-162f, 0f, 147f),
        new Vector3(-132f, 0f, 155f),
        new Vector3(-96f, 0f, 163f),
        new Vector3(-60f, 0f, 170f),
        new Vector3(-28f, 0f, 175f)
    };
    public float vehicleWheelRadius = 0.43f;
    public float vehicleGroundY = 0f;

    [Header("Buildings (Auto-detected under Campus_Buildings if empty)")]
    public Transform gedungE;
    public Transform gedungF;
    public Transform gedungG;

    [Header("Explosion VFX & Audio")]
    public Material glowParticleMaterial;
    public Material simpleParticleMaterial;
    public Material volumetricBlastMaterial;
    public AudioClip explosionSfxClip;
    [Range(0f, 1f)] public float explosionSfxVolume = 0.92f;

    [Header("Rubble & Destruction Assets")]
    public GameObject rockRubblePrefab;
    public Material concreteRubbleMaterial;

    [Header("Scene Transition")]
    public string creditSceneName = "CreditScene";

    [Header("Cinematic Timing")]
    public float transitionInDuration = 1.1f;
    public float act1Duration = 3.0f;
    public float act2Duration = 4.8f;
    public float act3Duration = 9.0f;
    public float act4Duration = 5.2f;

    [Header("Cutscene Slides (Summary / Legacy Compatibility)")]
    [TextArea(2, 4)]
    public string[] narrativeTitles =
    {
        "HARI TERAKHIR DI GEDUNG G",
        "EVAKUASI DIMULAI",
        "EVAKUASI BERHASIL"
    };

    [TextArea(3, 6)]
    public string[] narrativeBodies =
    {
        "Setelah bertahan di Gedung E, Gedung F, dan Gedung G, tim evakuasi tiba di depan Gedung G dengan mobil evakuasi ITK.",
        "Mobil evakuasi melaju meninggalkan kawasan kampus sementara Gedung E, Gedung F, dan Gedung G diledakkan secara berurutan.",
        "Selamat! Kamu berhasil selamat dari ITK Apocalypse dan dievakuasi keluar dari area kampus dengan mobil evakuasi."
    };

    private int currentSlideIndex = 0;
    private bool isEndingActive = false;
    private int totalDaysSurvived = 0;
    private int buildingsCleared = 0;
    private int totalZombiesEliminated = 0;

    // Vehicle runtime
    private Transform vehicleRoot;
    private float vehicleGroundOffsetY = 0f;
    private readonly List<Transform> wheelPivots = new List<Transform>();
    private Light roofBeaconLight;
    private ParticleSystem rearTireDustParticles;
    private AudioSource sfxAudioSource;
    private AudioClip synthesizedExplosionClip;

    // Arc-length spline LUT
    private Vector3[] splinePoints;
    private float[] splineCumLengths;
    private float splineTotalLength = 1f;

    // Cinematic overlay UI (letterbox & fade curtain only — no text overlays)
    private Canvas cinematicCanvas;
    private CanvasGroup fadeCurtainGroup;
    private RectTransform topLetterboxBar;
    private RectTransform bottomLetterboxBar;

    // Explosion VFX, volumetric blasts & building destruction state
    private Texture2D softRadialTexture;
    private Material fireballMat;
    private Material smokeMat;
    private Material sparksMat;
    private Material rubbleDarkMat;
    private Material emberMat;
    private Transform destructionContainer;

    private readonly List<FlashLightState> activeFlashLights = new List<FlashLightState>();
    private readonly List<BuildingCollapseState> collapsingBuildings = new List<BuildingCollapseState>();
    private readonly List<VolumetricBlastState> activeVolumetricBlasts = new List<VolumetricBlastState>();
    private readonly List<FlyingDebrisState> activeFlyingChunks = new List<FlyingDebrisState>();
    private readonly List<DelayedRuinAction> pendingRuinActions = new List<DelayedRuinAction>();

    private float cameraShakeTrauma = 0f;
    private float cameraShakeStrength = 0f;

    private struct FlashLightState
    {
        public Light light;
        public float peakIntensity;
        public float baseGlowIntensity;
        public float elapsed;
    }

    private struct BuildingCollapseState
    {
        public Transform target;
        public Vector3 startScale;
        public Vector3 endScale;
        public Vector3 startPos;
        public Vector3 endPos;
        public Quaternion startRot;
        public Quaternion endRot;
        public float elapsed;
        public float duration;
    }

    private struct VolumetricBlastState
    {
        public Transform target;
        public Material material;
        public float startScale;
        public float endScale;
        public float verticalScaleRatio;
        public float riseSpeed;
        public Color baseColor;
        public float elapsed;
        public float duration;
    }

    private struct FlyingDebrisState
    {
        public Transform target;
        public Vector3 velocity;
        public Vector3 angularVelocity;
        public float groundY;
        public bool settled;
    }

    private struct DelayedRuinAction
    {
        public float delayRemaining;
        public bool hideUpperStructure;
        public bool spawnRubble;
        public List<GameObject> upperObjects;
        public string label;
        public Bounds bounds;
        public Transform parentContainer;
    }

    public bool IsEndingActive => isEndingActive;

    void Start()
    {
        if (endingPanel != null)
            endingPanel.SetActive(false);

        if (finalActionsContainer != null)
            finalActionsContainer.SetActive(false);

        if (evacuationVehicleRig != null && !isEndingActive)
            evacuationVehicleRig.SetActive(false);
    }

    /// <summary>
    /// Memulai urutan cinematic ending evakuasi 4 babak ketika player berhasil survive dan menyelesaikan seluruh stage.
    /// </summary>
    public void TriggerEvacuationEnding(int daysSurvived, int totalBuildings, int totalKills = 0)
    {
        if (isEndingActive)
            return;

        GameOverManager gom = FindAnyObjectByType<GameOverManager>();
        if ((gom != null && gom.IsGameOver()) || (survivalStats != null && survivalStats.IsGameOver))
            return;

        isEndingActive = true;
        totalDaysSurvived = daysSurvived;
        buildingsCleared = totalBuildings;
        totalZombiesEliminated = totalKills;
        currentSlideIndex = 0;

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (endingPanel != null)
            endingPanel.SetActive(false);

        ResetRuntimeCollections();
        IsolateGameplaySystems();
        CreateCinematicOverlayUI();
        PrepareEvacuationVehicle();
        BuildSplineLUT();

        StartCoroutine(RunEvacuationCinematicRoutine());
    }

#if UNITY_EDITOR
    public enum EditorPreviewMode
    {
        FullEnding,
        EvacuationOnly,
        ExplosionsOnly
    }

    private EditorPreviewMode activeEditorPreviewMode = EditorPreviewMode.FullEnding;
    private bool isRunningEditorPreview = false;

    /// <summary>
    /// Khusus Unity Editor: memutar sequence ending/evakuasi/ledakan secara langsung untuk preview testing
    /// tanpa mengubah logika Victory, Game Over, maupun Day Counter gameplay normal.
    /// </summary>
    public void TriggerEditorPreview(EditorPreviewMode mode)
    {
        if (isEndingActive)
        {
            Debug.LogWarning("[EvacuationEndingManager] Ending/Preview sudah sedang berjalan. Pemanggilan ganda diabaikan.");
            return;
        }

        activeEditorPreviewMode = mode;
        isRunningEditorPreview = true;
        isEndingActive = true;
        totalDaysSurvived = 5;
        buildingsCleared = 3;
        totalZombiesEliminated = 25;
        currentSlideIndex = 0;

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (endingPanel != null)
            endingPanel.SetActive(false);

        ResetRuntimeCollections();
        IsolateGameplaySystems();
        CreateCinematicOverlayUI();
        PrepareEvacuationVehicle();
        BuildSplineLUT();

        Debug.Log($"[EvacuationEndingManager] Memulai Editor Preview mode: {mode}");
        StartCoroutine(RunEvacuationCinematicRoutine());
    }
#endif

    [ContextMenu("Test Evacuation Cinematic Now")]
    private void TestEvacuationCinematicContext()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[EvacuationEndingManager] Jalankan Play Mode terlebih dahulu untuk mengetes cinematic.");
            return;
        }

        if (!isEndingActive)
        {
            TriggerEvacuationEnding(5, 3, 25);
        }
    }

    private void ResetRuntimeCollections()
    {
        activeFlashLights.Clear();
        collapsingBuildings.Clear();
        activeVolumetricBlasts.Clear();
        activeFlyingChunks.Clear();
        pendingRuinActions.Clear();
        cameraShakeTrauma = 0f;
        cameraShakeStrength = 0f;

        if (destructionContainer == null)
        {
            GameObject container = new GameObject("EvacuationDestructionContainer");
            destructionContainer = container.transform;
        }
    }

    private void IsolateGameplaySystems()
    {
        PauseMenu pauseMenu = FindAnyObjectByType<PauseMenu>();
        if (pauseMenu != null && pauseMenu.IsPaused)
        {
            pauseMenu.ResumeGame();
        }

        GameObject playerObj = null;
        if (survivalStats != null)
        {
            playerObj = survivalStats.gameObject;
        }
        else
        {
            GameObject tagged = GameObject.FindGameObjectWithTag("Player");
            if (tagged != null)
            {
                playerObj = tagged;
            }
            else
            {
                PlayerMovement pmFallback = FindAnyObjectByType<PlayerMovement>();
                if (pmFallback != null)
                    playerObj = pmFallback.gameObject;
            }
        }

        if (mainCamera == null)
            mainCamera = Camera.main;

        if (playerObj != null)
        {
            // Matikan PlayerDamageFeedback SEBELUM melepas parent kamera agar ResetCameraShake() tidak menggeser world pos kamera.
            PlayerDamageFeedback pdf = playerObj.GetComponent<PlayerDamageFeedback>();
            if (pdf != null) pdf.enabled = false;
        }

        if (mainCamera != null)
        {
            mainCamera.transform.SetParent(null, true);
            mainCamera.enabled = true;
            if (mainCamera.farClipPlane < 600f)
                mainCamera.farClipPlane = 800f;

            for (int i = 0; i < mainCamera.transform.childCount; i++)
            {
                mainCamera.transform.GetChild(i).gameObject.SetActive(false);
            }
        }

        if (playerObj != null)
        {
            PlayerMovement pm = playerObj.GetComponent<PlayerMovement>();
            if (pm != null) pm.enabled = false;

            PlayerAttack pa = playerObj.GetComponent<PlayerAttack>();
            if (pa != null) pa.enabled = false;

            InteractionSystem isys = playerObj.GetComponent<InteractionSystem>();
            if (isys != null) isys.enabled = false;

            InventoryManager inv = playerObj.GetComponent<InventoryManager>();
            if (inv != null)
            {
                if (inv.woodHeldObject != null)
                    inv.woodHeldObject.SetActive(false);
                inv.enabled = false;
            }

            if (survivalStats == null)
                survivalStats = playerObj.GetComponent<SurvivalStats>();
            if (survivalStats != null)
                survivalStats.enabled = false;

            FallDamage fd = playerObj.GetComponent<FallDamage>();
            if (fd != null) fd.enabled = false;

            CharacterController cc = playerObj.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            foreach (MeshRenderer mr in playerObj.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.enabled = false;
            }
        }

        foreach (ZombieAI zombie in FindObjectsByType<ZombieAI>())
        {
            if (zombie == null) continue;

            NavMeshAgent agent = zombie.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                if (agent.isOnNavMesh)
                    agent.isStopped = true;
                agent.enabled = false;
            }

            ProceduralZombieAnimator pza = zombie.GetComponent<ProceduralZombieAnimator>();
            if (pza != null) pza.enabled = false;

            foreach (AudioSource audioSrc in zombie.GetComponentsInChildren<AudioSource>(true))
            {
                audioSrc.Stop();
            }

            zombie.enabled = false;
        }

        foreach (Canvas canvas in FindObjectsByType<Canvas>())
        {
            if (canvas == null) continue;
            if (canvas.name == "ZombieHealthCanvas" || canvas.name == "InteractionCanvas")
            {
                canvas.gameObject.SetActive(false);
            }
        }

        if (gameplayHUD == null)
        {
            GameObject sc = GameObject.Find("SurvivalCanvas");
            if (sc != null) gameplayHUD = sc;
        }
        if (gameplayHUD != null)
            gameplayHUD.SetActive(false);

        GameObject overlayCanvas = GameObject.Find("ITK_Day1_OverlayCanvas");
        if (overlayCanvas != null)
        {
            foreach (Transform child in overlayCanvas.transform)
            {
                if (child == null) continue;
                child.gameObject.SetActive(false);
            }
        }

        ShopAndPaymentManager shop = FindAnyObjectByType<ShopAndPaymentManager>();
        if (shop != null)
        {
            if (shop.IsShopOpen)
                shop.CloseShop();
            shop.enabled = false;
        }

        SurvivalGuideUI guide = FindAnyObjectByType<SurvivalGuideUI>();
        if (guide != null)
        {
            if (guide.IsOpen)
                guide.CloseGuide();
            guide.enabled = false;
        }

        GameObject interactionTextObj = GameObject.Find("InteractionText");
        if (interactionTextObj != null) interactionTextObj.SetActive(false);

        SurvivalCycleManager cycleManager = FindAnyObjectByType<SurvivalCycleManager>();
        if (cycleManager != null && cycleManager.completionPanel != null)
        {
            cycleManager.completionPanel.SetActive(false);
        }

        EnsureAudioSource();
    }

    private void CreateCinematicOverlayUI()
    {
        if (cinematicCanvas != null)
        {
            cinematicCanvas.gameObject.SetActive(true);
            return;
        }

        GameObject canvasObj = new GameObject("EvacuationCinematicOverlay");
        canvasObj.transform.SetParent(transform, false);

        cinematicCanvas = canvasObj.AddComponent<Canvas>();
        cinematicCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        cinematicCanvas.sortingOrder = 500;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        topLetterboxBar = CreateLetterboxBar("TopLetterbox", canvasObj.transform, isTop: true, height: 88f);
        bottomLetterboxBar = CreateLetterboxBar("BottomLetterbox", canvasObj.transform, isTop: false, height: 88f);
        SetLetterboxProgress(0f);

        GameObject curtainObj = new GameObject("FadeCurtain", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        curtainObj.transform.SetParent(canvasObj.transform, false);
        RectTransform curtainRect = curtainObj.GetComponent<RectTransform>();
        curtainRect.anchorMin = Vector2.zero;
        curtainRect.anchorMax = Vector2.one;
        curtainRect.offsetMin = Vector2.zero;
        curtainRect.offsetMax = Vector2.zero;

        Image curtainImg = curtainObj.GetComponent<Image>();
        curtainImg.color = Color.black;
        curtainImg.raycastTarget = false;

        fadeCurtainGroup = curtainObj.GetComponent<CanvasGroup>();
        fadeCurtainGroup.alpha = 0f;
        fadeCurtainGroup.blocksRaycasts = false;
        fadeCurtainGroup.interactable = false;
    }

    private RectTransform CreateLetterboxBar(string barName, Transform parent, bool isTop, float height)
    {
        GameObject barObj = new GameObject(barName, typeof(RectTransform), typeof(Image));
        barObj.transform.SetParent(parent, false);
        RectTransform rt = barObj.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, isTop ? 1f : 0f);
        rt.anchorMax = new Vector2(1f, isTop ? 1f : 0f);
        rt.pivot = new Vector2(0.5f, isTop ? 1f : 0f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, height);

        Image img = barObj.GetComponent<Image>();
        img.color = Color.black;
        img.raycastTarget = false;
        return rt;
    }

    private void SetLetterboxProgress(float t)
    {
        float clamped = Mathf.Clamp01(t);
        const float fullHeight = 88f;
        if (topLetterboxBar != null)
            topLetterboxBar.anchoredPosition = new Vector2(0f, (1f - clamped) * fullHeight);
        if (bottomLetterboxBar != null)
            bottomLetterboxBar.anchoredPosition = new Vector2(0f, -(1f - clamped) * fullHeight);
    }

    private GameObject FindEvacuationVehicleRigInScene()
    {
        foreach (GameObject rootObj in gameObject.scene.GetRootGameObjects())
        {
            if (rootObj == null) continue;
            foreach (Transform t in rootObj.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "EvacuationVehicleRig")
                    return t.gameObject;
            }
        }

        foreach (GameObject rootObj in gameObject.scene.GetRootGameObjects())
        {
            if (rootObj == null) continue;
            foreach (Transform t in rootObj.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "ITK_Evacuation_Van")
                    return (t.parent != null && t.parent.name == "EvacuationVehicleRig")
                        ? t.parent.gameObject
                        : t.gameObject;
            }
        }

        return null;
    }

    private void PrepareEvacuationVehicle()
    {
        if (evacuationVehicleRig == null)
        {
            evacuationVehicleRig = FindEvacuationVehicleRigInScene();
        }

        if (evacuationVehicleRig == null && evacuationVehiclePrefab != null)
        {
            evacuationVehicleRig = new GameObject("EvacuationVehicleRig");
            GameObject vanInstance = Instantiate(evacuationVehiclePrefab, evacuationVehicleRig.transform);
            vanInstance.name = "ITK_Evacuation_Van";
            vanInstance.transform.localPosition = Vector3.zero;
            vanInstance.transform.localRotation = Quaternion.identity;
            vanInstance.transform.localScale = Vector3.one;
        }

        if (evacuationVehicleRig == null)
        {
            Debug.LogWarning("[EvacuationEndingManager] Mobil evakuasi (evacuationVehicleRig / prefab) belum terpasang.");
            return;
        }

        evacuationVehicleRig.SetActive(true);
        vehicleRoot = evacuationVehicleRig.transform;

        foreach (Transform child in vehicleRoot.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.SetActive(true);
        }
        foreach (Collider col in vehicleRoot.GetComponentsInChildren<Collider>(true))
        {
            col.enabled = false;
        }

        Quaternion savedRot = vehicleRoot.rotation;
        Vector3 savedPos = vehicleRoot.position;
        vehicleRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        Renderer[] renderers = vehicleRoot.GetComponentsInChildren<Renderer>(true);
        vehicleGroundOffsetY = 0f;
        if (renderers.Length > 0)
        {
            Bounds totalBounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                totalBounds.Encapsulate(renderers[i].bounds);
            }
            vehicleGroundOffsetY = -totalBounds.min.y;
        }

        SetupWheelPivots();
        SetupVehicleLightsAndDust();

        vehicleRoot.SetPositionAndRotation(savedPos, savedRot);

        Transform playerTransform = survivalStats != null ? survivalStats.transform : null;
        if (playerTransform == null)
        {
            PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
            if (pm != null) playerTransform = pm.transform;
        }

        if (playerTransform != null)
        {
            playerTransform.SetParent(vehicleRoot, true);
            playerTransform.localPosition = new Vector3(0f, 1.1f + vehicleGroundOffsetY, 0.1f);
            playerTransform.localRotation = Quaternion.identity;
        }
    }

    private void SetupWheelPivots()
    {
        wheelPivots.Clear();
        if (vehicleRoot == null)
            return;

        string[] prefixes =
        {
            "Wheel_Front_Left_",
            "Wheel_Front_Right_",
            "Wheel_Rear_Left_",
            "Wheel_Rear_Right_"
        };

        Transform[] allTransforms = vehicleRoot.GetComponentsInChildren<Transform>(true);

        foreach (string prefix in prefixes)
        {
            List<Transform> parts = new List<Transform>();
            Bounds wheelBounds = new Bounds();
            bool hasBounds = false;

            foreach (Transform t in allTransforms)
            {
                if (t == null || t == vehicleRoot) continue;
                if (!t.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)) continue;

                parts.Add(t);
                Renderer r = t.GetComponent<Renderer>();
                if (r != null)
                {
                    if (!hasBounds)
                    {
                        wheelBounds = r.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        wheelBounds.Encapsulate(r.bounds);
                    }
                }
            }

            if (parts.Count == 0 || !hasBounds)
                continue;

            GameObject pivotObj = new GameObject("WheelPivot_" + prefix.TrimEnd('_'));
            Transform pivotTransform = pivotObj.transform;
            pivotTransform.SetParent(vehicleRoot, false);
            pivotTransform.localPosition = vehicleRoot.InverseTransformPoint(wheelBounds.center);
            pivotTransform.localRotation = Quaternion.identity;

            foreach (Transform part in parts)
            {
                part.SetParent(pivotTransform, true);
            }

            wheelPivots.Add(pivotTransform);
        }
    }

    private void SetupVehicleLightsAndDust()
    {
        if (vehicleRoot == null)
            return;

        CreateVehicleSpotLight("EvacHeadlightLeft", new Vector3(-0.68f, 1.16f + vehicleGroundOffsetY, 2.26f), new Color(1f, 0.90f, 0.70f));
        CreateVehicleSpotLight("EvacHeadlightRight", new Vector3(0.68f, 1.16f + vehicleGroundOffsetY, 2.26f), new Color(1f, 0.90f, 0.70f));

        GameObject beaconObj = new GameObject("EvacRoofBeaconLight");
        beaconObj.transform.SetParent(vehicleRoot, false);
        beaconObj.transform.localPosition = new Vector3(0f, 2.38f + vehicleGroundOffsetY, 0.15f);
        roofBeaconLight = beaconObj.AddComponent<Light>();
        roofBeaconLight.type = LightType.Point;
        roofBeaconLight.color = new Color(1f, 0.52f, 0.06f, 1f);
        roofBeaconLight.range = 14f;
        roofBeaconLight.intensity = 6f;

        GameObject tailObj = new GameObject("EvacTaillightGlow");
        tailObj.transform.SetParent(vehicleRoot, false);
        tailObj.transform.localPosition = new Vector3(0f, 1.25f + vehicleGroundOffsetY, -2.34f);
        Light tailLight = tailObj.AddComponent<Light>();
        tailLight.type = LightType.Point;
        tailLight.color = new Color(1f, 0.10f, 0.06f, 1f);
        tailLight.range = 6f;
        tailLight.intensity = 3.5f;

        EnsureParticleMaterials();
        GameObject dustObj = new GameObject("EvacTireDustVFX");
        dustObj.transform.SetParent(vehicleRoot, false);
        dustObj.transform.localPosition = new Vector3(0f, 0.25f + vehicleGroundOffsetY, -1.75f);
        dustObj.transform.localRotation = Quaternion.Euler(-18f, 180f, 0f);

        rearTireDustParticles = dustObj.AddComponent<ParticleSystem>();
        rearTireDustParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = rearTireDustParticles.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 2.1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.48f, 0.40f, 0.30f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 80;

        var emission = rearTireDustParticles.emission;
        emission.rateOverTime = 0f;

        var shape = rearTireDustParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(1.65f, 0.25f, 0.4f);

        var sizeOverLifetime = rearTireDustParticles.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f),
            new Keyframe(1f, 1.8f)
        ));

        var colorOverLifetime = rearTireDustParticles.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient fadeGrad = new Gradient();
        fadeGrad.SetKeys(
            new GradientColorKey[] { new GradientColorKey(new Color(0.58f, 0.52f, 0.44f), 0f), new GradientColorKey(new Color(0.45f, 0.42f, 0.38f), 1f) },
            new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.35f, 0.2f), new GradientAlphaKey(0f, 1f) }
        );
        colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fadeGrad);

        ParticleSystemRenderer psr = dustObj.GetComponent<ParticleSystemRenderer>();
        if (psr != null && smokeMat != null)
        {
            psr.sharedMaterial = smokeMat;
            psr.renderMode = ParticleSystemRenderMode.Billboard;
        }

        rearTireDustParticles.Clear(true);
        rearTireDustParticles.Play(true);
    }

    private void CreateVehicleSpotLight(string lightName, Vector3 localPos, Color color)
    {
        GameObject obj = new GameObject(lightName);
        obj.transform.SetParent(vehicleRoot, false);
        obj.transform.localPosition = localPos;
        obj.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);

        Light spot = obj.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.color = color;
        spot.range = 38f;
        spot.spotAngle = 56f;
        spot.innerSpotAngle = 32f;
        spot.intensity = 18f;
    }

    private void BuildSplineLUT()
    {
        if (vehicleRouteWaypoints == null || vehicleRouteWaypoints.Length < 2)
        {
            vehicleRouteWaypoints = new Vector3[]
            {
                new Vector3(-162f, 0f, 147f),
                new Vector3(-132f, 0f, 155f),
                new Vector3(-96f, 0f, 163f),
                new Vector3(-60f, 0f, 170f),
                new Vector3(-28f, 0f, 175f)
            };
        }

        const int samplesPerSegment = 32;
        int segCount = vehicleRouteWaypoints.Length - 1;
        int totalSamples = segCount * samplesPerSegment + 1;

        splinePoints = new Vector3[totalSamples];
        splineCumLengths = new float[totalSamples];

        int idx = 0;
        float runningLength = 0f;

        for (int seg = 0; seg < segCount; seg++)
        {
            Vector3 p0 = vehicleRouteWaypoints[Mathf.Max(0, seg - 1)];
            Vector3 p1 = vehicleRouteWaypoints[seg];
            Vector3 p2 = vehicleRouteWaypoints[seg + 1];
            Vector3 p3 = vehicleRouteWaypoints[Mathf.Min(vehicleRouteWaypoints.Length - 1, seg + 2)];

            int steps = (seg == segCount - 1) ? samplesPerSegment + 1 : samplesPerSegment;
            for (int s = 0; s < steps; s++)
            {
                float t = s / (float)samplesPerSegment;
                Vector3 pt = EvaluateCatmullRom(p0, p1, p2, p3, t);
                splinePoints[idx] = pt;
                if (idx > 0)
                    runningLength += Vector3.Distance(splinePoints[idx - 1], pt);
                splineCumLengths[idx] = runningLength;
                idx++;
            }
        }

        splineTotalLength = Mathf.Max(0.01f, runningLength);
    }

    private static Vector3 EvaluateCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3
        );
    }

    private void EvaluateRoute(float u, out Vector3 position, out Vector3 tangent)
    {
        if (splinePoints == null || splinePoints.Length < 2)
        {
            position = vehicleRouteWaypoints != null && vehicleRouteWaypoints.Length > 0 ? vehicleRouteWaypoints[0] : Vector3.zero;
            tangent = Vector3.right;
            return;
        }

        float clampedU = Mathf.Clamp01(u);
        float targetDist = clampedU * splineTotalLength;

        int lo = 0;
        int hi = splineCumLengths.Length - 1;
        while (lo < hi - 1)
        {
            int mid = (lo + hi) >> 1;
            if (splineCumLengths[mid] <= targetDist)
                lo = mid;
            else
                hi = mid;
        }

        float segLen = Mathf.Max(0.0001f, splineCumLengths[hi] - splineCumLengths[lo]);
        float frac = Mathf.Clamp01((targetDist - splineCumLengths[lo]) / segLen);
        position = Vector3.Lerp(splinePoints[lo], splinePoints[hi], frac);

        int prevIdx = Mathf.Max(0, lo - 1);
        int nextIdx = Mathf.Min(splinePoints.Length - 1, hi + 1);
        Vector3 dir = splinePoints[nextIdx] - splinePoints[prevIdx];
        dir.y = 0f;
        tangent = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.right;
    }

    private IEnumerator RunEvacuationCinematicRoutine()
    {
        ResolveBuildings(out Bounds boundsE, out Bounds boundsF, out Bounds boundsG);

        Light sunLight = FindSceneSunLight();
        bool boostLight = sunLight != null && sunLight.intensity < 0.55f;
        float startSunIntensity = sunLight != null ? sunLight.intensity : 1f;
        Color startSunColor = sunLight != null ? sunLight.color : Color.white;
        Quaternion startSunRot = sunLight != null ? sunLight.transform.rotation : Quaternion.identity;
        float startAmbient = RenderSettings.ambientIntensity;

        float previousU = 0f;
        float prevSpeed = 0f;
        UpdateVehicleTransform(0f, 0f, 0f, 0f);

        // Key camera coordinates (verified clear of trees and inside map boundaries)
        Vector3 act1StartCam = new Vector3(-153.5f, 2.3f, 152.0f);
        Vector3 act1EndCam = new Vector3(-155.0f, 3.0f, 154.5f);
        Vector3 act2CraneEndCam = new Vector3(-86.0f, 16.5f, 182.0f);

        Vector3 beatEStartCam = new Vector3(-32.0f, 23.0f, -14.0f);
        Vector3 beatEEndCam = new Vector3(-36.0f, 26.0f, -8.0f);
        Vector3 beatFStartCam = new Vector3(-44.0f, 24.0f, 64.0f);
        Vector3 beatFEndCam = new Vector3(-48.0f, 27.0f, 72.0f);
        Vector3 beatGStartCam = new Vector3(-72.0f, 20.0f, 184.0f);
        Vector3 beatGEndCam = new Vector3(-56.0f, 24.0f, 188.0f);

        Vector3 act4EndCam = new Vector3(-34.0f, 38.0f, 195.0f);
        Vector3 act4PanoramaTarget = new Vector3(-108.0f, 7.0f, 24.0f);

        bool explodedE = false;
        bool explodedF = false;
        bool explodedG = false;

        float tTrans = Mathf.Max(0.2f, transitionInDuration);
        float tAct1 = Mathf.Max(1.0f, act1Duration);
        float tAct2 = Mathf.Max(1.5f, act2Duration);
        float tAct3 = Mathf.Max(4.5f, act3Duration);
        float tAct4 = Mathf.Max(2.0f, act4Duration);

        float totalDuration = tTrans + tAct1 + tAct2 + tAct3 + tAct4;
        float endElapsed = totalDuration;
        float elapsed = 0f;

#if UNITY_EDITOR
        if (isRunningEditorPreview && activeEditorPreviewMode == EditorPreviewMode.EvacuationOnly)
        {
            endElapsed = tTrans + tAct1 + tAct2;
        }
        else if (isRunningEditorPreview && activeEditorPreviewMode == EditorPreviewMode.ExplosionsOnly)
        {
            elapsed = tTrans + tAct1 + tAct2;
            previousU = EvaluateVehicleScheduleU(elapsed, tTrans, tAct1, tAct2, tAct3, tAct4);
            UpdateVehicleTransform(previousU, 0f, 0f, 0f);
            SetLetterboxProgress(1f);
            if (fadeCurtainGroup != null)
                fadeCurtainGroup.alpha = 0f;
        }
#endif

        while (elapsed < endElapsed)
        {
            float dt = Time.deltaTime;
            elapsed += dt;

            if (boostLight && sunLight != null)
            {
                float lt = Mathf.Clamp01(elapsed / 2.2f);
                sunLight.intensity = Mathf.Lerp(startSunIntensity, 0.88f, lt);
                sunLight.color = Color.Lerp(startSunColor, new Color(1f, 0.86f, 0.72f, 1f), lt);
                sunLight.transform.rotation = Quaternion.Slerp(startSunRot, Quaternion.Euler(22f, 155f, 0f), lt);
                RenderSettings.ambientIntensity = Mathf.Lerp(startAmbient, Mathf.Max(startAmbient, 0.65f), lt);
            }

            float u = EvaluateVehicleScheduleU(elapsed, tTrans, tAct1, tAct2, tAct3, tAct4);
            float stepDist = Mathf.Max(0f, (u - previousU) * splineTotalLength);
            float speed = dt > 0.0001f ? stepDist / dt : prevSpeed;
            float accel = dt > 0.0001f ? (speed - prevSpeed) / dt : 0f;
            previousU = u;
            prevSpeed = speed;

            UpdateVehicleTransform(u, stepDist, speed, accel);

            Vector3 vanPos = vehicleRoot != null ? vehicleRoot.position : vehicleRouteWaypoints[0];

            Vector3 desiredCamPos = act1StartCam;
            Vector3 desiredLookTarget = vanPos + new Vector3(0f, 1.35f, 0f);
            float desiredFov = 50f;

            if (elapsed < tTrans)
            {
                // Transisi masuk ke Adegan 1
                float p = Mathf.Clamp01(elapsed / tTrans);
                float curtainAlpha = p < 0.35f
                    ? Mathf.SmoothStep(0f, 1f, p / 0.35f)
                    : Mathf.SmoothStep(1f, 0f, (p - 0.35f) / 0.65f);
                if (fadeCurtainGroup != null)
                    fadeCurtainGroup.alpha = curtainAlpha;

                SetLetterboxProgress(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - 0.25f) / 0.75f)));
                desiredCamPos = act1StartCam;
                desiredLookTarget = vanPos + new Vector3(0f, 1.35f, 0f);
                desiredFov = 50f;
            }
            else if (elapsed < tTrans + tAct1)
            {
                // Adegan 1: Evacuation Begins
                if (fadeCurtainGroup != null) fadeCurtainGroup.alpha = 0f;
                SetLetterboxProgress(1f);

                float p = Mathf.SmoothStep(0f, 1f, (elapsed - tTrans) / tAct1);
                desiredCamPos = Vector3.Lerp(act1StartCam, act1EndCam, p);
                desiredLookTarget = Vector3.Lerp(
                    vanPos + new Vector3(0f, 1.35f, 0f),
                    vanPos + new Vector3(0f, 1.45f, -1.5f),
                    p
                );
                desiredFov = Mathf.Lerp(50f, 52f, p);
            }
            else if (elapsed < tTrans + tAct1 + tAct2)
            {
                // Adegan 2: Vehicle Departure (mobil mulai meninggalkan area gedung)
                float act2Time = elapsed - (tTrans + tAct1);
                float p = Mathf.Clamp01(act2Time / tAct2);
                float smoothP = Mathf.SmoothStep(0f, 1f, p);

                Vector3 chaseFollow = vanPos + new Vector3(-11f, 4.4f, 9f);
                desiredCamPos = p < 0.45f
                    ? Vector3.Lerp(act1EndCam, chaseFollow, Mathf.SmoothStep(0f, 1f, p / 0.45f))
                    : Vector3.Lerp(chaseFollow, act2CraneEndCam, Mathf.SmoothStep(0f, 1f, (p - 0.45f) / 0.55f));

                desiredLookTarget = Vector3.Lerp(
                    vanPos + new Vector3(0f, 1.35f, 0f),
                    Vector3.Lerp(vanPos, boundsG.center, 0.35f),
                    smoothP
                );
                desiredFov = Mathf.Lerp(52f, 56f, smoothP);
            }
            else if (elapsed < tTrans + tAct1 + tAct2 + tAct3)
            {
                // Adegan 3: Ledakan visual nyata berurutan Gedung E -> Gedung F -> Gedung G
                float act3Time = elapsed - (tTrans + tAct1 + tAct2);
                float beatDur = tAct3 / 3f;

                if (act3Time < beatDur)
                {
                    // Beat 3A: Gedung E Meledak & Hancur
                    float bp = Mathf.SmoothStep(0f, 1f, act3Time / beatDur);
                    desiredCamPos = Vector3.Lerp(beatEStartCam, beatEEndCam, bp);
                    desiredLookTarget = boundsE.center + new Vector3(0f, 1.5f, 0f);
                    desiredFov = 54f;

                    if (!explodedE && act3Time >= 0.35f)
                    {
                        explodedE = true;
                        TriggerBuildingExplosion("Gedung E", gedungE, boundsE, shakeStrength: 0.65f, scaleMultiplier: 1.25f);
                    }
                }
                else if (act3Time < beatDur * 2f)
                {
                    // Beat 3B: Gedung F Meledak & Hancur
                    float localT = act3Time - beatDur;
                    float bp = Mathf.SmoothStep(0f, 1f, localT / beatDur);
                    desiredCamPos = Vector3.Lerp(beatFStartCam, beatFEndCam, bp);
                    desiredLookTarget = boundsF.center + new Vector3(0f, 1.5f, 0f);
                    desiredFov = 54f;

                    if (!explodedF && localT >= 0.35f)
                    {
                        explodedF = true;
                        TriggerBuildingExplosion("Gedung F", gedungF, boundsF, shakeStrength: 0.72f, scaleMultiplier: 1.28f);
                    }
                }
                else
                {
                    // Beat 3C: Gedung G Meledak di belakang mobil evakuasi yang terus menjauh
                    float localT = act3Time - beatDur * 2f;
                    float bp = Mathf.SmoothStep(0f, 1f, localT / beatDur);
                    desiredCamPos = Vector3.Lerp(beatGStartCam, beatGEndCam, bp);
                    desiredLookTarget = Vector3.Lerp(boundsG.center + new Vector3(0f, 1.8f, 0f), vanPos + new Vector3(0f, 1.2f, 0f), 0.25f);
                    desiredFov = 58f;

                    if (!explodedG && localT >= 0.35f)
                    {
                        explodedG = true;
                        TriggerBuildingExplosion("Gedung G", gedungG, boundsG, shakeStrength: 0.90f, scaleMultiplier: 1.35f);
                    }
                }
            }
            else
            {
                // Adegan 4: Final Panoramic Aftermath (ketiga gedung jadi reruntuhan berasap) & Fade Out ke Credit Scene
                float act4Time = elapsed - (tTrans + tAct1 + tAct2 + tAct3);
                float p = Mathf.Clamp01(act4Time / tAct4);
                float smoothP = Mathf.SmoothStep(0f, 1f, p);

                desiredCamPos = Vector3.Lerp(beatGEndCam, act4EndCam, smoothP);
                desiredLookTarget = Vector3.Lerp(boundsG.center, act4PanoramaTarget, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p * 1.4f)));
                desiredFov = Mathf.Lerp(58f, 62f, smoothP);

                float fadeStart = Mathf.Max(0f, tAct4 - 1.8f);
                if (fadeCurtainGroup != null)
                {
                    fadeCurtainGroup.alpha = act4Time >= fadeStart
                        ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((act4Time - fadeStart) / 1.8f))
                        : 0f;
                }
            }

#if UNITY_EDITOR
            if (isRunningEditorPreview && activeEditorPreviewMode == EditorPreviewMode.EvacuationOnly && fadeCurtainGroup != null)
            {
                float previewFadeStart = Mathf.Max(0f, endElapsed - 0.8f);
                if (elapsed >= previewFadeStart)
                {
                    fadeCurtainGroup.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - previewFadeStart) / 0.8f));
                }
            }
#endif

            // Tick seluruh sistem visual kehancuran
            UpdatePendingRuinActions(dt);
            UpdateVolumetricBlasts(dt);
            UpdateFlyingDebris(dt);
            UpdateCollapsingBuildings(dt);
            UpdateActiveExplosionLights(dt);

            if (mainCamera != null)
            {
                Vector3 shakeOffset = EvaluateCameraShakeOffset(dt);
                mainCamera.transform.position = desiredCamPos + shakeOffset;

                Vector3 lookDir = desiredLookTarget - desiredCamPos;
                if (lookDir.sqrMagnitude > 0.001f)
                {
                    Quaternion baseRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                    mainCamera.transform.rotation = baseRot * EvaluateCameraShakeRotation();
                }

                mainCamera.fieldOfView = desiredFov;
            }

            yield return null;
        }

        if (fadeCurtainGroup != null)
            fadeCurtainGroup.alpha = 1f;

#if UNITY_EDITOR
        if (isRunningEditorPreview &&
            (activeEditorPreviewMode == EditorPreviewMode.EvacuationOnly ||
             activeEditorPreviewMode == EditorPreviewMode.ExplosionsOnly))
        {
            Debug.Log($"[EvacuationEndingManager] Editor Preview ({activeEditorPreviewMode}) selesai. Menghentikan Play Mode...");
            UnityEditor.EditorApplication.isPlaying = false;
            yield break;
        }
#endif

        FinishCinematicTransition();
    }

    private float EvaluateVehicleScheduleU(float elapsed, float tTrans, float tAct1, float tAct2, float tAct3, float tAct4)
    {
        float departStart = tTrans + Mathf.Max(0.4f, tAct1 - 1.0f);
        float act1End = tTrans + tAct1;
        float act2End = act1End + tAct2;
        float act3End = act2End + tAct3;
        float act4End = act3End + tAct4;

        if (elapsed <= departStart)
            return 0f;

        if (elapsed <= act1End)
        {
            float p = Mathf.Clamp01((elapsed - departStart) / Mathf.Max(0.01f, act1End - departStart));
            return Mathf.Lerp(0f, 0.04f, p * p);
        }

        if (elapsed <= act2End)
        {
            float p = Mathf.Clamp01((elapsed - act1End) / tAct2);
            return Mathf.Lerp(0.04f, 0.42f, Mathf.SmoothStep(0f, 1f, p));
        }

        if (elapsed <= act3End)
        {
            float p = Mathf.Clamp01((elapsed - act2End) / tAct3);
            return Mathf.Lerp(0.42f, 0.82f, p);
        }

        float p4 = Mathf.Clamp01((elapsed - act3End) / Mathf.Max(0.01f, act4End - act3End));
        return Mathf.Lerp(0.82f, 1.00f, p4);
    }

    private void UpdateVehicleTransform(float u, float stepDistance, float speed, float accel)
    {
        if (vehicleRoot == null)
            return;

        EvaluateRoute(u, out Vector3 routePos, out Vector3 tangent);

        float idleVibration = Mathf.Sin(Time.time * 28f) * 0.004f;
        float roadBob = speed > 0.25f ? Mathf.Sin(Time.time * 13f) * 0.025f : idleVibration;
        routePos.y = vehicleGroundY + vehicleGroundOffsetY + roadBob;

        Quaternion heading = Quaternion.LookRotation(tangent, Vector3.up);
        float pitch = Mathf.Clamp(-accel * 0.28f, -2.5f, 2.2f);
        vehicleRoot.SetPositionAndRotation(routePos, heading * Quaternion.Euler(pitch, 0f, 0f));

        if (wheelPivots.Count > 0 && vehicleWheelRadius > 0.01f)
        {
            float spinDegrees = (stepDistance / vehicleWheelRadius) * Mathf.Rad2Deg;
            for (int i = 0; i < wheelPivots.Count; i++)
            {
                if (wheelPivots[i] != null)
                    wheelPivots[i].Rotate(Vector3.right, spinDegrees, Space.Self);
            }
        }

        if (roofBeaconLight != null)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 12f);
            roofBeaconLight.intensity = Mathf.Lerp(1.2f, 9.5f, pulse * pulse);
        }

        if (rearTireDustParticles != null)
        {
            var emission = rearTireDustParticles.emission;
            emission.rateOverTime = speed > 0.4f ? Mathf.Clamp(speed * 3.5f, 4f, 32f) : 0f;
        }
    }

    private void ResolveBuildings(out Bounds bE, out Bounds bF, out Bounds bG)
    {
        GameObject campus = GameObject.Find("Campus_Buildings");
        if (campus != null)
        {
            foreach (Transform child in campus.transform)
            {
                if (child == null) continue;
                string upper = child.name.ToUpperInvariant();
                if (gedungE == null && (upper.Contains("GEDUNGE") || upper.Contains("GEDUNG_E")))
                    gedungE = child;
                else if (gedungF == null && (upper.Contains("GEDUNGF") || upper.Contains("GEDUNG_F")))
                    gedungF = child;
                else if (gedungG == null && (upper.Contains("GEDUNGG") || upper.Contains("GEDUNG_G")))
                    gedungG = child;
            }
        }

        bE = ComputeBoundsWithFallback(gedungE, new Vector3(-69.6f, 6.5f, -70.0f), new Vector3(31f, 13f, 45f));
        bF = ComputeBoundsWithFallback(gedungF, new Vector3(-98.9f, 6.5f, 18.0f), new Vector3(31f, 13f, 45f));
        bG = ComputeBoundsWithFallback(gedungG, new Vector3(-157.2f, 6.5f, 113.0f), new Vector3(31f, 13f, 45f));
    }

    private static Bounds ComputeBoundsWithFallback(Transform target, Vector3 fallbackCenter, Vector3 fallbackSize)
    {
        if (target != null)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    b.Encapsulate(renderers[i].bounds);
                }
                return b;
            }
        }

        return new Bounds(fallbackCenter, fallbackSize);
    }

    private void TriggerBuildingExplosion(string label, Transform buildingRoot, Bounds bounds, float shakeStrength, float scaleMultiplier)
    {
        EnsureParticleMaterials();

        Vector3[] blastPoints =
        {
            new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.55f, bounds.center.z),
            new Vector3(bounds.center.x - bounds.extents.x * 0.55f, bounds.min.y + bounds.size.y * 0.45f, bounds.center.z - bounds.extents.z * 0.35f),
            new Vector3(bounds.center.x + bounds.extents.x * 0.55f, bounds.min.y + bounds.size.y * 0.65f, bounds.center.z + bounds.extents.z * 0.35f)
        };

        GameObject blastGroup = new GameObject($"Explosion_{label}");
        blastGroup.transform.SetParent(destructionContainer, true);
        blastGroup.transform.position = blastPoints[0];

        // 1. Bola api volumetrik 3D + cincin shockwave agar ledakan tampak masif & nyata
        SpawnVolumetricBlastSpheres(blastGroup.transform, blastPoints, scaleMultiplier);

        // 2. Particle System berlapis (fireball, asap tebal, api atap, shockwave, sparks/debris)
        for (int i = 0; i < blastPoints.Length; i++)
        {
            float clusterScale = (i == 0 ? 1.15f : 0.85f) * scaleMultiplier;
            SpawnFireballCluster(blastGroup.transform, blastPoints[i], clusterScale);
            SpawnSmokeColumn(blastGroup.transform, blastPoints[i] + Vector3.up * 2.0f, clusterScale);
            SpawnRoofFirePlume(blastGroup.transform, new Vector3(blastPoints[i].x, bounds.min.y + 3.2f, blastPoints[i].z), clusterScale);
        }

        SpawnShockwaveRing(blastGroup.transform, blastPoints[0], scaleMultiplier);
        SpawnSparksAndDebris(blastGroup.transform, blastPoints[0], scaleMultiplier);

        // 3. Cahaya ledakan dinamis
        GameObject lightObj = new GameObject($"FlashLight_{label}");
        lightObj.transform.SetParent(blastGroup.transform, false);
        lightObj.transform.position = blastPoints[0] + Vector3.up * 4f;
        Light flash = lightObj.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = new Color(1f, 0.16f, 0.06f, 1f);
        flash.range = 175f;
        flash.intensity = 950f;

        activeFlashLights.Add(new FlashLightState
        {
            light = flash,
            peakIntensity = 950f,
            baseGlowIntensity = 65f,
            elapsed = 0f
        });

        // 4. Hancurkan gedung secara visual: ledakkan potongan mesh, runtuhkan struktur atas, & munculkan reruntuhan permanen
        DestroyBuildingVisually(label, buildingRoot, bounds);

        // 5. Audio ledakan & getaran kamera
        PlayExplosionSfx();
        cameraShakeTrauma = 1f;
        cameraShakeStrength = Mathf.Max(cameraShakeStrength, shakeStrength);

        Debug.Log($"[EvacuationEndingManager] Ledakan & kehancuran visual terpicu pada {label}.");
    }

    private void DestroyBuildingVisually(string label, Transform buildingRoot, Bounds bounds)
    {
        List<GameObject> upperObjectsToHide = new List<GameObject>();

        if (buildingRoot != null)
        {
            foreach (Collider col in buildingRoot.GetComponentsInChildren<Collider>(true))
            {
                col.enabled = false;
            }

            MeshRenderer[] allRenderers = buildingRoot.GetComponentsInChildren<MeshRenderer>(true);
            List<MeshRenderer> flyingCandidates = new List<MeshRenderer>();

            for (int i = 0; i < allRenderers.Length; i++)
            {
                MeshRenderer mr = allRenderers[i];
                if (mr == null || !mr.gameObject.activeInHierarchy)
                    continue;

                float heightRatio = Mathf.InverseLerp(bounds.min.y, bounds.max.y, mr.bounds.center.y);
                if (heightRatio > 0.35f)
                {
                    flyingCandidates.Add(mr);
                }
                else
                {
                    TintRendererMaterialsRuntime(mr, new Color(0.08f, 0.07f, 0.07f, 1f), 0.85f);
                }
            }

            // Ambil maksimal 48 potongan mesh secara merata agar beterbangan ke segala arah
            int maxFlying = 48;
            int stride = flyingCandidates.Count > maxFlying ? Mathf.Max(1, flyingCandidates.Count / maxFlying) : 1;
            int flyingSpawned = 0;

            for (int i = 0; i < flyingCandidates.Count; i++)
            {
                MeshRenderer mr = flyingCandidates[i];
                if (mr == null) continue;

                bool pickAsFlying = (i % stride == 0) && flyingSpawned < maxFlying;
                if (pickAsFlying)
                {
                    flyingSpawned++;
                    Transform chunk = mr.transform;
                    chunk.SetParent(destructionContainer, true);
                    TintRendererMaterialsRuntime(mr, new Color(0.11f, 0.10f, 0.10f, 1f), 0.78f);

                    Vector3 radialDir = (mr.bounds.center - bounds.center);
                    radialDir.y = 0f;
                    if (radialDir.sqrMagnitude < 0.05f)
                    {
                        float angle = Random.Range(0f, Mathf.PI * 2f);
                        radialDir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    }
                    else
                    {
                        radialDir.Normalize();
                    }

                    Vector3 velocity = radialDir * Random.Range(14f, 32f) + Vector3.up * Random.Range(10f, 26f);
                    Vector3 angVel = new Vector3(
                        Random.Range(-320f, 320f),
                        Random.Range(-320f, 320f),
                        Random.Range(-320f, 320f)
                    );

                    activeFlyingChunks.Add(new FlyingDebrisState
                    {
                        target = chunk,
                        velocity = velocity,
                        angularVelocity = angVel,
                        groundY = Random.Range(0.25f, 0.75f),
                        settled = false
                    });
                }
                else
                {
                    float heightRatio = Mathf.InverseLerp(bounds.min.y, bounds.max.y, mr.bounds.center.y);
                    if (heightRatio > 0.42f)
                    {
                        upperObjectsToHide.Add(mr.gameObject);
                    }
                    else
                    {
                        TintRendererMaterialsRuntime(mr, new Color(0.08f, 0.07f, 0.07f, 1f), 0.85f);
                    }
                }
            }

            // Runtuhkan bagian struktur bawah gedung agar tampak amblas, hangus & miring permanen
            Vector3 startScale = buildingRoot.localScale;
            Vector3 endScale = new Vector3(startScale.x * 1.03f, startScale.y * 0.36f, startScale.z * 1.03f);
            Vector3 startPos = buildingRoot.position;
            Vector3 endPos = new Vector3(startPos.x, startPos.y - 1.6f, startPos.z);
            Quaternion startRot = buildingRoot.rotation;
            Quaternion endRot = startRot * Quaternion.Euler(Random.Range(-5.0f, 5.0f), 0f, Random.Range(-5.0f, 5.0f));

            collapsingBuildings.Add(new BuildingCollapseState
            {
                target = buildingRoot,
                startScale = startScale,
                endScale = endScale,
                startPos = startPos,
                endPos = endPos,
                startRot = startRot,
                endRot = endRot,
                elapsed = 0f,
                duration = 0.85f
            });
        }

        // Di puncak kilatan fireball (0.14s), hilangkan atap & lantai atas serta munculkan gundukan reruntuhan permanen
        pendingRuinActions.Add(new DelayedRuinAction
        {
            delayRemaining = 0.14f,
            hideUpperStructure = true,
            spawnRubble = true,
            upperObjects = upperObjectsToHide,
            label = label,
            bounds = bounds,
            parentContainer = destructionContainer
        });
    }

    private void SpawnRubbleRuins(string label, Bounds bounds, Transform parentContainer)
    {
        EnsureParticleMaterials();

        GameObject ruinGroup = new GameObject($"Ruins_{label}");
        ruinGroup.transform.SetParent(parentContainer, true);
        ruinGroup.transform.position = new Vector3(bounds.center.x, 0f, bounds.center.z);

        // 16 gundukan batu/beton dari asset Rock_Cluster_LowPoly.obj
        for (int i = 0; i < 16; i++)
        {
            float nx = Random.Range(-0.44f, 0.44f);
            float nz = Random.Range(-0.44f, 0.44f);
            float centerWeight = 1f - Mathf.Clamp01(new Vector2(nx, nz).magnitude * 1.5f);
            Vector3 pos = new Vector3(
                bounds.center.x + nx * bounds.size.x,
                Random.Range(0f, 2.2f * centerWeight),
                bounds.center.z + nz * bounds.size.z
            );

            GameObject rockObj = rockRubblePrefab != null
                ? Instantiate(rockRubblePrefab, pos, Quaternion.Euler(Random.Range(-22f, 22f), Random.Range(0f, 360f), Random.Range(-22f, 22f)), ruinGroup.transform)
                : GameObject.CreatePrimitive(PrimitiveType.Cube);

            if (rockRubblePrefab == null)
            {
                rockObj.transform.SetParent(ruinGroup.transform, true);
                rockObj.transform.position = pos;
                rockObj.transform.rotation = Quaternion.Euler(Random.Range(-25f, 25f), Random.Range(0f, 360f), Random.Range(-25f, 25f));
            }

            float s = Random.Range(1.8f, 4.4f);
            rockObj.transform.localScale = new Vector3(s * Random.Range(0.9f, 1.4f), s * Random.Range(0.7f, 1.25f), s * Random.Range(0.9f, 1.4f));

            foreach (Collider col in rockObj.GetComponentsInChildren<Collider>(true))
                Destroy(col);

            foreach (Renderer r in rockObj.GetComponentsInChildren<Renderer>(true))
            {
                if (rubbleDarkMat != null)
                {
                    Material[] mats = new Material[r.sharedMaterials.Length];
                    for (int m = 0; m < mats.Length; m++) mats[m] = rubbleDarkMat;
                    r.sharedMaterials = mats;
                }
            }
        }

        // 18 patahan balok & pelat beton gedung berserakan/miring di atas puing
        for (int i = 0; i < 18; i++)
        {
            float nx = Random.Range(-0.42f, 0.42f);
            float nz = Random.Range(-0.42f, 0.42f);
            float centerWeight = 1f - Mathf.Clamp01(new Vector2(nx, nz).magnitude * 1.4f);
            Vector3 pos = new Vector3(
                bounds.center.x + nx * bounds.size.x,
                Random.Range(0.4f, 4.8f * centerWeight + 0.8f),
                bounds.center.z + nz * bounds.size.z
            );

            GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = $"BrokenConcreteSlab_{i}";
            slab.transform.SetParent(ruinGroup.transform, true);
            slab.transform.position = pos;
            slab.transform.rotation = Quaternion.Euler(Random.Range(-38f, 38f), Random.Range(0f, 360f), Random.Range(-38f, 38f));
            slab.transform.localScale = new Vector3(
                Random.Range(3.2f, 8.5f),
                Random.Range(0.55f, 1.6f),
                Random.Range(2.4f, 6.8f)
            );

            Collider col = slab.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Renderer r = slab.GetComponent<Renderer>();
            if (r != null && rubbleDarkMat != null)
                r.sharedMaterial = rubbleDarkMat;
        }

        // 5 titik bara api membara di sela reruntuhan
        for (int i = 0; i < 5; i++)
        {
            Vector3 emberPos = new Vector3(
                bounds.center.x + Random.Range(-0.28f, 0.28f) * bounds.size.x,
                Random.Range(0.8f, 2.8f),
                bounds.center.z + Random.Range(-0.28f, 0.28f) * bounds.size.z
            );

            GameObject ember = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ember.name = $"RubbleEmber_{i}";
            ember.transform.SetParent(ruinGroup.transform, true);
            ember.transform.position = emberPos;
            ember.transform.localScale = new Vector3(Random.Range(2.4f, 4.5f), Random.Range(0.7f, 1.3f), Random.Range(2.4f, 4.5f));

            Collider col = ember.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Renderer r = ember.GetComponent<Renderer>();
            if (r != null && emberMat != null)
                r.sharedMaterial = emberMat;
        }
    }

    private static void TintRendererMaterialsRuntime(Renderer r, Color scorchColor, float amount)
    {
        if (r == null) return;
        Material[] mats = r.materials;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] == null) continue;
            if (mats[i].HasProperty("_BaseColor"))
            {
                Color orig = mats[i].GetColor("_BaseColor");
                mats[i].SetColor("_BaseColor", Color.Lerp(orig, scorchColor, amount));
            }
            if (mats[i].HasProperty("_Color"))
            {
                Color orig = mats[i].GetColor("_Color");
                mats[i].SetColor("_Color", Color.Lerp(orig, scorchColor, amount));
            }
        }
        r.materials = mats;
    }

    private void SpawnVolumetricBlastSpheres(Transform parent, Vector3[] blastPoints, float scale)
    {
        // Inti merah terang menyala
        CreateVolumetricSphere(
            parent,
            blastPoints[0],
            startScale: 4f * scale,
            endScale: 30f * scale,
            verticalRatio: 0.9f,
            riseSpeed: 6f,
            color: new Color(1f, 0.28f, 0.14f, 0.95f),
            duration: 0.85f
        );

        // Bola ledakan merah membara di pusat dan sayap gedung
        for (int i = 0; i < blastPoints.Length; i++)
        {
            float s = (i == 0 ? 1.0f : 0.78f) * scale;
            CreateVolumetricSphere(
                parent,
                blastPoints[i] + Vector3.up * 1.5f,
                startScale: 5f * s,
                endScale: Random.Range(36f, 44f) * s,
                verticalRatio: 1.05f,
                riseSpeed: Random.Range(8f, 13f),
                color: i == 0 ? new Color(1f, 0.12f, 0.05f, 0.92f) : new Color(0.88f, 0.06f, 0.03f, 0.88f),
                duration: Random.Range(1.15f, 1.55f)
            );
        }

        // Cincin shockwave merah horizontal meluas cepat
        CreateVolumetricSphere(
            parent,
            blastPoints[0],
            startScale: 6f * scale,
            endScale: 65f * scale,
            verticalRatio: 0.08f,
            riseSpeed: 1f,
            color: new Color(1f, 0.18f, 0.08f, 0.72f),
            duration: 0.72f
        );
    }

    private void CreateVolumetricSphere(
        Transform parent,
        Vector3 worldPos,
        float startScale,
        float endScale,
        float verticalRatio,
        float riseSpeed,
        Color color,
        float duration)
    {
        Material mat = null;
        if (volumetricBlastMaterial != null)
        {
            mat = new Material(volumetricBlastMaterial);
        }
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null && glowParticleMaterial != null) shader = glowParticleMaterial.shader;
            if (shader == null && concreteRubbleMaterial != null) shader = concreteRubbleMaterial.shader;
            if (shader == null) return;
            mat = new Material(shader);
        }

        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 2f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.One);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = 3050;
        mat.SetColor("_BaseColor", color);
        mat.SetColor("_Color", color);

        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "VolumetricBlastSphere";
        sphere.transform.SetParent(parent, true);
        sphere.transform.position = worldPos;
        sphere.transform.localScale = new Vector3(startScale, startScale * verticalRatio, startScale);

        Collider col = sphere.GetComponent<Collider>();
        if (col != null) Destroy(col);

        Renderer r = sphere.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        activeVolumetricBlasts.Add(new VolumetricBlastState
        {
            target = sphere.transform,
            material = mat,
            startScale = startScale,
            endScale = endScale,
            verticalScaleRatio = verticalRatio,
            riseSpeed = riseSpeed,
            baseColor = color,
            elapsed = 0f,
            duration = duration
        });
    }

    private void SpawnFireballCluster(Transform parent, Vector3 worldPos, float scale)
    {
        GameObject go = new GameObject("FireballBurst");
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 2.2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.0f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(9f * scale, 23f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(12f * scale, 22f * scale);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 100;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 60) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 4.5f * scale;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f),
            new Keyframe(0.25f, 1.45f),
            new Keyframe(1f, 0.30f)
        ));

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1f, 0.34f, 0.16f), 0f),
                new GradientColorKey(new Color(0.95f, 0.10f, 0.04f), 0.35f),
                new GradientColorKey(new Color(0.60f, 0.03f, 0.02f), 0.72f),
                new GradientColorKey(new Color(0.18f, 0.04f, 0.04f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.12f),
                new GradientAlphaKey(0.68f, 0.65f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colOverLife.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        if (psr != null && fireballMat != null)
            psr.sharedMaterial = fireballMat;

        ps.Clear(true);
        ps.Play(true);
    }

    private void SpawnShockwaveRing(Transform parent, Vector3 worldPos, float scale)
    {
        GameObject go = new GameObject("ShockwaveRing");
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1.2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(26f * scale, 40f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(7f * scale, 12f * scale);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 60;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 45) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 3.5f * scale;

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1f, 0.28f, 0.12f), 0f),
                new GradientColorKey(new Color(0.88f, 0.07f, 0.03f), 0.5f),
                new GradientColorKey(new Color(0.42f, 0.03f, 0.02f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.90f, 0f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colOverLife.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        if (psr != null && fireballMat != null)
            psr.sharedMaterial = fireballMat;

        ps.Clear(true);
        ps.Play(true);
    }

    private void SpawnSparksAndDebris(Transform parent, Vector3 worldPos, float scale)
    {
        GameObject go = new GameObject("SparksAndDebris");
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 2.8f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(18f * scale, 36f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
        main.gravityModifier = 1.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 160;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 130) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 58f;
        shape.radius = 5.5f * scale;

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1f, 0.36f, 0.14f), 0f),
                new GradientColorKey(new Color(0.95f, 0.09f, 0.03f), 0.5f),
                new GradientColorKey(new Color(0.30f, 0.03f, 0.02f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.85f, 0.65f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colOverLife.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        if (psr != null && sparksMat != null)
            psr.sharedMaterial = sparksMat;

        ps.Clear(true);
        ps.Play(true);
    }

    private void SpawnSmokeColumn(Transform parent, Vector3 worldPos, float scale)
    {
        GameObject go = new GameObject("SmokeColumn");
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 4.0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(8.0f, 11.0f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(7.0f * scale, 12.5f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(15f * scale, 26f * scale);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 160;

        var emission = ps.emission;
        emission.rateOverTime = 16f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0.08f, 26) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 24f;
        shape.radius = 6.0f * scale;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.5f, 1.40f),
            new Keyframe(1f, 2.15f)
        ));

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.26f, 0.07f, 0.06f), 0f),
                new GradientColorKey(new Color(0.12f, 0.10f, 0.10f), 0.35f),
                new GradientColorKey(new Color(0.08f, 0.08f, 0.09f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.84f, 0.15f),
                new GradientAlphaKey(0.52f, 0.72f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colOverLife.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        if (psr != null && smokeMat != null)
            psr.sharedMaterial = smokeMat;

        ps.Clear(true);
        ps.Play(true);
    }

    private void SpawnRoofFirePlume(Transform parent, Vector3 worldPos, float scale)
    {
        GameObject go = new GameObject("LingeringRoofFire");
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 2.0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4.0f, 8.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(5.5f * scale, 10.5f * scale);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 70;

        var emission = ps.emission;
        emission.rateOverTime = 16f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 5.5f * scale;

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1f, 0.26f, 0.10f), 0f),
                new GradientColorKey(new Color(0.88f, 0.08f, 0.03f), 0.55f),
                new GradientColorKey(new Color(0.24f, 0.04f, 0.03f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.85f, 0.25f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colOverLife.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        if (psr != null && fireballMat != null)
            psr.sharedMaterial = fireballMat;

        ps.Clear(true);
        ps.Play(true);
    }

    private void UpdatePendingRuinActions(float dt)
    {
        for (int i = pendingRuinActions.Count - 1; i >= 0; i--)
        {
            DelayedRuinAction action = pendingRuinActions[i];
            action.delayRemaining -= dt;
            if (action.delayRemaining <= 0f)
            {
                if (action.hideUpperStructure && action.upperObjects != null)
                {
                    for (int u = 0; u < action.upperObjects.Count; u++)
                    {
                        if (action.upperObjects[u] != null)
                            action.upperObjects[u].SetActive(false);
                    }
                }

                if (action.spawnRubble)
                {
                    SpawnRubbleRuins(action.label, action.bounds, action.parentContainer);
                }

                pendingRuinActions.RemoveAt(i);
            }
            else
            {
                pendingRuinActions[i] = action;
            }
        }
    }

    private void UpdateVolumetricBlasts(float dt)
    {
        for (int i = activeVolumetricBlasts.Count - 1; i >= 0; i--)
        {
            VolumetricBlastState blast = activeVolumetricBlasts[i];
            if (blast.target == null)
            {
                activeVolumetricBlasts.RemoveAt(i);
                continue;
            }

            blast.elapsed += dt;
            float p = Mathf.Clamp01(blast.elapsed / Mathf.Max(0.01f, blast.duration));
            float expand = 1f - Mathf.Pow(1f - p, 2.5f);
            float scale = Mathf.Lerp(blast.startScale, blast.endScale, expand);

            blast.target.localScale = new Vector3(scale, scale * blast.verticalScaleRatio, scale);
            blast.target.position += Vector3.up * (blast.riseSpeed * dt * (1f - p));

            if (blast.material != null)
            {
                float alphaFade = p < 0.15f ? (p / 0.15f) : (1f - Mathf.Clamp01((p - 0.15f) / 0.85f));
                Color c = blast.baseColor;
                c.a = blast.baseColor.a * alphaFade * alphaFade;
                blast.material.SetColor("_BaseColor", c);
                blast.material.SetColor("_Color", c);
            }

            if (p >= 1f)
            {
                Destroy(blast.target.gameObject);
                activeVolumetricBlasts.RemoveAt(i);
            }
            else
            {
                activeVolumetricBlasts[i] = blast;
            }
        }
    }

    private void UpdateFlyingDebris(float dt)
    {
        for (int i = 0; i < activeFlyingChunks.Count; i++)
        {
            FlyingDebrisState chunk = activeFlyingChunks[i];
            if (chunk.settled || chunk.target == null)
                continue;

            chunk.velocity += Vector3.up * (-22f * dt);
            Vector3 nextPos = chunk.target.position + chunk.velocity * dt;

            if (nextPos.y <= chunk.groundY)
            {
                nextPos.y = chunk.groundY;
                chunk.target.position = nextPos;
                chunk.settled = true;
            }
            else
            {
                chunk.target.position = nextPos;
                chunk.target.Rotate(chunk.angularVelocity * dt, Space.World);
            }

            activeFlyingChunks[i] = chunk;
        }
    }

    private void UpdateCollapsingBuildings(float dt)
    {
        for (int i = collapsingBuildings.Count - 1; i >= 0; i--)
        {
            BuildingCollapseState state = collapsingBuildings[i];
            if (state.target == null)
            {
                collapsingBuildings.RemoveAt(i);
                continue;
            }

            state.elapsed += dt;
            float p = Mathf.Clamp01(state.elapsed / Mathf.Max(0.01f, state.duration));
            float easeIn = p * p;

            state.target.localScale = Vector3.Lerp(state.startScale, state.endScale, easeIn);
            state.target.position = Vector3.Lerp(state.startPos, state.endPos, easeIn);
            state.target.rotation = Quaternion.Slerp(state.startRot, state.endRot, easeIn);

            if (state.elapsed >= state.duration)
                collapsingBuildings.RemoveAt(i);
            else
                collapsingBuildings[i] = state;
        }
    }

    private void UpdateActiveExplosionLights(float dt)
    {
        for (int i = 0; i < activeFlashLights.Count; i++)
        {
            FlashLightState state = activeFlashLights[i];
            if (state.light == null) continue;

            state.elapsed += dt;
            if (state.elapsed < 1.4f)
            {
                float t = Mathf.Clamp01(state.elapsed / 1.4f);
                state.light.intensity = Mathf.Lerp(state.peakIntensity, state.baseGlowIntensity, 1f - Mathf.Pow(1f - t, 3f));
            }
            else
            {
                float flicker = 0.8f + 0.25f * Mathf.PerlinNoise(Time.time * 7f, i * 13.7f);
                state.light.intensity = state.baseGlowIntensity * flicker;
            }

            activeFlashLights[i] = state;
        }
    }

    private Vector3 EvaluateCameraShakeOffset(float dt)
    {
        if (cameraShakeTrauma <= 0f)
            return Vector3.zero;

        cameraShakeTrauma = Mathf.Max(0f, cameraShakeTrauma - dt / 1.2f);
        float mag = cameraShakeTrauma * cameraShakeTrauma * cameraShakeStrength;
        float t = Time.time * 24f;
        return new Vector3(
            (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 2f * mag,
            (Mathf.PerlinNoise(t, 7.9f) - 0.5f) * 2f * mag,
            (Mathf.PerlinNoise(t, 19.1f) - 0.5f) * 1.2f * mag
        );
    }

    private Quaternion EvaluateCameraShakeRotation()
    {
        if (cameraShakeTrauma <= 0f)
            return Quaternion.identity;

        float mag = cameraShakeTrauma * cameraShakeTrauma * cameraShakeStrength * 2.1f;
        float t = Time.time * 22f;
        return Quaternion.Euler(
            (Mathf.PerlinNoise(t, 31.4f) - 0.5f) * mag,
            (Mathf.PerlinNoise(t, 42.8f) - 0.5f) * mag,
            (Mathf.PerlinNoise(t, 53.2f) - 0.5f) * mag * 1.4f
        );
    }

    private void EnsureParticleMaterials()
    {
        if (softRadialTexture == null)
            softRadialTexture = CreateSoftRadialTexture(64);

        Shader fallbackUrpParticles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Shader fallbackUrpLit = Shader.Find("Universal Render Pipeline/Lit");
        Shader fallbackUrpUnlit = Shader.Find("Universal Render Pipeline/Unlit");

        if (fallbackUrpParticles == null)
            fallbackUrpParticles = fallbackUrpUnlit != null ? fallbackUrpUnlit : fallbackUrpLit;
        if (fallbackUrpUnlit == null)
            fallbackUrpUnlit = volumetricBlastMaterial != null
                ? volumetricBlastMaterial.shader
                : (fallbackUrpParticles != null ? fallbackUrpParticles : fallbackUrpLit);
        if (fallbackUrpLit == null && concreteRubbleMaterial != null)
            fallbackUrpLit = concreteRubbleMaterial.shader;

        if (fireballMat == null)
        {
            fireballMat = glowParticleMaterial != null
                ? new Material(glowParticleMaterial)
                : (fallbackUrpParticles != null ? new Material(fallbackUrpParticles) : null);

            if (fireballMat != null)
            {
                fireballMat.DisableKeyword("_ALPHATEST_ON");
                fireballMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                fireballMat.EnableKeyword("_EMISSION");
                fireballMat.SetFloat("_AlphaClip", 0f);
                fireballMat.SetFloat("_Surface", 1f);
                fireballMat.SetFloat("_Blend", 2f);
                fireballMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                fireballMat.SetFloat("_DstBlend", (float)BlendMode.One);
                fireballMat.SetFloat("_ZWrite", 0f);
                fireballMat.SetOverrideTag("RenderType", "Transparent");
                fireballMat.renderQueue = 3000;
                fireballMat.SetColor("_BaseColor", new Color(1f, 0.22f, 0.10f, 1f));
                fireballMat.SetColor("_Color", new Color(1f, 0.22f, 0.10f, 1f));
                fireballMat.SetColor("_EmissionColor", new Color(5.5f, 0.55f, 0.14f, 1f));
                fireballMat.SetTexture("_BaseMap", softRadialTexture);
                fireballMat.SetTexture("_MainTex", softRadialTexture);
            }
        }

        if (sparksMat == null && fireballMat != null)
        {
            sparksMat = new Material(fireballMat);
            sparksMat.SetColor("_BaseColor", new Color(1f, 0.26f, 0.10f, 1f));
            sparksMat.SetColor("_Color", new Color(1f, 0.26f, 0.10f, 1f));
            sparksMat.SetColor("_EmissionColor", new Color(7.5f, 0.85f, 0.18f, 1f));
        }

        if (smokeMat == null)
        {
            if (simpleParticleMaterial != null)
                smokeMat = new Material(simpleParticleMaterial);
            else if (glowParticleMaterial != null)
                smokeMat = new Material(glowParticleMaterial);
            else if (fallbackUrpParticles != null)
                smokeMat = new Material(fallbackUrpParticles);

            if (smokeMat != null)
            {
                smokeMat.DisableKeyword("_ALPHATEST_ON");
                smokeMat.DisableKeyword("_EMISSION");
                smokeMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                smokeMat.SetFloat("_AlphaClip", 0f);
                smokeMat.SetFloat("_Surface", 1f);
                smokeMat.SetFloat("_Blend", 0f);
                smokeMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                smokeMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                smokeMat.SetFloat("_ZWrite", 0f);
                smokeMat.SetOverrideTag("RenderType", "Transparent");
                smokeMat.renderQueue = 3000;
                smokeMat.SetColor("_BaseColor", new Color(0.85f, 0.85f, 0.85f, 1f));
                smokeMat.SetColor("_Color", new Color(0.85f, 0.85f, 0.85f, 1f));
                smokeMat.SetColor("_EmissionColor", Color.black);
                smokeMat.SetTexture("_BaseMap", softRadialTexture);
                smokeMat.SetTexture("_MainTex", softRadialTexture);
            }
        }

        if (rubbleDarkMat == null)
        {
            if (concreteRubbleMaterial != null)
                rubbleDarkMat = new Material(concreteRubbleMaterial);
            else if (fallbackUrpLit != null)
                rubbleDarkMat = new Material(fallbackUrpLit);

            if (rubbleDarkMat != null)
            {
                Color ashDark = new Color(0.10f, 0.09f, 0.09f, 1f);
                rubbleDarkMat.SetColor("_BaseColor", ashDark);
                rubbleDarkMat.SetColor("_Color", ashDark);
                if (rubbleDarkMat.HasProperty("_Smoothness"))
                    rubbleDarkMat.SetFloat("_Smoothness", 0.08f);
            }
        }

        if (emberMat == null)
        {
            if (volumetricBlastMaterial != null)
                emberMat = new Material(volumetricBlastMaterial);
            else if (fallbackUrpUnlit != null)
                emberMat = new Material(fallbackUrpUnlit);
            else if (fallbackUrpLit != null)
                emberMat = new Material(fallbackUrpLit);

            if (emberMat != null)
            {
                Color emberColor = new Color(2.4f, 0.16f, 0.05f, 1f);
                emberMat.SetColor("_BaseColor", emberColor);
                emberMat.SetColor("_Color", emberColor);
            }
        }
    }

    private static Texture2D CreateSoftRadialTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float invHalf = 2f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = x * invHalf - 1f;
                float ny = y * invHalf - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float alpha = Mathf.Clamp01(1f - r);
                alpha = alpha * alpha * (3f - 2f * alpha);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        return tex;
    }

    private void EnsureAudioSource()
    {
        if (sfxAudioSource != null)
            return;

        sfxAudioSource = gameObject.AddComponent<AudioSource>();
        sfxAudioSource.playOnAwake = false;
        sfxAudioSource.loop = false;
        sfxAudioSource.spatialBlend = 0f;
        sfxAudioSource.priority = 64;
    }

    private void PlayExplosionSfx()
    {
        EnsureAudioSource();
        AudioClip clip = explosionSfxClip != null ? explosionSfxClip : GetOrCreateExplosionClip();
        if (clip != null && sfxAudioSource != null)
        {
            sfxAudioSource.pitch = Random.Range(0.92f, 1.04f);
            sfxAudioSource.PlayOneShot(clip, explosionSfxVolume);
        }
    }

    private AudioClip GetOrCreateExplosionClip()
    {
        if (synthesizedExplosionClip != null)
            return synthesizedExplosionClip;

        const int sampleRate = 22050;
        const float duration = 2.4f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        System.Random rng = new System.Random(1337);
        float lp = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            float env = Mathf.Exp(-t * 2.15f);
            float attack = Mathf.Clamp01(t / 0.025f);

            float freq = Mathf.Lerp(92f, 26f, Mathf.Clamp01(t / 0.85f));
            float boom = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.72f;

            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = Mathf.Lerp(lp, white, 0.10f);
            float crackle = t < 0.35f ? white * 0.25f * Mathf.Exp(-t * 8f) : 0f;

            samples[i] = Mathf.Clamp((boom + lp * 0.85f + crackle) * env * attack, -0.95f, 0.95f);
        }

        synthesizedExplosionClip = AudioClip.Create("SynthesizedExplosionBoom", sampleCount, 1, sampleRate, false);
        synthesizedExplosionClip.SetData(samples, 0);
        return synthesizedExplosionClip;
    }

    private Light FindSceneSunLight()
    {
        SurvivalCycleManager cycle = FindAnyObjectByType<SurvivalCycleManager>();
        if (cycle != null && cycle.sun != null)
            return cycle.sun;

        foreach (Light l in FindObjectsByType<Light>())
        {
            if (l != null && l.type == LightType.Directional)
                return l;
        }

        return null;
    }

    private void FinishCinematicTransition()
    {
        Time.timeScale = 1f;

        if (!string.IsNullOrEmpty(creditSceneName) && Application.CanStreamedLevelBeLoaded(creditSceneName))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(creditSceneName);
            return;
        }

        Debug.Log($"[EvacuationEndingManager] Cinematic evakuasi selesai. Scene '{creditSceneName}' belum ditambahkan ke Build Settings, menampilkan panel ringkasan akhir.");

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (endingPanel != null)
        {
            Transform overlayParent = endingPanel.transform.parent;
            if (overlayParent != null && !overlayParent.gameObject.activeSelf)
                overlayParent.gameObject.SetActive(true);

            endingPanel.SetActive(true);
            StartCoroutine(FadeInEnding());
        }

        ShowFinalSummary();
    }

    public void NextSlide()
    {
        if (!isEndingActive)
            return;

        currentSlideIndex++;

        if (currentSlideIndex >= narrativeTitles.Length)
            ShowFinalSummary();
        else
            ShowCurrentSlide();
    }

    public void SkipCutscene()
    {
        if (!isEndingActive)
            return;

        currentSlideIndex = narrativeTitles.Length - 1;
        ShowFinalSummary();
    }

    private void ShowCurrentSlide()
    {
        if (narrativeTitleText != null && currentSlideIndex < narrativeTitles.Length)
            narrativeTitleText.text = narrativeTitles[currentSlideIndex];

        if (narrativeBodyText != null && currentSlideIndex < narrativeBodies.Length)
            narrativeBodyText.text = narrativeBodies[currentSlideIndex];

        bool isLastSlide = currentSlideIndex >= narrativeTitles.Length - 1;
        if (isLastSlide)
            ShowFinalSummary();
    }

    private void ShowFinalSummary()
    {
        if (narrativeTitleText != null && narrativeTitles.Length > 0)
            narrativeTitleText.text = narrativeTitles[narrativeTitles.Length - 1];

        if (narrativeBodyText != null && narrativeBodies.Length > 0)
            narrativeBodyText.text = narrativeBodies[narrativeBodies.Length - 1];

        if (nextSlideButton != null)
            nextSlideButton.SetActive(false);

        if (finalActionsContainer != null)
            finalActionsContainer.SetActive(true);

        if (summaryStatsText != null)
        {
            string healthInfo = survivalStats != null
                ? $"Sisa Health: {Mathf.CeilToInt(survivalStats.CurrentHealth)}/{Mathf.CeilToInt(survivalStats.maxHealth)}"
                : "Status: Selamat";

            summaryStatsText.text =
                $"Total Hari Bertahan: {totalDaysSurvived} Hari\n" +
                $"Stage Diselesaikan: {buildingsCleared}/3 (Gedung E, Gedung F, Gedung G)\n" +
                $"Total Zombie Dikalahkan: {totalZombiesEliminated}\n" +
                healthInfo;
        }
    }

    private IEnumerator FadeInEnding()
    {
        if (endingCanvasGroup == null)
            yield break;

        endingCanvasGroup.alpha = 0f;
        float elapsed = 0f;
        const float duration = 0.8f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            endingCanvasGroup.alpha = Mathf.Clamp01(elapsed / duration);
            yield return null;
        }

        endingCanvasGroup.alpha = 1f;
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void BackToMainMenu()
    {
        Time.timeScale = 1f;
        if (!string.IsNullOrEmpty(mainMenuSceneName))
            SceneManager.LoadScene(mainMenuSceneName);
        else
            SceneManager.LoadScene(0);
    }
}
