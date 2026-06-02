#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
#if VRC_SDK_VRCSDK3
using VRC.SDK3.Avatars.Components;
#endif

namespace Zuto.FbxAvatarSetup
{
    public static class FbxAvatarSetupProcessor
    {
        private static readonly string[] TextureExtensions = { ".png", ".jpg", ".jpeg", ".tga", ".tif", ".tiff", ".bmp", ".psd", ".gif", ".exr" };

        public static bool TryGetFbxPath(UnityEngine.Object asset, out string fbxPath)
        {
            fbxPath = null;
            if (asset == null)
                return false;
            fbxPath = ExtractFbxAssetPath(AssetDatabase.GetAssetPath(asset));
            return fbxPath != null;
        }

        private static string ExtractFbxAssetPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
                return null;

            assetPath = assetPath.Replace('\\', '/');
            const string ext = ".fbx";
            var index = assetPath.IndexOf(ext, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
                return null;

            return assetPath.Substring(0, index + ext.Length);
        }

        private static GameObject LoadFbxModelRoot(string fbxPath)
        {
            return AssetDatabase.LoadMainAssetAtPath(fbxPath) as GameObject
                   ?? AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        }

        /// <summary>
        /// 判断 FBX 是否为可处理的模型资产。部分 Unity 版本对 FBX 根节点 GetPrefabAssetType 会返回 NotAPrefab，需结合 ModelImporter 判断。
        /// </summary>
        private static bool IsFbxModelAsset(string fbxPath, GameObject fbxRoot)
        {
            if (string.IsNullOrEmpty(fbxPath) || fbxRoot == null)
                return false;

            if (AssetImporter.GetAtPath(fbxPath) is not ModelImporter)
                return false;

            if (AssetDatabase.GetMainAssetTypeAtPath(fbxPath) != typeof(GameObject))
                return false;

            var assetType = PrefabUtility.GetPrefabAssetType(fbxRoot);
            return assetType == PrefabAssetType.Model
                   || assetType == PrefabAssetType.Regular
                   || assetType == PrefabAssetType.Variant
                   || assetType == PrefabAssetType.NotAPrefab;
        }

        public static bool Process(string fbxPath, out string message, bool placeInScene = true)
        {
            message = null;
            if (string.IsNullOrEmpty(fbxPath))
            {
                message = "未指定 FBX 文件。";
                return false;
            }

            fbxPath = fbxPath.Replace('\\', '/');
            if (!fbxPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
            {
                message = "请选择 .fbx 模型文件。";
                return false;
            }

            if (!File.Exists(fbxPath))
            {
                message = "找不到 FBX 文件：" + fbxPath;
                return false;
            }

            var fbxDir = Path.GetDirectoryName(fbxPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(fbxDir))
            {
                message = "无法解析 FBX 所在目录。";
                return false;
            }

            var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                message = "无法获取 FBX 的 ModelImporter。";
                return false;
            }

            var warnedNoEmbeddedContent = false;
            if (!HasEmbeddedTexturesOrMaterials(fbxPath) && !HasFbmFolder(fbxPath))
            {
                var choice = EditorUtility.DisplayDialogComplex(
                    "提醒",
                    "该 FBX 未检测到内嵌材质或贴图。\n是否仍继续配置 Humanoid Rig、Avatar Descriptor 并生成预制件？",
                    "继续",
                    "取消",
                    "");
                if (choice != 0)
                {
                    message = "已取消处理。";
                    return false;
                }
                warnedNoEmbeddedContent = true;
            }

            var texturesDir = fbxDir + "/" + FbxAvatarSetupDefines.TexturesFolderName;
            var materialsDir = fbxDir + "/" + FbxAvatarSetupDefines.MaterialsFolderName;
            EnsureAssetFolder(texturesDir);
            EnsureAssetFolder(materialsDir);

            AssetDatabase.StartAssetEditing();
            Dictionary<string, Material> extractedMaterials;
            try
            {
                MoveFbmTexturesToTexturesFolder(fbxPath, texturesDir);

                importer.ExtractTextures(texturesDir);
                AssetDatabase.Refresh();

                ApplyModelImporterSettings(importer, null);
                importer.SaveAndReimport();
                AssetDatabase.Refresh();

                MoveFbmTexturesToTexturesFolder(fbxPath, texturesDir);
                DeleteFbmFolder(fbxPath);

                extractedMaterials = CollectOrExtractMaterials(fbxPath, materialsDir);
                RemapMaterialTextures(extractedMaterials, texturesDir);
                ApplyModelImporterSettings(importer, extractedMaterials);
                importer.SaveAndReimport();
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                MoveFbmTexturesToTexturesFolder(fbxPath, texturesDir);
                DeleteFbmFolder(fbxPath);
            }

            var textureCount = CountTexturesInFolder(texturesDir);
            var materialCount = CountMaterialsInFolder(materialsDir);

#if !VRC_SDK_VRCSDK3
            message = "未找到 VRChat SDK3，无法添加 VRC Avatar Descriptor。";
            return false;
#else
            var fbxPrefab = LoadFbxModelRoot(fbxPath);
            if (fbxPrefab == null)
            {
                message = "FBX 重新导入后无法加载模型，请检查导入设置。";
                return false;
            }

            if (!IsFbxModelAsset(fbxPath, fbxPrefab))
            {
                var assetType = PrefabUtility.GetPrefabAssetType(fbxPrefab);
                message = $"所选资源不是有效的 FBX 模型资产。\n路径：{fbxPath}\nPrefabAssetType：{assetType}\n请在 Project 中直接选择 .fbx 文件（蓝色模型图标）。";
                return false;
            }

            var prefabPath = GetAvatarPrefabAssetPath(fbxPath);
            if (!CreateAvatarPrefab(fbxPrefab, fbxPath, prefabPath, placeInScene, out var sceneInstance, out var prefabAsset))
            {
                var assetType = PrefabUtility.GetPrefabAssetType(fbxPrefab);
                message = $"生成预制件失败。\nFBX 路径：{fbxPath}\nPrefabAssetType：{assetType}\n请查看 Console 中 [FBX Avatar 配置] 的详细日志。";
                return false;
            }

            if (sceneInstance != null)
                Selection.activeGameObject = sceneInstance;
            else if (prefabAsset != null)
                Selection.activeObject = prefabAsset;

            EditorGUIUtility.PingObject(prefabAsset);

            var sceneNote = placeInScene && sceneInstance != null
                ? "已放入当前场景。"
                : "未放入场景（可在窗口勾选「处理后放入场景」）。";
            var warnNote = warnedNoEmbeddedContent ? "\n（已提示：FBX 无内嵌材质/贴图）" : "";
            message = $"处理完成。\n材质：{materialsDir}（共 {materialCount} 个）\n贴图：{texturesDir}（共 {textureCount} 张）\n预制件：{prefabPath}\n{sceneNote}\n预制件已直接以 FBX 根节点生成。{warnNote}";
            return true;
#endif
        }

        private static void EnsureAssetFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath))
                return;
            var parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            var folderName = Path.GetFileName(assetPath);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(folderName))
                return;
            if (!AssetDatabase.IsValidFolder(parent))
                EnsureAssetFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }

        private static string GetFbmFolderPath(string fbxPath)
        {
            var fbxDir = Path.GetDirectoryName(fbxPath)?.Replace('\\', '/');
            var fbxName = Path.GetFileNameWithoutExtension(fbxPath);
            return fbxDir + "/" + fbxName + ".fbm";
        }

        private static bool HasFbmFolder(string fbxPath) => AssetDatabase.IsValidFolder(GetFbmFolderPath(fbxPath));

        private static bool HasEmbeddedTexturesOrMaterials(string fbxPath)
        {
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (obj is Texture2D or Texture)
                    return true;
                if (obj is Material mat && mat.name != "Default-Material")
                    return true;
            }
            return false;
        }

        private static int MoveFbmTexturesToTexturesFolder(string fbxPath, string texturesDir)
        {
            var fbmDir = GetFbmFolderPath(fbxPath);
            if (!AssetDatabase.IsValidFolder(fbmDir))
                return 0;

            EnsureAssetFolder(texturesDir);
            var moved = 0;
            foreach (var path in Directory.GetFiles(fbmDir, "*", SearchOption.AllDirectories))
            {
                if (!IsTextureFile(path))
                    continue;

                var fileName = Path.GetFileName(path);
                var assetPath = ToAssetPath(path);
                if (string.IsNullOrEmpty(assetPath))
                    continue;

                var destPath = AssetDatabase.GenerateUniqueAssetPath(texturesDir + "/" + fileName);
                var error = AssetDatabase.MoveAsset(assetPath, destPath);
                if (!string.IsNullOrEmpty(error))
                {
                    Debug.LogWarning("[FBX Avatar 配置] 移动贴图失败：" + assetPath + " → " + destPath + " — " + error);
                    continue;
                }
                moved++;
            }

            AssetDatabase.Refresh();
            return moved;
        }

        private static void DeleteFbmFolder(string fbxPath)
        {
            var fbmDir = GetFbmFolderPath(fbxPath);
            if (!AssetDatabase.IsValidFolder(fbmDir))
                return;

            if (!AssetDatabase.DeleteAsset(fbmDir))
            {
                var fullPath = Path.GetFullPath(fbmDir);
                if (Directory.Exists(fullPath))
                {
                    Directory.Delete(fullPath, true);
                    var metaPath = fullPath + ".meta";
                    if (File.Exists(metaPath))
                        File.Delete(metaPath);
                    AssetDatabase.Refresh();
                }
            }
        }

        private static Dictionary<string, Material> CollectOrExtractMaterials(string fbxPath, string materialsDir)
        {
            var result = new Dictionary<string, Material>();

            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { materialsDir }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (mat != null && !result.ContainsKey(mat.name))
                    result[mat.name] = mat;
            }

            if (result.Count > 0)
                return result;

            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (obj is not Material source || string.IsNullOrEmpty(source.name))
                    continue;
                if (source.name == "Default-Material")
                    continue;

                var destPath = AssetDatabase.GenerateUniqueAssetPath(materialsDir + "/" + source.name + ".mat");
                var copy = new Material(source);
                AssetDatabase.CreateAsset(copy, destPath);
                var loaded = AssetDatabase.LoadAssetAtPath<Material>(destPath);
                if (loaded != null)
                    result[source.name] = loaded;
            }

            return result;
        }

        private static int CountTexturesInFolder(string texturesDir)
        {
            if (!AssetDatabase.IsValidFolder(texturesDir))
                return 0;

            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets(string.Empty, new[] { texturesDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (IsTextureFile(path))
                    paths.Add(path);
            }

            if (paths.Count > 0)
                return paths.Count;

            var fullDir = Path.GetFullPath(texturesDir);
            if (!Directory.Exists(fullDir))
                return 0;
            return Directory.GetFiles(fullDir, "*", SearchOption.AllDirectories)
                .Count(IsTextureFile);
        }

        private static int CountMaterialsInFolder(string materialsDir)
        {
            if (!AssetDatabase.IsValidFolder(materialsDir))
                return 0;
            return AssetDatabase.FindAssets("t:Material", new[] { materialsDir }).Length;
        }

        private static void RemapMaterialTextures(Dictionary<string, Material> materials, string texturesDir)
        {
            var nameToExtracted = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:Texture", new[] { texturesDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsTextureFile(path))
                    continue;
                var tex = AssetDatabase.LoadAssetAtPath<Texture>(path);
                if (tex != null && !nameToExtracted.ContainsKey(tex.name))
                    nameToExtracted[tex.name] = tex;
            }

            foreach (var mat in materials.Values)
                ApplyExtractedTextures(mat, nameToExtracted);
        }

        private static void ApplyExtractedTextures(Material mat, Dictionary<string, Texture> nameToExtracted)
        {
            if (mat == null || mat.shader == null)
                return;
            var count = ShaderUtil.GetPropertyCount(mat.shader);
            for (var i = 0; i < count; i++)
            {
                if (ShaderUtil.GetPropertyType(mat.shader, i) != ShaderUtil.ShaderPropertyType.TexEnv)
                    continue;
                var prop = ShaderUtil.GetPropertyName(mat.shader, i);
                var tex = mat.GetTexture(prop);
                if (tex == null)
                    continue;
                if (nameToExtracted.TryGetValue(tex.name, out var extracted))
                    mat.SetTexture(prop, extracted);
            }
            EditorUtility.SetDirty(mat);
        }

        private static void ApplyModelImporterSettings(ModelImporter importer, Dictionary<string, Material> materials)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.External;

            if (materials == null)
                return;

            var externalMap = importer.GetExternalObjectMap();
            foreach (var kv in externalMap.ToList())
            {
                if (kv.Key.type == typeof(Material))
                    importer.RemoveRemap(kv.Key);
            }

            foreach (var kv in materials)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                importer.AddRemap(id, kv.Value);
            }
        }

        private static bool IsTextureFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            var ext = Path.GetExtension(path);
            return TextureExtensions.Any(e => ext.Equals(e, StringComparison.OrdinalIgnoreCase));
        }

        private static string ToAssetPath(string fullPath)
        {
            fullPath = fullPath.Replace('\\', '/');
            var dataPath = Application.dataPath.Replace('\\', '/');
            if (!fullPath.StartsWith(dataPath, StringComparison.OrdinalIgnoreCase))
                return null;
            return "Assets" + fullPath.Substring(dataPath.Length);
        }

        private static string GetAvatarPrefabAssetPath(string fbxPath)
        {
            var fbxDir = Path.GetDirectoryName(fbxPath)?.Replace('\\', '/');
            var baseName = Path.GetFileNameWithoutExtension(fbxPath);
            return fbxDir + "/" + baseName + FbxAvatarSetupDefines.AvatarPrefabSuffix + ".prefab";
        }

#if VRC_SDK_VRCSDK3
        /// <summary>
        /// 将 FBX 根节点直接保存为 Avatar 预制件，不再额外包一层父物体。
        /// </summary>
        private static bool CreateAvatarPrefab(
            GameObject fbxPrefab,
            string fbxPath,
            string prefabPath,
            bool placeInScene,
            out GameObject sceneInstance,
            out GameObject prefabAsset)
        {
            sceneInstance = null;
            prefabAsset = null;

            if (!SaveAvatarPrefabAsset(fbxPrefab, prefabPath))
                return false;

            FbxAvatarPrefabLifecycle.EnsureExitedPrefabEditing(prefabPath);

            prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabAsset == null)
                return false;

            if (placeInScene)
                sceneInstance = PrefabUtility.InstantiatePrefab(prefabAsset) as GameObject;

            return !placeInScene || sceneInstance != null;
        }

        private static bool SaveAvatarPrefabAsset(GameObject fbxPrefab, string prefabPath)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
                AssetDatabase.DeleteAsset(prefabPath);

            if (TrySaveAvatarPrefabFromScene(fbxPrefab, prefabPath))
            {
                FbxAvatarPrefabLifecycle.EnsureExitedPrefabEditing(prefabPath);
                return true;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
                AssetDatabase.DeleteAsset(prefabPath);

            return false;
        }

        /// <summary>
        /// 在 Preview Scene 中将 FBX 根节点直接写入预制件。
        /// </summary>
        private static bool TrySaveAvatarPrefabFromScene(GameObject fbxPrefab, string prefabPath)
        {
            var previewScene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = PrefabUtility.InstantiatePrefab(fbxPrefab, previewScene) as GameObject;
                if (root == null)
                {
                    Debug.LogError("[FBX Avatar 配置] 无法在 Preview Scene 中实例化 FBX 根节点。");
                    return false;
                }

                if (root.GetComponent<VRCAvatarDescriptor>() == null)
                    root.AddComponent<VRCAvatarDescriptor>();

                ResetLocalTransform(root.transform);

                var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (saved == null)
                    return false;

                return true;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }

        private static void ResetLocalTransform(Transform t)
        {
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
        }
#endif
    }
}
#endif
