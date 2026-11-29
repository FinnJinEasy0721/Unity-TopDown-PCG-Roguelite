using System.IO;
using TMPro;
using TopDown.Interaction;
using UnityEditor;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 生成文书系统的资产：纸张材质、示例文档、可拖入场景的文书预制体。
    /// 预制体只是模板：复制一份、把 document 换成新资产，就是另一张纸。
    /// </summary>
    public static class DocumentSetup
    {
        private const string TexturePath = "Assets/Art/破旧撕裂的羊皮纸纹理.png";
        private const string MaterialFolder = "Assets/Art/Documents";
        private const string MaterialPath = "Assets/Art/Documents/Document_Parchment.mat";
        private const string DataFolder = "Assets/Data/Documents";
        private const string DocumentPath = "Assets/Data/Documents/Document_EvacuationNotice.asset";
        private const string PrefabFolder = "Assets/Prefabs/Objects";
        private const string PrefabPath = "Assets/Prefabs/Objects/DocumentPickup.prefab";
        private const string PageFontPath = "Assets/Data/UI/NotoSansSC UI SDF.asset";
        private const string MarkerFontPath = "Assets/Data/UI/HudTech SDF.asset";

        [MenuItem("TopDown/文档/生成文书预制体与示例资产", priority = 40)]
        public static void BuildAll()
        {
            Texture2D parchment = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (parchment == null)
            {
                Debug.LogError($"[{nameof(DocumentSetup)}] 找不到纸张贴图：{TexturePath}");
                return;
            }

            EnsureFolder(MaterialFolder);
            EnsureFolder(DataFolder);
            EnsureFolder(PrefabFolder);

            EnsureAlwaysIncludedShader("Assets/Shader/UI/ScreenBlur.shader");

            Material material = EnsureMaterial(parchment);
            if (material == null) return;

            DocumentData document = EnsureSampleDocument(parchment);
            GameObject prefab = BuildPrefab(document, material, parchment);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (prefab != null)
            {
                Selection.activeObject = prefab;
                EditorGUIUtility.PingObject(prefab);
            }

            Debug.Log($"[{nameof(DocumentSetup)}] 文书预制体已就绪：{PrefabPath}（示例文档：{DocumentPath}）");
        }

        private static Material EnsureMaterial(Texture2D parchment)
        {
            Shader shader = Shader.Find("TopDown/PaperSurface");
            if (shader == null)
            {
                Debug.LogError($"[{nameof(DocumentSetup)}] 找不到着色器 TopDown/PaperSurface，请先刷新让 Shader 导入完成。");
                return null;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader) { name = "Document_Parchment" };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            material.mainTexture = parchment;
            if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static DocumentData EnsureSampleDocument(Texture2D parchment)
        {
            DocumentData document = AssetDatabase.LoadAssetAtPath<DocumentData>(DocumentPath);
            if (document == null)
            {
                document = ScriptableObject.CreateInstance<DocumentData>();
                AssetDatabase.CreateAsset(document, DocumentPath);

                var serialized = new SerializedObject(document);
                serialized.FindProperty("title").stringValue = "撤离通告 · 第 7 区";
                serialized.FindProperty("subtitle").stringValue =
                    "市政应急指挥部 / 编号 07-B / 20:40 签发";
                serialized.FindProperty("body").stringValue =
                    "一、今晚二十一时起，第七区全域进入封锁。所有居民沿中央大道向西撤离，禁止穿越检查站。\n\n" +
                    "二、不要相信任何自称救援队的车辆。真正的接应点只在旧港区，标记为白灯。\n\n" +
                    "三、如果你读到这张纸，说明发纸的人已经没能走到那里。把编号记下来，交给下一个还活着的人。\n\n" +
                    "四、不要回头。";
                serialized.FindProperty("signature").stringValue = "—— 值班调度员 · 手记";
                serialized.FindProperty("stamp").stringValue = "已阅";
                serialized.FindProperty("paperTexture").objectReferenceValue = parchment;
                serialized.FindProperty("paperTint").colorValue = Color.white;
                serialized.FindProperty("inkColor").colorValue = new Color(0.19f, 0.15f, 0.10f, 1f);
                serialized.FindProperty("font").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(PageFontPath);
                serialized.ApplyModifiedPropertiesWithoutUndo();

                EditorUtility.SetDirty(document);
            }

            return document;
        }

        private static GameObject BuildPrefab(DocumentData document, Material material, Texture2D parchment)
        {
            var root = new GameObject("DocumentPickup");
            var pickup = root.AddComponent<DocumentPickup>();

            TMP_FontAsset markerFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MarkerFontPath);

            var serialized = new SerializedObject(pickup);
            serialized.FindProperty("document").objectReferenceValue = document;
            serialized.FindProperty("paperMaterial").objectReferenceValue = material;
            serialized.FindProperty("paperTexture").objectReferenceValue = parchment;
            serialized.FindProperty("markerFont").objectReferenceValue = markerFont;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // 在编辑期把纸张、阴影、问号、提示真正建出来，预制体在场景视图里就能看到成品。
            pickup.RebuildVisuals();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void EnsureAlwaysIncludedShader(string shaderPath)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            if (shader == null) return;

            Object graphics = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (graphics == null)
            {
                Debug.LogWarning($"[{nameof(DocumentSetup)}] 读不到 GraphicsSettings，构建时请手动把 {shaderPath} 加入 Always Included Shaders。");
                return;
            }

            var serialized = new SerializedObject(graphics);
            SerializedProperty shaders = serialized.FindProperty("m_AlwaysIncludedShaders");
            if (shaders == null) return;

            for (int i = 0; i < shaders.arraySize; i++)
            {
                if (shaders.GetArrayElementAtIndex(i).objectReferenceValue == shader) return;
            }

            shaders.InsertArrayElementAtIndex(shaders.arraySize);
            shaders.GetArrayElementAtIndex(shaders.arraySize - 1).objectReferenceValue = shader;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(name)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
