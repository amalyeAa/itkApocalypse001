using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class EndingPreviewTool
{
    private const string MainMapScenePath = "Assets/Scenes/MainMap.unity";
    private const string CreditScenePath = "Assets/Scenes/CreditScene.unity";
    private const string MainMapSceneName = "MainMap";
    private const string CreditSceneName = "CreditScene";

    private const string KeyPendingMode = "ITK_EndingPreview_PendingMode";
    private const string KeyReturnScene = "ITK_EndingPreview_ReturnScene";
    private const string KeyPrevStartScene = "ITK_EndingPreview_PrevStartScene";

    private const string ModeFull = "FullEnding";
    private const string ModeEvacuation = "EvacuationOnly";
    private const string ModeExplosions = "ExplosionsOnly";
    private const string ModeCredits = "CreditsOnly";

    static EndingPreviewTool()
    {
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [MenuItem("ITK Apocalypse/Testing Tools/Play Ending Preview", false, 10)]
    public static void PlayEndingPreview()
    {
        LaunchEndingPreview(ModeFull);
    }

    [MenuItem("ITK Apocalypse/Testing Tools/Preview Full Ending", false, 11)]
    public static void PreviewFullEnding()
    {
        LaunchEndingPreview(ModeFull);
    }

    [MenuItem("ITK Apocalypse/Testing Tools/Preview Evacuation Animation", false, 20)]
    public static void PreviewEvacuationAnimation()
    {
        LaunchEndingPreview(ModeEvacuation);
    }

    [MenuItem("ITK Apocalypse/Testing Tools/Preview Explosion Sequence", false, 21)]
    public static void PreviewExplosionSequence()
    {
        LaunchEndingPreview(ModeExplosions);
    }

    [MenuItem("ITK Apocalypse/Testing Tools/Preview Credits", false, 22)]
    public static void PreviewCredits()
    {
        LaunchCreditsPreview();
    }

    [MenuItem("ITK Apocalypse/Testing Tools/Stop Preview & Restore Scene", false, 40)]
    public static void StopPreviewAndRestoreScene()
    {
        SessionState.EraseString(KeyPendingMode);
        if (EditorApplication.isPlaying)
        {
            EditorApplication.isPlaying = false;
        }
    }

    [MenuItem("ITK Apocalypse/Testing Tools/Stop Preview & Restore Scene", true)]
    private static bool ValidateStopPreviewAndRestoreScene()
    {
        return EditorApplication.isPlaying;
    }

    private static void LaunchEndingPreview(string modeTag)
    {
        if (EditorApplication.isPlaying)
        {
            EvacuationEndingManager existing = UnityEngine.Object.FindAnyObjectByType<EvacuationEndingManager>();
            if (existing != null)
            {
                if (existing.IsEndingActive)
                {
                    Debug.LogWarning("[EndingPreviewTool] Ending preview sudah aktif berjalan. Tunggu selesai atau gunakan 'Stop Preview & Restore Scene'.");
                    return;
                }

                TriggerOnManager(existing, modeTag);
                return;
            }

            // Sedang Play Mode di scene lain (mis. MainMenuu atau CreditScene): pindah ke MainMap dan jalankan preview otomatis
            Time.timeScale = 1f;
            SessionState.SetString(KeyPendingMode, modeTag);
            SceneManager.LoadScene(MainMapSceneName);
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        string activePath = SceneManager.GetActiveScene().path;
        if (!string.IsNullOrEmpty(activePath) && activePath != MainMapScenePath)
            SessionState.SetString(KeyReturnScene, activePath);
        else
            SessionState.EraseString(KeyReturnScene);

        if (activePath != MainMapScenePath)
        {
            if (!EditorSceneManager.OpenScene(MainMapScenePath, OpenSceneMode.Single).IsValid())
            {
                Debug.LogError($"[EndingPreviewTool] Gagal membuka scene '{MainMapScenePath}'.");
                return;
            }
        }

        OverridePlayModeStartScene(MainMapScenePath);
        SessionState.SetString(KeyPendingMode, modeTag);
        EditorApplication.isPlaying = true;
    }

    private static void LaunchCreditsPreview()
    {
        if (EditorApplication.isPlaying)
        {
            SessionState.EraseString(KeyPendingMode);
            Time.timeScale = 1f;
            SceneManager.LoadScene(CreditSceneName);
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        string activePath = SceneManager.GetActiveScene().path;
        if (!string.IsNullOrEmpty(activePath) && activePath != CreditScenePath)
            SessionState.SetString(KeyReturnScene, activePath);
        else
            SessionState.EraseString(KeyReturnScene);

        if (activePath != CreditScenePath)
        {
            if (!EditorSceneManager.OpenScene(CreditScenePath, OpenSceneMode.Single).IsValid())
            {
                Debug.LogError($"[EndingPreviewTool] Gagal membuka scene '{CreditScenePath}'.");
                return;
            }
        }

        OverridePlayModeStartScene(CreditScenePath);
        SessionState.SetString(KeyPendingMode, ModeCredits);
        EditorApplication.isPlaying = true;
    }

    private static void OverridePlayModeStartScene(string targetScenePath)
    {
        string prevPath = EditorSceneManager.playModeStartScene != null
            ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)
            : string.Empty;
        SessionState.SetString(KeyPrevStartScene, prevPath ?? string.Empty);

        SceneAsset targetAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(targetScenePath);
        EditorSceneManager.playModeStartScene = targetAsset;
    }

    private static void RestorePlayModeStartScene()
    {
        if (!SessionState.GetString(KeyPrevStartScene, "\0").Equals("\0", StringComparison.Ordinal))
        {
            string prevPath = SessionState.GetString(KeyPrevStartScene, string.Empty);
            SessionState.EraseString(KeyPrevStartScene);
            EditorSceneManager.playModeStartScene = !string.IsNullOrEmpty(prevPath)
                ? AssetDatabase.LoadAssetAtPath<SceneAsset>(prevPath)
                : null;
        }
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            string pending = SessionState.GetString(KeyPendingMode, string.Empty);
            if (string.IsNullOrEmpty(pending))
                return;

            if (string.Equals(pending, ModeCredits, StringComparison.Ordinal))
            {
                SessionState.EraseString(KeyPendingMode);
                if (SceneManager.GetActiveScene().name != CreditSceneName)
                {
                    Time.timeScale = 1f;
                    SceneManager.LoadScene(CreditSceneName);
                }
                return;
            }

            if (SceneManager.GetActiveScene().name != MainMapSceneName)
            {
                // Keep KeyPendingMode so OnSceneLoaded picks it up once MainMap finishes loading
                Time.timeScale = 1f;
                SceneManager.LoadScene(MainMapSceneName);
                return;
            }

            SessionState.EraseString(KeyPendingMode);
            EditorApplication.delayCall += () => StartPendingPreviewAfterLoad(pending);
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.EraseString(KeyPendingMode);
            RestorePlayModeStartScene();

            string returnScene = SessionState.GetString(KeyReturnScene, string.Empty);
            SessionState.EraseString(KeyReturnScene);

            if (!string.IsNullOrEmpty(returnScene) && System.IO.File.Exists(returnScene))
            {
                EditorApplication.delayCall += () =>
                {
                    if (!EditorApplication.isPlaying && SceneManager.GetActiveScene().path != returnScene)
                    {
                        EditorSceneManager.OpenScene(returnScene, OpenSceneMode.Single);
                    }
                };
            }
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode loadMode)
    {
        if (!EditorApplication.isPlaying || scene.name != MainMapSceneName)
            return;

        string pending = SessionState.GetString(KeyPendingMode, string.Empty);
        if (string.IsNullOrEmpty(pending) || string.Equals(pending, ModeCredits, StringComparison.Ordinal))
            return;

        SessionState.EraseString(KeyPendingMode);
        EditorApplication.delayCall += () => StartPendingPreviewAfterLoad(pending);
    }

    private static void StartPendingPreviewAfterLoad(string modeTag)
    {
        if (!EditorApplication.isPlaying)
            return;

        EvacuationEndingManager manager = UnityEngine.Object.FindAnyObjectByType<EvacuationEndingManager>();
        if (manager == null)
        {
            Debug.LogWarning("[EndingPreviewTool] EvacuationEndingManager tidak ditemukan di scene aktif.");
            return;
        }

        TriggerOnManager(manager, modeTag);
    }

    private static void TriggerOnManager(EvacuationEndingManager manager, string modeTag)
    {
        if (manager == null)
            return;

        EvacuationEndingManager.EditorPreviewMode mode = EvacuationEndingManager.EditorPreviewMode.FullEnding;
        if (string.Equals(modeTag, ModeEvacuation, StringComparison.Ordinal))
            mode = EvacuationEndingManager.EditorPreviewMode.EvacuationOnly;
        else if (string.Equals(modeTag, ModeExplosions, StringComparison.Ordinal))
            mode = EvacuationEndingManager.EditorPreviewMode.ExplosionsOnly;

        manager.TriggerEditorPreview(mode);
    }
}
