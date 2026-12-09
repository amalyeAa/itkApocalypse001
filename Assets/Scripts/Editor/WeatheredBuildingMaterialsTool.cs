using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Membuat tekstur prosedural (dinding beton tua retak + noda karat, besi berkarat,
/// kaca retak/pecah) lalu memasangkannya ke material gedung di scene aktif.
/// Semua tekstur dibuat dari kode, jadi tidak perlu aset/material dari luar.
/// </summary>
public static class WeatheredBuildingMaterialsTool
{
    private const string RootFolder = "Assets/Materials/Weathered";
    private const string TexFolder = RootFolder + "/Textures";
    private const string TriplanarShaderName = "ITK/WeatheredTriplanarLit";
    private const string LitShaderName = "Universal Render Pipeline/Lit";
    private const string Prefix = "WX__";
    private const string VariantSeparator = "__V";
    private const int TexSize = 1024;
    private const int GlassVariantCount = 3;

    // Nama material asli -> kategori. Ubah daftar ini kalau ada material lain yang ingin ikut diganti.
    private static readonly string[] ConcreteKeys =
    {
        "Wall", "Wall_1", "SayapGedung", "Pillar", "AtapGedung",
        "M_Building_Concrete", "M_Building_Dark"
    };

    private static readonly string[] MetalKeys =
    {
        "BesiPegangan", "metal4", "M_Railing", "BingkaiJendelaPintu"
    };

    private static readonly string[] GlassKeys =
    {
        "_Translucent_Glass_Gray_", "Jendela", "M_Glass"
    };

    private static readonly string[] OriginalSearchFolders =
    {
        "Assets/Models/Buildings", "Assets/Materials/gedung"
    };

    private enum Category { None, Concrete, Metal, Glass }

    // ------------------------------------------------------------------ MENU

    [MenuItem("Tools/ITK Apocalypse/Building Look/Apply Weathered Walls, Rust & Cracked Glass")]
    public static void ApplyWeatheredLook()
    {
        EnsureFolders();

        if (!TexturesExist())
        {
            GenerateAllTextures(1337);
        }

        int changedSlots = ApplyToScene(out int rendererCount, out bool usedTriplanar);

        string shaderNote = usedTriplanar
            ? "Dinding & besi memakai shader triplanar (tekstur mengikuti posisi dunia, tidak melar)."
            : "PERHATIAN: Shader triplanar gagal dikompilasi, jadi dipakai URP/Lit biasa (tekstur mengikuti UV model, mungkin terlihat melar).";

        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Weathered Building",
            $"Selesai! {changedSlots} slot material pada {rendererCount} renderer diganti.\n\n" +
            "- Dinding/Pilar/Sayap/Atap: beton tua retak, noda air & karat menetes\n" +
            "- Besi/Railing/Bingkai: cat mengelupas & berkarat\n" +
            $"- Kaca: {GlassVariantCount} variasi retak, spiderweb, dan pecah berlubang\n\n" +
            shaderNote + "\n\nTekan Ctrl + S untuk menyimpan scene.",
            "OK"
        );
    }

    [MenuItem("Tools/ITK Apocalypse/Building Look/Regenerate Textures (New Random Pattern)")]
    public static void RegenerateTextures()
    {
        EnsureFolders();
        GenerateAllTextures(Random.Range(1, 999999));
        ApplyToScene(out _, out _);
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Weathered Building",
            "Tekstur dibuat ulang dengan pola retakan/karat baru dan sudah diterapkan.\nTekan Ctrl + S untuk menyimpan scene.",
            "OK"
        );
    }

    [MenuItem("Tools/ITK Apocalypse/Building Look/Revert To Original Materials")]
    public static void RevertToOriginal()
    {
        Renderer[] renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include);
        Dictionary<string, Material> originalCache = new Dictionary<string, Material>();
        int reverted = 0;

        foreach (Renderer renderer in renderers)
        {
            Material[] mats = renderer.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !mats[i].name.StartsWith(Prefix))
                    continue;

                string key = mats[i].name.Substring(Prefix.Length);
                int variantIndex = key.IndexOf(VariantSeparator, System.StringComparison.Ordinal);
                if (variantIndex >= 0)
                    key = key.Substring(0, variantIndex);

                if (!originalCache.TryGetValue(key, out Material original))
                {
                    original = FindOriginalMaterial(key);
                    originalCache[key] = original;
                }

                if (original != null)
                {
                    mats[i] = original;
                    changed = true;
                    reverted++;
                }
            }

            if (changed)
            {
                Undo.RecordObject(renderer, "Revert Weathered Materials");
                renderer.sharedMaterials = mats;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog(
            "ITK Apocalypse - Weathered Building",
            $"{reverted} slot material dikembalikan ke material asli.\nTekan Ctrl + S untuk menyimpan scene.",
            "OK"
        );
    }

    // ------------------------------------------------------------- APPLY

    private static int ApplyToScene(out int rendererCount, out bool usedTriplanar)
    {
        Shader triplanar = Shader.Find(TriplanarShaderName);
        usedTriplanar = triplanar != null && !ShaderUtil.ShaderHasError(triplanar);
        Shader lit = Shader.Find(LitShaderName);

        Texture2D concreteAlbedo = LoadTex("T_Concrete_Weathered_Albedo");
        Texture2D concreteNormal = LoadTex("T_Concrete_Weathered_Normal");
        Texture2D metalAlbedo = LoadTex("T_Metal_Rusty_Albedo");
        Texture2D metalNormal = LoadTex("T_Metal_Rusty_Normal");
        Texture2D[] glassTex = new Texture2D[GlassVariantCount];
        for (int v = 0; v < GlassVariantCount; v++)
            glassTex[v] = LoadTex("T_Glass_Cracked_V" + v);

        Dictionary<string, Material> cache = new Dictionary<string, Material>();
        Renderer[] renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include);

        int changedSlots = 0;
        rendererCount = 0;

        foreach (Renderer renderer in renderers)
        {
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
                continue;

            Material[] mats = renderer.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < mats.Length; i++)
            {
                Material original = mats[i];
                if (original == null)
                    continue;

                string originalName = original.name;
                Category category = GetCategory(originalName);
                if (category == Category.None)
                    continue;

                string matName;
                if (category == Category.Glass)
                {
                    int variant = GetStableVariant(renderer, GlassVariantCount);
                    matName = Prefix + originalName + VariantSeparator + variant;
                }
                else
                {
                    matName = Prefix + originalName;
                }

                if (!cache.TryGetValue(matName, out Material weathered))
                {
                    weathered = GetOrCreateMaterial(matName, usedTriplanar ? triplanar : lit);

                    switch (category)
                    {
                        case Category.Concrete:
                            Color tint = Color.Lerp(GetOriginalColor(original), Color.white, 0.1f);
                            tint.a = 1f;
                            SetupOpaque(weathered, usedTriplanar, triplanar, lit,
                                concreteAlbedo, concreteNormal, tint,
                                tileSize: 3f, smoothness: 0.12f, metallic: 0f, bumpScale: 1.1f, variation: 0.35f);
                            break;

                        case Category.Metal:
                            SetupOpaque(weathered, usedTriplanar, triplanar, lit,
                                metalAlbedo, metalNormal, Color.white,
                                tileSize: 1.2f, smoothness: 0.3f, metallic: 0.35f, bumpScale: 1f, variation: 0.25f);
                            break;

                        case Category.Glass:
                            int variantIndex = int.Parse(matName.Substring(matName.LastIndexOf(VariantSeparator, System.StringComparison.Ordinal) + VariantSeparator.Length));
                            SetupCrackedGlass(weathered, lit, glassTex[variantIndex]);
                            break;
                    }

                    EditorUtility.SetDirty(weathered);
                    cache[matName] = weathered;
                }

                if (mats[i] != weathered)
                {
                    mats[i] = weathered;
                    changed = true;
                    changedSlots++;
                }
            }

            if (changed)
            {
                Undo.RecordObject(renderer, "Apply Weathered Materials");
                renderer.sharedMaterials = mats;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                rendererCount++;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        return changedSlots;
    }

    private static Category GetCategory(string materialName)
    {
        if (materialName.StartsWith(Prefix))
            return Category.None;

        foreach (string key in ConcreteKeys)
            if (materialName == key) return Category.Concrete;
        foreach (string key in MetalKeys)
            if (materialName == key) return Category.Metal;
        foreach (string key in GlassKeys)
            if (materialName == key) return Category.Glass;

        return Category.None;
    }

    private static int GetStableVariant(Renderer renderer, int count)
    {
        Vector3 c = renderer.bounds.center;
        int h = Mathf.RoundToInt(c.x * 7.31f) * 73856093 ^ Mathf.RoundToInt(c.y * 3.17f) * 19349663 ^ Mathf.RoundToInt(c.z * 5.53f) * 83492791;
        return Mathf.Abs(h) % count;
    }

    private static Color GetOriginalColor(Material original)
    {
        if (original.HasProperty("_BaseColor"))
            return original.GetColor("_BaseColor");
        if (original.HasProperty("_Color"))
            return original.GetColor("_Color");
        return Color.white;
    }

    private static Material GetOrCreateMaterial(string matName, Shader shader)
    {
        string path = RootFolder + "/" + matName + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader) { name = matName };
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (shader != null && mat.shader != shader)
        {
            mat.shader = shader;
        }
        return mat;
    }

    private static void SetupOpaque(
        Material mat, bool useTriplanar, Shader triplanar, Shader lit,
        Texture2D albedo, Texture2D normal, Color tint,
        float tileSize, float smoothness, float metallic, float bumpScale, float variation)
    {
        if (useTriplanar)
        {
            mat.shader = triplanar;
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTexture("_BumpMap", normal);
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_TileSize", tileSize);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetFloat("_BlendSharpness", 6f);
            mat.SetFloat("_VariationStrength", variation);
            mat.renderQueue = (int)RenderQueue.Geometry;
        }
        else
        {
            mat.shader = lit;
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTextureScale("_BaseMap", new Vector2(2f, 2f));
            mat.SetColor("_BaseColor", tint);
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
        }
    }

    private static void SetupCrackedGlass(Material mat, Shader lit, Texture2D glassTexture)
    {
        mat.shader = lit;
        mat.SetTexture("_BaseMap", glassTexture);
        mat.SetTextureScale("_BaseMap", Vector2.one);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.85f);
        mat.SetFloat("_Metallic", 0f);

        // Transparan (alpha blend) dua sisi agar lubang pecahan benar-benar tembus pandang.
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_AlphaClip", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.SetShaderPassEnabled("DepthOnly", false);
        mat.SetShaderPassEnabled("ShadowCaster", false);
    }

    private static Material FindOriginalMaterial(string key)
    {
        string[] guids = AssetDatabase.FindAssets(key + " t:Material", OriginalSearchFolders);
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null && m.name == key)
                return m;
        }

        // Fallback: material bawaan di dalam FBX gedung
        Object[] fbxAssets = AssetDatabase.LoadAllAssetsAtPath("Assets/Models/Buildings/gedung.fbx");
        foreach (Object asset in fbxAssets)
        {
            if (asset is Material m && m.name == key)
                return m;
        }

        return null;
    }

    // ---------------------------------------------------------- TEXTURES

    private static bool TexturesExist()
    {
        if (LoadTex("T_Concrete_Weathered_Albedo") == null) return false;
        if (LoadTex("T_Concrete_Weathered_Normal") == null) return false;
        if (LoadTex("T_Metal_Rusty_Albedo") == null) return false;
        if (LoadTex("T_Metal_Rusty_Normal") == null) return false;
        for (int v = 0; v < GlassVariantCount; v++)
            if (LoadTex("T_Glass_Cracked_V" + v) == null) return false;
        return true;
    }

    private static Texture2D LoadTex(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Texture2D>(TexFolder + "/" + name + ".png");
    }

    private static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(RootFolder))
            AssetDatabase.CreateFolder("Assets/Materials", "Weathered");
        if (!AssetDatabase.IsValidFolder(TexFolder))
            AssetDatabase.CreateFolder(RootFolder, "Textures");
    }

    private static void GenerateAllTextures(int seed)
    {
        try
        {
            EditorUtility.DisplayProgressBar("ITK Weathered Building", "Membuat tekstur beton tua...", 0.1f);
            GenerateConcrete(seed, out Color[] concreteAlbedo, out float[] concreteHeight);
            SaveTexture("T_Concrete_Weathered_Albedo", concreteAlbedo, false, true, false);
            SaveTexture("T_Concrete_Weathered_Normal", HeightToNormal(concreteHeight, 3.5f, true), true, true, false);

            EditorUtility.DisplayProgressBar("ITK Weathered Building", "Membuat tekstur besi berkarat...", 0.45f);
            GenerateRustyMetal(seed + 17, out Color[] metalAlbedo, out float[] metalHeight);
            SaveTexture("T_Metal_Rusty_Albedo", metalAlbedo, false, true, false);
            SaveTexture("T_Metal_Rusty_Normal", HeightToNormal(metalHeight, 2.5f, true), true, true, false);

            for (int v = 0; v < GlassVariantCount; v++)
            {
                EditorUtility.DisplayProgressBar("ITK Weathered Building", $"Membuat kaca retak variasi {v + 1}...", 0.6f + v * 0.12f);
                Color[] glass = GenerateCrackedGlass(seed + 101 * (v + 1), v);
                SaveTexture("T_Glass_Cracked_V" + v, glass, false, false, true);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    private static void SaveTexture(string name, Color[] pixels, bool isNormal, bool tileable, bool hasAlpha)
    {
        Texture2D tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false, true);
        tex.SetPixels(pixels);
        tex.Apply();
        byte[] png = tex.EncodeToPNG();
        Object.DestroyImmediate(tex);

        string assetPath = TexFolder + "/" + name + ".png";
        string fullPath = Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
        File.WriteAllBytes(fullPath, png);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !isNormal;
            importer.alphaSource = hasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = hasAlpha;
            importer.wrapMode = tileable ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = TexSize;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }

    // ---------------------------------------------------- CONCRETE (beton tua)

    private static void GenerateConcrete(int seed, out Color[] albedo, out float[] height)
    {
        int s = TexSize;
        albedo = new Color[s * s];
        height = new float[s * s];
        float[] crack = new float[s * s];
        float[] rust = new float[s * s];
        System.Random rng = new System.Random(seed);

        // Retakan bercabang (tileable / wrap)
        int crackCount = 16;
        for (int c = 0; c < crackCount; c++)
        {
            float x = (float)rng.NextDouble() * s;
            float y = (float)rng.NextDouble() * s;
            float angle = (float)(rng.NextDouble() * Mathf.PI * 2f);
            int steps = rng.Next(90, 260);
            DrawCrackWalk(crack, s, x, y, angle, steps, 2.2f, 1.6f, 0.9f, rng, true, 2);
        }

        // Noda karat dengan tetesan ke bawah (tileable)
        int rustSources = 6;
        for (int r = 0; r < rustSources; r++)
        {
            float cx = (float)rng.NextDouble() * s;
            float cy = (float)rng.NextDouble() * s;
            float radius = 10f + (float)rng.NextDouble() * 22f;
            StampBlob(rust, s, cx, cy, radius, 0.9f, true);

            int drips = rng.Next(3, 7);
            for (int d = 0; d < drips; d++)
            {
                float dx = cx + ((float)rng.NextDouble() - 0.5f) * radius * 1.6f;
                float length = 90f + (float)rng.NextDouble() * 260f;
                float width = 1.5f + (float)rng.NextDouble() * 3f;
                DrawDrip(rust, s, dx, cy, length, width, 0.8f, rng, true);
            }
        }

        Color baseConcrete = new Color(0.74f, 0.72f, 0.68f);
        Color dirtColor = new Color(0.36f, 0.37f, 0.31f);
        Color spallColor = new Color(0.50f, 0.47f, 0.43f);
        Color rustDark = new Color(0.30f, 0.15f, 0.06f);
        Color rustLight = new Color(0.58f, 0.31f, 0.12f);

        for (int y = 0; y < s; y++)
        {
            float v = (float)y / s;
            for (int x = 0; x < s; x++)
            {
                float u = (float)x / s;
                int idx = y * s + x;

                float mottling = Fbm(u, v, 8, 8, 5, seed);
                float fine = Fbm(u, v, 64, 64, 2, seed + 3);
                float streak = Fbm(u, v, 48, 3, 3, seed + 5);          // garis noda air vertikal
                float stain = Fbm(u, v, 3, 3, 3, seed + 7);             // noda lumut/kotoran besar
                float spall = Fbm(u, v, 5, 5, 4, seed + 13);            // plester mengelupas

                Color col = baseConcrete * (0.80f + 0.32f * mottling);
                col *= 1f - 0.30f * SmoothStep(0.45f, 0.85f, streak);
                col = Color.Lerp(col, dirtColor, 0.38f * SmoothStep(0.55f, 0.80f, stain));

                float spallMask = SmoothStep(0.63f, 0.69f, spall);
                col = Color.Lerp(col, spallColor * (0.8f + 0.4f * fine), spallMask);

                float rustMask = Mathf.Clamp01(rust[idx]);
                Color rustCol = Color.Lerp(rustDark, rustLight, fine);
                col = Color.Lerp(col, rustCol, rustMask * 0.75f);

                float crackMask = Mathf.Clamp01(crack[idx]);
                col *= 1f - 0.7f * crackMask;

                col.a = 1f;
                albedo[idx] = col;

                height[idx] = 0.5f + 0.14f * mottling + 0.08f * fine
                              - 0.30f * spallMask + 0.12f * spallMask * fine
                              - 0.55f * crackMask;
            }
        }
    }

    // ------------------------------------------------- METAL (besi berkarat)

    private static void GenerateRustyMetal(int seed, out Color[] albedo, out float[] height)
    {
        int s = TexSize;
        albedo = new Color[s * s];
        height = new float[s * s];
        float[] scratches = new float[s * s];
        System.Random rng = new System.Random(seed);

        for (int i = 0; i < 26; i++)
        {
            float x = (float)rng.NextDouble() * s;
            float y = (float)rng.NextDouble() * s;
            float angle = (float)(rng.NextDouble() * Mathf.PI * 2f);
            float len = 30f + (float)rng.NextDouble() * 140f;
            DrawLine(scratches, s, x, y, x + Mathf.Cos(angle) * len, y + Mathf.Sin(angle) * len, 0.8f, 0.7f, true);
        }

        Color paint = new Color(0.30f, 0.35f, 0.33f);
        Color rustOrange = new Color(0.56f, 0.27f, 0.09f);
        Color rustDark = new Color(0.24f, 0.11f, 0.05f);

        for (int y = 0; y < s; y++)
        {
            float v = (float)y / s;
            for (int x = 0; x < s; x++)
            {
                float u = (float)x / s;
                int idx = y * s + x;

                float paintVar = Fbm(u, v, 6, 6, 3, seed);
                float rustNoise = Fbm(u, v, 6, 6, 5, seed + 9);
                float pits = Fbm(u, v, 96, 96, 2, seed + 21);
                float drip = Fbm(u, v, 32, 3, 3, seed + 33);

                float rustMask = SmoothStep(0.44f, 0.60f, rustNoise + 0.18f * SmoothStep(0.5f, 0.9f, drip));
                Color rustCol = Color.Lerp(rustDark, rustOrange, pits);
                Color col = paint * (0.85f + 0.3f * paintVar);
                col = Color.Lerp(col, rustCol, rustMask);

                float scratch = Mathf.Clamp01(scratches[idx]) * (1f - rustMask);
                col = Color.Lerp(col, new Color(0.62f, 0.62f, 0.60f), scratch * 0.6f);

                col.a = 1f;
                albedo[idx] = col;
                height[idx] = 0.6f - 0.18f * rustMask + 0.22f * rustMask * pits - 0.1f * scratch;
            }
        }
    }

    // ------------------------------------------------- GLASS (kaca retak)

    private static Color[] GenerateCrackedGlass(int seed, int variant)
    {
        int s = TexSize;
        Color[] result = new Color[s * s];
        float[] crack = new float[s * s];
        bool[] hole = new bool[s * s];
        float[] frost = new float[s * s];
        System.Random rng = new System.Random(seed);

        int impacts;
        bool withHole;
        int longCracks;

        switch (variant)
        {
            case 0: impacts = 2; withHole = true; longCracks = 3; break;      // pecah berlubang
            case 1: impacts = 1; withHole = false; longCracks = 2; break;     // spiderweb
            default: impacts = 1; withHole = false; longCracks = 5; break;    // retak ringan
        }

        for (int i = 0; i < impacts; i++)
        {
            float cx = s * (0.25f + 0.5f * (float)rng.NextDouble());
            float cy = s * (0.25f + 0.5f * (float)rng.NextDouble());
            bool heavy = (variant == 2) ? false : true;
            int radials = heavy ? rng.Next(13, 19) : rng.Next(7, 10);
            int rings = heavy ? rng.Next(3, 6) : 2;
            float maxLen = s * (heavy ? 0.55f : 0.28f);

            DrawSpiderweb(crack, frost, s, cx, cy, radials, rings, maxLen, rng);

            if (withHole && i == 0)
            {
                float holeRadius = s * (0.07f + 0.06f * (float)rng.NextDouble());
                CutJaggedHole(hole, crack, s, cx, cy, holeRadius, rng);
            }
        }

        for (int i = 0; i < longCracks; i++)
        {
            float x = (float)rng.NextDouble() * s;
            float y = (float)rng.NextDouble() * s;
            float angle = (float)(rng.NextDouble() * Mathf.PI * 2f);
            DrawCrackWalk(crack, s, x, y, angle, rng.Next(120, 320), 3f, 1.2f, 0.85f, rng, false, 1);
        }

        Color glassTint = new Color(0.60f, 0.68f, 0.70f);
        Color grimeColor = new Color(0.26f, 0.23f, 0.19f);
        Color crackColor = new Color(0.92f, 0.95f, 0.96f);

        for (int y = 0; y < s; y++)
        {
            float v = (float)y / s;
            for (int x = 0; x < s; x++)
            {
                float u = (float)x / s;
                int idx = y * s + x;

                if (hole[idx])
                {
                    result[idx] = new Color(0f, 0f, 0f, 0f);
                    continue;
                }

                float edgeDist = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                float edgeDirt = SmoothStep(0.14f, 0f, edgeDist) * 0.6f;
                float bottomDirt = SmoothStep(0.35f, 0f, v) * 0.35f;
                float grimeNoise = Fbm(u, v, 5, 5, 4, seed);
                float smudge = Fbm(u, v, 12, 3, 3, seed + 41);
                float grime = Mathf.Clamp01(grimeNoise * 0.55f + edgeDirt + bottomDirt + 0.25f * SmoothStep(0.55f, 0.85f, smudge));

                Color col = Color.Lerp(glassTint, grimeColor, grime * 0.65f);
                float alpha = 0.20f + grime * 0.38f;

                float f = Mathf.Clamp01(frost[idx]);
                alpha += f * 0.18f;
                col = Color.Lerp(col, crackColor, f * 0.25f);

                float c = Mathf.Clamp01(crack[idx]);
                col = Color.Lerp(col, crackColor, c);
                alpha = Mathf.Max(alpha, c * 0.9f);

                col.a = Mathf.Clamp01(alpha);
                result[idx] = col;
            }
        }

        return result;
    }

    private static void DrawSpiderweb(float[] crack, float[] frost, int s, float cx, float cy, int radials, int rings, float maxLen, System.Random rng)
    {
        List<List<Vector2>> radialLines = new List<List<Vector2>>();

        for (int k = 0; k < radials; k++)
        {
            float angle = (Mathf.PI * 2f * k / radials) + ((float)rng.NextDouble() - 0.5f) * 0.35f;
            float length = maxLen * (0.35f + 0.65f * (float)rng.NextDouble());
            List<Vector2> pts = new List<Vector2> { new Vector2(cx, cy) };
            Vector2 p = new Vector2(cx, cy);
            float travelled = 0f;

            while (travelled < length)
            {
                angle += ((float)rng.NextDouble() - 0.5f) * 0.25f;
                float step = 10f + (float)rng.NextDouble() * 8f;
                Vector2 next = p + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * step;
                float width = Mathf.Lerp(2.2f, 0.9f, travelled / length);
                DrawLine(crack, s, p.x, p.y, next.x, next.y, width, 1f, false);
                p = next;
                pts.Add(p);
                travelled += step;
            }

            radialLines.Add(pts);
        }

        // Cincin konsentris penghubung antar retakan radial
        for (int r = 1; r <= rings; r++)
        {
            float ringDist = maxLen * (0.08f + 0.17f * r) * (0.85f + 0.3f * (float)rng.NextDouble());

            for (int k = 0; k < radialLines.Count; k++)
            {
                List<Vector2> a = radialLines[k];
                List<Vector2> b = radialLines[(k + 1) % radialLines.Count];
                if (!TryPointAtDistance(a, ringDist, out Vector2 pa) || !TryPointAtDistance(b, ringDist, out Vector2 pb))
                    continue;
                if (rng.NextDouble() < 0.18)
                    continue;

                Vector2 center = new Vector2(cx, cy);
                Vector2 mid = (pa + pb) * 0.5f;
                Vector2 inward = (center - mid).normalized * ringDist * (0.04f + 0.08f * (float)rng.NextDouble());
                Vector2 midPoint = mid + inward;
                DrawLine(crack, s, pa.x, pa.y, midPoint.x, midPoint.y, 1.1f, 0.9f, false);
                DrawLine(crack, s, midPoint.x, midPoint.y, pb.x, pb.y, 1.1f, 0.9f, false);
            }
        }

        // Area "frosted" halus di sekitar titik benturan
        float frostRadius = maxLen * 0.22f;
        int minX = Mathf.Max(0, Mathf.FloorToInt(cx - frostRadius));
        int maxX = Mathf.Min(s - 1, Mathf.CeilToInt(cx + frostRadius));
        int minY = Mathf.Max(0, Mathf.FloorToInt(cy - frostRadius));
        int maxY = Mathf.Min(s - 1, Mathf.CeilToInt(cy + frostRadius));
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy)) / frostRadius;
                if (d < 1f)
                {
                    int idx = y * s + x;
                    frost[idx] = Mathf.Max(frost[idx], (1f - d) * (1f - d));
                }
            }
        }
    }

    private static bool TryPointAtDistance(List<Vector2> pts, float distance, out Vector2 point)
    {
        float acc = 0f;
        for (int i = 1; i < pts.Count; i++)
        {
            float seg = Vector2.Distance(pts[i - 1], pts[i]);
            if (acc + seg >= distance)
            {
                float t = (distance - acc) / Mathf.Max(seg, 0.0001f);
                point = Vector2.Lerp(pts[i - 1], pts[i], t);
                return true;
            }
            acc += seg;
        }
        point = Vector2.zero;
        return false;
    }

    private static void CutJaggedHole(bool[] hole, float[] crack, int s, float cx, float cy, float radius, System.Random rng)
    {
        const int samples = 48;
        float[] radii = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            radii[i] = radius * (0.45f + 0.75f * (float)rng.NextDouble());
        }

        int extent = Mathf.CeilToInt(radius * 1.3f) + 4;
        for (int y = Mathf.Max(0, (int)cy - extent); y <= Mathf.Min(s - 1, (int)cy + extent); y++)
        {
            for (int x = Mathf.Max(0, (int)cx - extent); x <= Mathf.Min(s - 1, (int)cx + extent); x++)
            {
                float dx = x - cx;
                float dy = y - cy;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float angle01 = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 1f) % 1f;
                float fi = angle01 * samples;
                int i0 = Mathf.FloorToInt(fi) % samples;
                int i1 = (i0 + 1) % samples;
                float edge = Mathf.Lerp(radii[i0], radii[i1], fi - Mathf.Floor(fi)); // linear = tepi tajam bergerigi

                int idx = y * s + x;
                if (dist < edge)
                {
                    hole[idx] = true;
                }
                else if (dist < edge + 3f)
                {
                    crack[idx] = 1f; // tepi pecahan berkilau
                }
            }
        }
    }

    // ---------------------------------------------------- DRAWING HELPERS

    private static void DrawCrackWalk(float[] mask, int s, float x, float y, float angle, int steps,
        float stepLen, float startWidth, float intensity, System.Random rng, bool wrap, int branchDepth)
    {
        for (int i = 0; i < steps; i++)
        {
            angle += ((float)rng.NextDouble() - 0.5f) * 0.7f;
            float nx = x + Mathf.Cos(angle) * stepLen;
            float ny = y + Mathf.Sin(angle) * stepLen;
            float width = Mathf.Lerp(startWidth, 0.6f, (float)i / steps);
            DrawLine(mask, s, x, y, nx, ny, width, intensity, wrap);
            x = nx;
            y = ny;

            if (!wrap && (x < 0 || y < 0 || x >= s || y >= s))
                return;

            if (branchDepth > 0 && rng.NextDouble() < 0.025)
            {
                float branchAngle = angle + (rng.NextDouble() < 0.5 ? -1f : 1f) * (0.5f + (float)rng.NextDouble() * 0.6f);
                DrawCrackWalk(mask, s, x, y, branchAngle, steps / 3, stepLen, width * 0.8f, intensity * 0.85f, rng, wrap, branchDepth - 1);
            }
        }
    }

    private static void DrawDrip(float[] mask, int s, float x, float yStart, float length, float width,
        float intensity, System.Random rng, bool wrap)
    {
        float y = yStart;
        float travelled = 0f;
        while (travelled < length)
        {
            float t = travelled / length;
            float fade = Mathf.Pow(1f - t, 1.5f);
            float wobble = ((float)rng.NextDouble() - 0.5f) * 0.6f;
            float nx = x + wobble;
            float ny = y - 2f; // tetesan turun (v mengecil = arah bawah di dunia)
            DrawLine(mask, s, x, y, nx, ny, width * Mathf.Lerp(1f, 0.5f, t), intensity * fade, wrap);
            x = nx;
            y = ny;
            travelled += 2f;
        }
    }

    private static void StampBlob(float[] mask, int s, float cx, float cy, float radius, float intensity, bool wrap)
    {
        int r = Mathf.CeilToInt(radius * 1.4f);
        for (int oy = -r; oy <= r; oy++)
        {
            for (int ox = -r; ox <= r; ox++)
            {
                float d = Mathf.Sqrt(ox * ox + oy * oy) / radius;
                float n = Fbm((cx + ox) / s, (cy + oy) / s, 16, 16, 3, 999);
                float value = Mathf.Clamp01(1.2f - d - (n - 0.5f) * 0.8f) * intensity;
                if (value <= 0f)
                    continue;
                Plot(mask, s, Mathf.RoundToInt(cx + ox), Mathf.RoundToInt(cy + oy), value, wrap);
            }
        }
    }

    private static void DrawLine(float[] mask, int s, float x0, float y0, float x1, float y1,
        float width, float intensity, bool wrap)
    {
        float dist = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        int steps = Mathf.Max(1, Mathf.CeilToInt(dist * 2f));
        int radius = Mathf.CeilToInt(width);

        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            float px = Mathf.Lerp(x0, x1, t);
            float py = Mathf.Lerp(y0, y1, t);

            for (int oy = -radius; oy <= radius; oy++)
            {
                for (int ox = -radius; ox <= radius; ox++)
                {
                    float d = Mathf.Sqrt(ox * ox + oy * oy);
                    if (d > width)
                        continue;
                    float falloff = 1f - (d / Mathf.Max(width, 0.001f)) * 0.6f;
                    Plot(mask, s, Mathf.RoundToInt(px) + ox, Mathf.RoundToInt(py) + oy, intensity * falloff, wrap);
                }
            }
        }
    }

    private static void Plot(float[] mask, int s, int x, int y, float value, bool wrap)
    {
        if (wrap)
        {
            x = Mod(x, s);
            y = Mod(y, s);
        }
        else if (x < 0 || y < 0 || x >= s || y >= s)
        {
            return;
        }

        int idx = y * s + x;
        if (value > mask[idx])
            mask[idx] = value;
    }

    private static Color[] HeightToNormal(float[] height, float strength, bool wrap)
    {
        int s = TexSize;
        Color[] normals = new Color[s * s];

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float hl = SampleHeight(height, s, x - 1, y, wrap);
                float hr = SampleHeight(height, s, x + 1, y, wrap);
                float hd = SampleHeight(height, s, x, y - 1, wrap);
                float hu = SampleHeight(height, s, x, y + 1, wrap);

                Vector3 n = new Vector3((hl - hr) * strength, (hd - hu) * strength, 1f).normalized;
                normals[y * s + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
        }

        return normals;
    }

    private static float SampleHeight(float[] height, int s, int x, int y, bool wrap)
    {
        if (wrap)
        {
            x = Mod(x, s);
            y = Mod(y, s);
        }
        else
        {
            x = Mathf.Clamp(x, 0, s - 1);
            y = Mathf.Clamp(y, 0, s - 1);
        }
        return height[y * s + x];
    }

    // ---------------------------------------------------- NOISE (tileable)

    private static int Mod(int a, int m)
    {
        int r = a % m;
        return r < 0 ? r + m : r;
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    private static float PeriodicNoise(float x, float y, int periodX, int periodY, int seed)
    {
        int x0 = Mathf.FloorToInt(x);
        int y0 = Mathf.FloorToInt(y);
        float fx = x - x0;
        float fy = y - y0;

        int xa = Mod(x0, periodX);
        int xb = Mod(x0 + 1, periodX);
        int ya = Mod(y0, periodY);
        int yb = Mod(y0 + 1, periodY);

        float sx = fx * fx * (3f - 2f * fx);
        float sy = fy * fy * (3f - 2f * fy);

        float a = Hash(xa, ya, seed);
        float b = Hash(xb, ya, seed);
        float c = Hash(xa, yb, seed);
        float d = Hash(xb, yb, seed);

        return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
    }

    private static float Fbm(float u, float v, int periodX, int periodY, int octaves, int seed)
    {
        float sum = 0f;
        float amp = 0.5f;
        float norm = 0f;
        int px = periodX;
        int py = periodY;

        for (int i = 0; i < octaves; i++)
        {
            sum += amp * PeriodicNoise(u * px, v * py, px, py, seed + i * 101);
            norm += amp;
            amp *= 0.5f;
            px *= 2;
            py *= 2;
        }

        return sum / norm;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
