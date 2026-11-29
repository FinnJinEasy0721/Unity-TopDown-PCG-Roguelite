// StreetSignSetup.cs — 街道路牌一键接入 Unity
// 放在工程的任意 Editor 文件夹下，例如 Assets/StreetSign/Editor/
//
// 菜单：Tools ▸ 街道路牌 ▸ 一键设置
//
// 它会做这些事：
//   1. 修 Model Importer：Scale Factor=1、关动画、生成光照贴图 UV、开优化
//   2. 修 Texture Importer：sRGB、Mipmap、Aniso 8、Clamp、MaxSize 4096、
//      ★ NPOT Scale = None（关键！3080×1042 是非 2 的幂，默认会被缩放并轻微变形）
//   3. 生成 4 个材质（自动识别 URP / HDRP / Built-in）
//   4. 生成带碰撞体的 Prefab：底座 Box + 立柱 Capsule + 牌面 Box
//   5. 标记 Static（合批 / 烘焙）

using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class StreetSignSetup
{
    const string MODEL_NAME   = "street_sign";
    const string TEX_NAME     = "sign_face";
    const string PREFAB_NAME  = "StreetSign";

    // FBX 里子网格的顺序（已用 Blender 回导验证，勿随意改）
    static readonly string[] SlotOrder =
        { "M_Panel_Metal", "M_Sign_Face", "M_Post_Metal", "M_Bolt" };

    [MenuItem("Tools/街道路牌/一键设置")]
    public static void Setup()
    {
        string fbxPath = FindAsset(MODEL_NAME, "fbx");
        if (fbxPath == null) { Debug.LogError("[路牌] 找不到 street_sign.fbx"); return; }
        string dir = Path.GetDirectoryName(fbxPath).Replace('\\', '/');

        FixModelImporter(fbxPath, dir);
        FixTextureImporter(dir);

        var mats = BuildMaterials(dir);
        var prefab = BuildPrefab(fbxPath, dir, mats);

        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
        Debug.Log("[路牌] 完成 → " + AssetDatabase.GetAssetPath(prefab));
    }

    // ---------------------------------------------------------------- 找资源
    static string FindAsset(string keyword, string ext)
    {
        foreach (var g in AssetDatabase.FindAssets(keyword))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (p.ToLower().EndsWith("." + ext) &&
                Path.GetFileNameWithoutExtension(p).ToLower() == keyword.ToLower())
                return p;
        }
        foreach (var g in AssetDatabase.FindAssets(keyword))
        {
            var p = AssetDatabase.GUIDToAssetPath(g);
            if (p.ToLower().EndsWith("." + ext)) return p;
        }
        return null;
    }

    // ---------------------------------------------------------------- 模型导入设置
    static void FixModelImporter(string fbxPath, string dir)
    {
        var mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (mi == null) return;

        mi.globalScale         = 1f;      // 1 Blender 米 = 1 Unity 单位
        mi.useFileScale        = false;   // 防止 FBX 自带缩放二次叠加
        mi.importAnimation     = false;
        mi.animationType       = ModelImporterAnimationType.None;
        mi.importBlendShapes   = false;
        mi.importVisibility    = false;
        mi.importCameras       = false;
        mi.importLights        = false;
        mi.generateSecondaryUV = true;    // 要烘光照就得有第二套 UV
        mi.optimizeMesh        = true;
        mi.meshCompression     = ModelImporterMeshCompression.Off; // 面数很少，别压
        mi.isReadable          = false;
        mi.importNormals       = ModelImporterNormals.Import;
        mi.importTangents      = ModelImporterTangents.None;       // 没用法线贴图，省内存

        // 材质不额外生成，由本脚本指定
#if UNITY_2019_3_OR_NEWER
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
#else
        mi.importMaterials = false;
#endif

        AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
        Debug.Log("[路牌] 模型导入设置已修好");
    }

    // ---------------------------------------------------------------- 贴图导入设置
    static void FixTextureImporter(string dir)
    {
        string texPath = dir + "/" + TEX_NAME + ".png";
        if (AssetImporter.GetAtPath(texPath) == null)
        {
            Debug.LogWarning("[路牌] 没找到 " + texPath + "，请把 sign_face.png 放到 fbx 旁边");
            return;
        }

        var ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (ti == null) return;

        ti.textureType         = TextureImporterType.Default;
        ti.sRGBTexture         = true;
        ti.alphaIsTransparency = false;
        ti.mipmapEnabled       = true;                    // 远处不闪
        ti.filterMode          = FilterMode.Trilinear;
        ti.anisoLevel          = 8;                       // 斜看牌面不发糊
        ti.wrapMode            = TextureWrapMode.Clamp;
        ti.maxTextureSize      = 4096;
        ti.npotScale           = TextureImporterNPOTScale.None;   // ★ 关键
        ti.textureCompression  = TextureImporterCompression.CompressedHQ;
        ti.compressionQuality  = 100;

        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
        Debug.Log("[路牌] 贴图导入设置已修好（NPOT Scale = None）");
    }

    // ---------------------------------------------------------------- 材质
    static string PickShader()
    {
        if (Shader.Find("Universal Render Pipeline/Lit") != null)
            return "Universal Render Pipeline/Lit";
        if (Shader.Find("HDRP/Lit") != null)
            return "HDRP/Lit";
        return "Standard";
    }

    static void SetColor(Material m, Color c)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color"))     m.SetColor("_Color", c);
    }

    static void SetFloat(Material m, string[] names, float v)
    {
        foreach (var n in names)
            if (m.HasProperty(n)) { m.SetFloat(n, v); return; }
    }

    static Material MakeMetal(string name, string shader, Color c, float metallic, float smooth)
    {
        var m = new Material(Shader.Find(shader)) { name = name };
        SetColor(m, c);
        SetFloat(m, new[] { "_Metallic" }, metallic);
        SetFloat(m, new[] { "_Smoothness", "_Glossiness" }, smooth);
        SetFloat(m, new[] { "_EnvironmentReflections" }, 1f);
        return m;
    }

    static Material[] BuildMaterials(string dir)
    {
        string shader = PickShader();
        string matDir = dir + "/Materials";
        if (!AssetDatabase.IsValidFolder(matDir))
            AssetDatabase.CreateFolder(dir, "Materials");

        var post  = MakeMetal("M_StreetSign_Post",  shader, new Color(0.69f, 0.71f, 0.74f), 0.45f, 0.52f);
        var panel = MakeMetal("M_StreetSign_Panel", shader, new Color(0.56f, 0.58f, 0.60f), 0.35f, 0.55f);
        var bolt  = MakeMetal("M_StreetSign_Bolt",  shader, new Color(0.50f, 0.52f, 0.55f), 0.60f, 0.48f);

        var face = new Material(Shader.Find(shader)) { name = "M_StreetSign_Face" };
        SetColor(face, Color.white);
        SetFloat(face, new[] { "_Metallic" }, 0f);
        SetFloat(face, new[] { "_Smoothness", "_Glossiness" }, 0.30f);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + TEX_NAME + ".png");
        if (tex != null)
        {
            if (face.HasProperty("_BaseMap"))   face.SetTexture("_BaseMap", tex);
            if (face.HasProperty("_MainTex"))   face.SetTexture("_MainTex", tex);
            face.EnableKeyword("_NORMALMAP_DISABLED");
            face.mainTexture = tex;
        }
        else Debug.LogWarning("[路牌] 牌面贴图没找到，面材质是纯白的");

        var list = new[] { post, panel, bolt, face };
        foreach (var m in list)
        {
            string p = matDir + "/" + m.name + ".mat";
            AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(m, p);
        }
        AssetDatabase.SaveAssets();
        return new[] { panel, face, post, bolt };   // 按 FBX 子网格顺序返回
    }

    // ---------------------------------------------------------------- Prefab
    static GameObject BuildPrefab(string fbxPath, string dir, Material[] mats)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (model == null) { Debug.LogError("[路牌] FBX 加载失败"); return null; }

        var go = (GameObject)Object.Instantiate(model);
        go.name = PREFAB_NAME;

        var mr = go.GetComponentInChildren<MeshRenderer>();
        if (mr == null) { Debug.LogError("[路牌] FBX 里没有 MeshRenderer"); return null; }

        // 按子网格顺序贴材质；顺序不对就用名字兜底
        int n = mr.sharedMaterials.Length;
        var assign = new Material[n];
        for (int i = 0; i < n; i++)
            assign[i] = (i < mats.Length) ? mats[i] : mats[mats.Length - 1];

        bool nameUsable = false;
        for (int i = 0; i < n && i < SlotOrder.Length; i++)
            if (mr.sharedMaterials[i] != null && mr.sharedMaterials[i].name == SlotOrder[i])
                nameUsable = true;
        if (nameUsable)
            for (int i = 0; i < n && i < SlotOrder.Length; i++)
                foreach (var m in mats)
                    if (m != null && m.name.Replace("M_StreetSign_", "M_") == SlotOrder[i])
                        assign[i] = m;

        mr.sharedMaterials     = assign;
        mr.shadowCastingMode   = ShadowCastingMode.On;
        mr.receiveShadows      = true;
        mr.lightProbeUsage     = LightProbeUsage.BlendProbes;
        mr.reflectionProbeUsage= ReflectionProbeUsage.BlendProbes;

        if (mr.sharedMaterials.Length != 4)
            Debug.LogWarning("[路牌] 子网格数是 " + mr.sharedMaterials.Length +
                             "，预期 4。材质可能没匹配对，请手动检查。");

        // ---- 碰撞体（原点在底座中心贴地，Y 向上）
        var boxBase = go.AddComponent<BoxCollider>();
        boxBase.center = new Vector3(0f, 0.057f, 0f);
        boxBase.size   = new Vector3(0.29f, 0.114f, 0.29f);

        var cap = go.AddComponent<CapsuleCollider>();
        cap.center    = new Vector3(0f, 0.732f, 0f);
        cap.radius    = 0.045f;
        cap.height    = 1.236f;          // 含两端半球
        cap.direction = 1;               // Y 轴

        var boxPanel = go.AddComponent<BoxCollider>();
        boxPanel.center = new Vector3(0f, 1.503f, 0f);
        boxPanel.size   = new Vector3(0.90f, 0.305f, 0.05f);

        // ---- 静态标记
        GameObjectUtility.SetStaticEditorFlags(go,
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.OccludeeStatic |
            StaticEditorFlags.ContributeGI |
            StaticEditorFlags.ReflectionProbeStatic);

        string prefabPath = dir + "/" + PREFAB_NAME + ".prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
        Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        return prefab;
    }

    // ---------------------------------------------------------------- 只重刷贴图设置
    [MenuItem("Tools/街道路牌/只修贴图导入设置")]
    public static void TextureOnly()
    {
        string fbxPath = FindAsset(MODEL_NAME, "fbx");
        if (fbxPath == null) return;
        FixTextureImporter(Path.GetDirectoryName(fbxPath).Replace('\\', '/'));
    }
}
