
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuManager : MonoBehaviour
{
    private const string PrefBgmVolumeKey = "ITK_BGM_Volume";
    private const string PrefBgmMutedKey = "ITK_BGM_Muted";

    [Header("Scene Settings")]
    public string gameSceneName = "MainMap";

    [Header("Main Menu BGM")]
    public AudioClip menuBgmClip;
    [Range(0f, 1f)] public float menuBgmVolume = 0.32f;

    private AudioSource menuBgmSource;

    void Start()
    {
        SetupMenuBgm();
    }

    public void PlayGame()
    {
        if (menuBgmSource != null && menuBgmSource.isPlaying)
        {
            menuBgmSource.Stop();
        }

        Time.timeScale = 1f;

        SceneManager.LoadScene(gameSceneName);
    }

    public void QuitGame()
    {
        Application.Quit();

        Debug.Log("Game Closed");
    }

    private void SetupMenuBgm()
    {
        if (menuBgmClip == null)
            return;

        bool readyToPlay = menuBgmClip.loadType == AudioClipLoadType.Streaming;
        if (!readyToPlay)
        {
            if (menuBgmClip.loadState == AudioDataLoadState.Unloaded)
            {
                menuBgmClip.LoadAudioData();
            }

            readyToPlay = menuBgmClip.loadState == AudioDataLoadState.Loaded;
        }

        menuBgmSource = GetComponent<AudioSource>();
        if (menuBgmSource == null)
        {
            menuBgmSource = gameObject.AddComponent<AudioSource>();
        }

        menuBgmSource.clip = menuBgmClip;
        menuBgmSource.loop = true;
        menuBgmSource.playOnAwake = false;
        menuBgmSource.spatialBlend = 0f;
        menuBgmSource.priority = 200;

        float targetVolume = PlayerPrefs.HasKey(PrefBgmVolumeKey)
            ? Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgmVolumeKey, menuBgmVolume))
            : menuBgmVolume;
        bool isMuted = PlayerPrefs.GetInt(PrefBgmMutedKey, 0) == 1;

        menuBgmSource.volume = isMuted ? 0f : targetVolume;

        if (!isMuted && readyToPlay && !menuBgmSource.isPlaying)
        {
            menuBgmSource.Play();
        }
    }
}
