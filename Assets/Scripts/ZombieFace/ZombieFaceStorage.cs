using System;
using System.IO;
using UnityEngine;

public static class ZombieFaceStorage
{
    private const string PrefActiveKey = "ITK_CustomZombieFaceActive";
    private const string FolderName = "ITKApocalypse_Temp";
    private const string FileName = "active_zombie_face.png";

    private static Texture2D cachedFaceTexture;
    private static bool hasAttemptedLoad = false;

    public static string ActiveFaceFilePath =>
        Path.Combine(Application.persistentDataPath, FolderName, FileName);

    public static bool HasActiveFace()
    {
        return PlayerPrefs.GetInt(PrefActiveKey, 0) == 1 && File.Exists(ActiveFaceFilePath);
    }

    public static bool SaveActiveFace(byte[] pngBytes)
    {
        if (pngBytes == null || pngBytes.Length < 16)
            return false;

        try
        {
            string dir = Path.GetDirectoryName(ActiveFaceFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllBytes(ActiveFaceFilePath, pngBytes);
            PlayerPrefs.SetInt(PrefActiveKey, 1);
            PlayerPrefs.Save();

            InvalidateCache();
            return LoadActiveFaceTexture() != null;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ZombieFaceStorage] Gagal menyimpan Zombie Face sementara: {ex.Message}");
            return false;
        }
    }

    public static Texture2D LoadActiveFaceTexture()
    {
        if (hasAttemptedLoad && cachedFaceTexture != null)
            return cachedFaceTexture;

        hasAttemptedLoad = true;
        if (!HasActiveFace())
            return null;

        try
        {
            byte[] bytes = File.ReadAllBytes(ActiveFaceFilePath);
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes, markNonReadable: true))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }

            tex.name = "ActiveCustomZombieFace";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            cachedFaceTexture = tex;
            return cachedFaceTexture;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ZombieFaceStorage] Gagal memuat Zombie Face: {ex.Message}");
            return null;
        }
    }

    public static void ClearActiveFace()
    {
        PlayerPrefs.SetInt(PrefActiveKey, 0);
        PlayerPrefs.Save();

        try
        {
            if (File.Exists(ActiveFaceFilePath))
            {
                File.Delete(ActiveFaceFilePath);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ZombieFaceStorage] Gagal menghapus file Zombie Face sementara: {ex.Message}");
        }

        InvalidateCache();
    }

    private static void InvalidateCache()
    {
        if (cachedFaceTexture != null)
        {
            UnityEngine.Object.Destroy(cachedFaceTexture);
            cachedFaceTexture = null;
        }

        hasAttemptedLoad = false;
    }
}
