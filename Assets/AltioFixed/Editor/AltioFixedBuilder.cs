#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class AltioFixedBuilder
{
    private const string Root = "Assets/AltioFixed";
    private const string ModelPath = Root + "/Soldier_demo.FBX";
    private const string BodyTexturePath = Root + "/Textures/Altio_Soldier_Desert_Fixed.png";
    private const string WeaponTexturePath = Root + "/Textures/Altio_Weapon.png";
    private const string Generated = Root + "/Generated";
    private const string Materials = Generated + "/Materials";
    private const string Prefabs = Generated + "/Prefabs";
    private const string PrefabPath = Prefabs + "/Altio.prefab";

    [MenuItem("Tools/Altio/Build FIXED Altio (original mesh)")]
    public static void Build()
    {
        try
        {
            EnsureFolder(Generated);
            EnsureFolder(Materials);
            EnsureFolder(Prefabs);
            ConfigureTexture(BodyTexturePath, 1024);
            ConfigureTexture(WeaponTexturePath, 2048);
            AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceUpdate);

            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (source == null)
                throw new InvalidOperationException("Could not load " + ModelPath);

            GameObject instance = PrefabUtility.InstantiatePrefab(source) as GameObject;
            if (instance == null)
                instance = UnityEngine.Object.Instantiate(source);

            instance.name = "Altio";
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            Material body = CreateMaterial(Materials + "/Altio_Body.mat", BodyTexturePath, 0.16f);
            Material weapon = CreateMaterial(Materials + "/Altio_Weapon.mat", WeaponTexturePath, 0.28f);

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                throw new InvalidOperationException("No Renderer was found in the FBX.");

            foreach (Renderer renderer in renderers)
            {
                Material[] src = renderer.sharedMaterials;
                if (src == null || src.Length == 0)
                {
                    renderer.sharedMaterial = body;
                    continue;
                }

                Material[] dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string n = src[i] != null ? src[i].name.ToLowerInvariant() : string.Empty;
                    string tex = src[i] != null && src[i].mainTexture != null
                        ? src[i].mainTexture.name.ToLowerInvariant()
                        : string.Empty;
                    bool isWeapon = n.Contains("weapon") || tex.Contains("weapon");
                    // This FBX normally has soldier first and weapon second.
                    if (!isWeapon && src.Length > 1 && i == src.Length - 1 && i > 0)
                        isWeapon = true;
                    dst[i] = isWeapon ? weapon : body;
                }
                renderer.sharedMaterials = dst;
            }

            if (instance.GetComponent<AltioCharacter>() == null)
                instance.AddComponent<AltioCharacter>();

            Animator animator = instance.GetComponent<Animator>();
            if (animator != null)
                animator.applyRootMotion = false;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
            UnityEngine.Object.DestroyImmediate(instance);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            EditorUtility.DisplayDialog(
                "Fixed Altio is ready",
                "Created: " + PrefabPath +
                "\n\nThe original mesh, helmet, shoulders, head, rig and weapon were NOT cut or replaced.",
                "OK");
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            EditorUtility.DisplayDialog("Altio build failed", ex.Message, "OK");
        }
    }

    [MenuItem("Tools/Altio/Delete broken generated Altio")]
    public static void DeleteOldBrokenGenerated()
    {
        bool deleted = false;
        if (AssetDatabase.IsValidFolder("Assets/Altio/Generated"))
            deleted |= AssetDatabase.DeleteAsset("Assets/Altio/Generated");
        if (AssetDatabase.IsValidFolder(Generated))
            deleted |= AssetDatabase.DeleteAsset(Generated);
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Cleanup", deleted ? "Generated Altio files were removed." : "No generated Altio files were found.", "OK");
    }

    private static Material CreateMaterial(string path, string texturePath, float smoothness)
    {
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (texture == null)
            throw new InvalidOperationException("Texture not found: " + texturePath);

        Shader shader = FindLitShader();
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(material, path);
        }
        else
        {
            material.shader = shader;
        }

        SetTexture(material, texture);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Shader FindLitShader()
    {
        RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
        if (rp != null)
        {
            string type = rp.GetType().Name;
            if (type.IndexOf("Universal", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Shader urp = Shader.Find("Universal Render Pipeline/Lit");
                if (urp != null) return urp;
            }
            if (type.IndexOf("HD", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Shader hdrp = Shader.Find("HDRP/Lit");
                if (hdrp != null) return hdrp;
            }
        }
        Shader standard = Shader.Find("Standard");
        if (standard != null) return standard;
        Shader fallback = Shader.Find("Universal Render Pipeline/Lit");
        if (fallback != null) return fallback;
        fallback = Shader.Find("HDRP/Lit");
        if (fallback != null) return fallback;
        throw new InvalidOperationException("No supported Lit shader was found.");
    }

    private static void SetTexture(Material material, Texture texture)
    {
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
        if (material.HasProperty("_BaseColorMap")) material.SetTexture("_BaseColorMap", texture);
    }

    private static void ConfigureTexture(string path, int maxSize)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return;
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.alphaIsTransparency = false;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.filterMode = FilterMode.Bilinear;
        importer.maxTextureSize = maxSize;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        string name = Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
