#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class NpcSoldierMaterialRepairV2
{
    private const string ScriptFileName = "NpcSoldierMaterialRepairV2.cs";
    private const string SoldierTextureFile = "NPC_Soldier_BaseColor.png";
    private const string WeaponTextureFile = "NPC_Weapon_BaseColor.png";

    [MenuItem("Tools/Soldiers v2/1. Create fixed materials", priority = 100)]
    public static void CreateMaterialsMenu()
    {
        Material soldier;
        Material weapon;
        if (!TryCreateOrUpdateMaterials(out soldier, out weapon, true))
            return;
    }

    [MenuItem("Tools/Soldiers v2/2. Repair selected soldiers", priority = 101)]
    public static void RepairSelectedMenu()
    {
        GameObject[] targets = Selection.gameObjects;
        if (targets == null || targets.Length == 0)
        {
            EditorUtility.DisplayDialog(
                "Ничего не выбрано",
                "Выдели одного или нескольких обычных солдат в Hierarchy или Project, затем снова запусти эту команду.",
                "OK");
            return;
        }

        Material soldierMaterial;
        Material weaponMaterial;
        if (!TryCreateOrUpdateMaterials(out soldierMaterial, out weaponMaterial, false))
            return;

        int rendererCount = 0;
        int replacedSlots = 0;
        var unresolved = new List<string>();

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Repair NPC soldier materials v2");

        foreach (GameObject root in targets)
        {
            if (root == null) continue;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null) continue;
                rendererCount++;

                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0)
                    continue;

                bool changed = false;
                Undo.RecordObject(renderer, "Repair NPC soldier materials v2");

                for (int i = 0; i < materials.Length; i++)
                {
                    string evidence = BuildEvidence(renderer, materials[i]);
                    Material replacement = null;

                    if (LooksLikeWeapon(evidence))
                        replacement = weaponMaterial;
                    else if (LooksLikeSoldier(evidence))
                        replacement = soldierMaterial;
                    else if (materials.Length == 2 && IsBrokenOrMissing(materials[i]))
                        replacement = (i == 0) ? soldierMaterial : weaponMaterial;
                    else if (materials.Length == 1 && IsBrokenOrMissing(materials[i]))
                        replacement = LooksLikeWeapon(renderer.name) ? weaponMaterial : soldierMaterial;

                    if (replacement != null)
                    {
                        if (materials[i] != replacement)
                        {
                            materials[i] = replacement;
                            changed = true;
                            replacedSlots++;
                        }
                    }
                    else
                    {
                        unresolved.Add(GetHierarchyPath(renderer.transform) + " [slot " + i + "]");
                    }
                }

                if (changed)
                {
                    renderer.sharedMaterials = materials;
                    EditorUtility.SetDirty(renderer);

                    if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            }

            EditorUtility.SetDirty(root);
        }

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        SceneView.RepaintAll();

        string unresolvedText = unresolved.Count == 0
            ? "Все распознанные слоты материалов исправлены."
            : "Не удалось автоматически распознать слотов: " + unresolved.Count + ". Они оставлены без изменений.";

        EditorUtility.DisplayDialog(
            "Материалы солдат исправлены",
            "Проверено Renderer: " + rendererCount + "\n" +
            "Заменено слотов: " + replacedSlots + "\n\n" + unresolvedText +
            "\n\nАлтио не изменяется, если ты его не выделял.",
            "OK");
    }

    [MenuItem("Tools/Soldiers v2/3. Assign SOLDIER material to selected", priority = 102)]
    public static void AssignSoldierMenu()
    {
        Material soldier;
        Material weapon;
        if (!TryCreateOrUpdateMaterials(out soldier, out weapon, false))
            return;

        AssignOneMaterialToSelection(soldier, "Assign NPC soldier material v2");
    }

    [MenuItem("Tools/Soldiers v2/4. Assign WEAPON material to selected", priority = 103)]
    public static void AssignWeaponMenu()
    {
        Material soldier;
        Material weapon;
        if (!TryCreateOrUpdateMaterials(out soldier, out weapon, false))
            return;

        AssignOneMaterialToSelection(weapon, "Assign NPC weapon material v2");
    }

    [MenuItem("Tools/Soldiers v2/Open generated materials folder", priority = 120)]
    public static void OpenGeneratedMaterialsFolder()
    {
        Material soldier;
        Material weapon;
        if (!TryCreateOrUpdateMaterials(out soldier, out weapon, false))
            return;

        string root = ResolvePackageRoot();
        string folderPath = root + "/Generated/Materials";
        UnityEngine.Object folder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(folderPath);
        Selection.activeObject = folder;
        EditorGUIUtility.PingObject(folder);
    }

    private static bool TryCreateOrUpdateMaterials(
        out Material soldier,
        out Material weapon,
        bool showSuccessDialog)
    {
        soldier = null;
        weapon = null;

        try
        {
            string root = ResolvePackageRoot();
            string textureFolder = root + "/Textures";
            string materialFolder = root + "/Generated/Materials";
            EnsureFolder(root + "/Generated");
            EnsureFolder(materialFolder);

            string soldierTexturePath = textureFolder + "/" + SoldierTextureFile;
            string weaponTexturePath = textureFolder + "/" + WeaponTextureFile;

            Texture2D soldierTexture = ImportAndLoadTexture(soldierTexturePath, 512);
            Texture2D weaponTexture = ImportAndLoadTexture(weaponTexturePath, 1024);

            if (soldierTexture == null || weaponTexture == null)
            {
                EditorUtility.DisplayDialog(
                    "Не удалось загрузить текстуры",
                    "Пакет найден здесь:\n" + root +
                    "\n\nОжидались файлы:\n" + soldierTexturePath +
                    "\n" + weaponTexturePath +
                    "\n\nНе переименовывай отдельные файлы внутри папки Textures.",
                    "OK");
                return false;
            }

            Shader shader = FindCompatibleLitShader();
            if (shader == null)
            {
                EditorUtility.DisplayDialog(
                    "Не найден шейдер",
                    "В проекте не найден Standard, URP Lit, HDRP Lit или Unlit/Texture.",
                    "OK");
                return false;
            }

            string soldierMaterialPath = materialFolder + "/demo_soldier_512_FIXED_v2.mat";
            string weaponMaterialPath = materialFolder + "/demo_weapon_FIXED_v2.mat";

            soldier = CreateOrUpdateMaterial(
                soldierMaterialPath,
                "demo_soldier_512_FIXED_v2",
                shader,
                soldierTexture,
                Color.white,
                0.0f,
                0.20f);

            weapon = CreateOrUpdateMaterial(
                weaponMaterialPath,
                "demo_weapon_FIXED_v2",
                shader,
                weaponTexture,
                Color.white,
                0.0f,
                0.24f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            if (showSuccessDialog)
            {
                EditorUtility.DisplayDialog(
                    "Материалы созданы",
                    "Шейдер: " + shader.name +
                    "\n\n" + soldierMaterialPath +
                    "\n" + weaponMaterialPath +
                    "\n\nТеперь выдели обычных солдат и запусти Tools → Soldiers v2 → 2. Repair selected soldiers.",
                    "OK");
            }

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog(
                "Ошибка исправления материалов",
                exception.GetType().Name + ": " + exception.Message,
                "OK");
            return false;
        }
    }

    private static string ResolvePackageRoot()
    {
        string[] guids = AssetDatabase.FindAssets("NpcSoldierMaterialRepairV2 t:MonoScript");
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
            if (!string.Equals(Path.GetFileName(path), ScriptFileName, StringComparison.OrdinalIgnoreCase))
                continue;

            string editorFolder = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(editorFolder))
                continue;

            string root = Path.GetDirectoryName(editorFolder);
            if (!string.IsNullOrEmpty(root))
                return root.Replace('\\', '/');
        }

        throw new InvalidOperationException(
            "Unity не смог найти " + ScriptFileName + " внутри папки Assets.");
    }

    private static Texture2D ImportAndLoadTexture(string assetPath, int maxSize)
    {
        AssetDatabase.ImportAsset(
            assetPath,
            ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = maxSize;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static Material CreateOrUpdateMaterial(
        string assetPath,
        string materialName,
        Shader shader,
        Texture texture,
        Color color,
        float metallic,
        float smoothness)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (material == null)
        {
            material = new Material(shader);
            material.name = materialName;
            AssetDatabase.CreateAsset(material, assetPath);
        }
        else
        {
            material.shader = shader;
            material.name = materialName;
        }

        SetTextureIfPresent(material, "_BaseMap", texture);
        SetTextureIfPresent(material, "_MainTex", texture);
        SetTextureIfPresent(material, "_BaseColorMap", texture);

        SetColorIfPresent(material, "_BaseColor", color);
        SetColorIfPresent(material, "_Color", color);

        SetFloatIfPresent(material, "_Metallic", metallic);
        SetFloatIfPresent(material, "_Smoothness", smoothness);
        SetFloatIfPresent(material, "_Glossiness", smoothness);

        SetFloatIfPresent(material, "_Surface", 0f);
        SetFloatIfPresent(material, "_SurfaceType", 0f);
        SetFloatIfPresent(material, "_AlphaClip", 0f);
        SetFloatIfPresent(material, "_AlphaCutoffEnable", 0f);
        SetFloatIfPresent(material, "_Cutoff", 0.5f);
        SetFloatIfPresent(material, "_ZWrite", 1f);

        material.SetOverrideTag("RenderType", "Opaque");
        material.renderQueue = -1;
        material.enableInstancing = true;

        EditorUtility.SetDirty(material);
        return material;
    }

    private static Shader FindCompatibleLitShader()
    {
        RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
        string pipelineType = pipeline != null ? pipeline.GetType().FullName : string.Empty;

        if (!string.IsNullOrEmpty(pipelineType))
        {
            if (pipelineType.IndexOf("Universal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pipelineType.IndexOf("Lightweight", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Shader urp = Shader.Find("Universal Render Pipeline/Lit");
                if (urp != null) return urp;

                urp = Shader.Find("Universal Render Pipeline/Simple Lit");
                if (urp != null) return urp;
            }

            if (pipelineType.IndexOf("HDRender", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pipelineType.IndexOf("HighDefinition", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Shader hdrp = Shader.Find("HDRP/Lit");
                if (hdrp != null) return hdrp;
            }
        }

        Shader standard = Shader.Find("Standard");
        if (standard != null) return standard;

        Shader fallbackUrp = Shader.Find("Universal Render Pipeline/Lit");
        if (fallbackUrp != null) return fallbackUrp;

        Shader unlit = Shader.Find("Unlit/Texture");
        return unlit;
    }

    private static void AssignOneMaterialToSelection(Material material, string undoName)
    {
        GameObject[] selected = Selection.gameObjects;
        if (selected == null || selected.Length == 0)
        {
            EditorUtility.DisplayDialog(
                "Ничего не выбрано",
                "Выдели объект солдата, оружия или Renderer.",
                "OK");
            return;
        }

        int changedRenderers = 0;
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(undoName);

        foreach (GameObject root in selected)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer renderer in renderers)
            {
                Material[] materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0)
                    continue;

                Undo.RecordObject(renderer, undoName);
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = material;

                renderer.sharedMaterials = materials;
                EditorUtility.SetDirty(renderer);
                if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                changedRenderers++;
            }
        }

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        SceneView.RepaintAll();

        EditorUtility.DisplayDialog(
            "Материал назначен",
            "Изменено Renderer: " + changedRenderers,
            "OK");
    }

    private static bool IsBrokenOrMissing(Material material)
    {
        if (material == null || material.shader == null)
            return true;

        if (material.shader.name == "Hidden/InternalErrorShader")
            return true;

        bool hasTextureProperty = false;
        bool hasTexture = false;

        if (material.HasProperty("_BaseMap"))
        {
            hasTextureProperty = true;
            hasTexture |= material.GetTexture("_BaseMap") != null;
        }
        if (material.HasProperty("_MainTex"))
        {
            hasTextureProperty = true;
            hasTexture |= material.GetTexture("_MainTex") != null;
        }
        if (material.HasProperty("_BaseColorMap"))
        {
            hasTextureProperty = true;
            hasTexture |= material.GetTexture("_BaseColorMap") != null;
        }

        return hasTextureProperty && !hasTexture;
    }

    private static string BuildEvidence(Renderer renderer, Material material)
    {
        string materialName = material != null ? material.name : string.Empty;
        string meshName = string.Empty;

        SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
        if (skinned != null && skinned.sharedMesh != null)
            meshName = skinned.sharedMesh.name;

        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        if (filter != null && filter.sharedMesh != null)
            meshName += " " + filter.sharedMesh.name;

        return materialName + " " + renderer.name + " " + meshName + " " + GetHierarchyPath(renderer.transform);
    }

    private static bool LooksLikeWeapon(string value)
    {
        return ContainsAny(value,
            "demo_weapon", "weapon", "rifle", "gun", "pistol", "carbine",
            "ak47", "ak-47", "ak74", "ak-74", "m4", "m16", "scar");
    }

    private static bool LooksLikeSoldier(string value)
    {
        return ContainsAny(value,
            "demo_soldier", "soldier", "body", "character", "soldier_mesh");
    }

    private static bool ContainsAny(string value, params string[] terms)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (string term in terms)
        {
            if (value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static string GetHierarchyPath(Transform transform)
    {
        if (transform == null) return string.Empty;
        string path = transform.name;
        while (transform.parent != null)
        {
            transform = transform.parent;
            path = transform.name + "/" + path;
        }
        return path;
    }

    private static void SetTextureIfPresent(Material material, string property, Texture value)
    {
        if (material.HasProperty(property))
            material.SetTexture(property, value);
    }

    private static void SetColorIfPresent(Material material, string property, Color value)
    {
        if (material.HasProperty(property))
            material.SetColor(property, value);
    }

    private static void SetFloatIfPresent(Material material, string property, float value)
    {
        if (material.HasProperty(property))
            material.SetFloat(property, value);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = Path.GetDirectoryName(path);
        string name = Path.GetFileName(path);

        if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(name))
            throw new InvalidOperationException("Не удалось создать папку: " + path);

        parent = parent.Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
