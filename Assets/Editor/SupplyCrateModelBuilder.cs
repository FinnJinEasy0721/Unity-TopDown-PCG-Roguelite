using TopDown.Interaction;
using UnityEditor;
using UnityEngine;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 把补给箱预制体里的方块占位换成真正的模型（MedKit_Low / MilitaryCrate_Med）。
    /// 组件参数（掉落权重、次数、交互距离、标签字体）全部保留，只重建外观与碰撞体。
    /// 预制体路径不变，场景里的实例会原地更新，位置与权重覆盖都不受影响。
    /// </summary>
    public static class SupplyCrateModelBuilder
    {
        private const string WeaponPrefabPath = "Assets/Prefabs/Objects/WeaponSupplyCrate.prefab";
        private const string MedicalPrefabPath = "Assets/Prefabs/Objects/MedicalSupplyCrate.prefab";
        private const string AmmoPrefabPath = "Assets/Prefabs/Objects/AmmoSupplyCrate.prefab";
        private const string WeaponModelPath = "Assets/FBX/Object/WeaponKit/MilitaryCrate_Med.fbx";
        private const string MedicalModelPath = "Assets/FBX/Object/MedKit/MedKit_Low.fbx";
        private const string AmmoModelPath = "Assets/FBX/Object/AmmoKit/AmmoCrate_Low.fbx";
        private const string WeaponAtlasPath = "Assets/FBX/Object/WeaponKit/MilitaryCrate_Med_Atlas.png";
        private const string MedicalAtlasPath = "Assets/FBX/Object/MedKit/MedKit_Low_Atlas.png";
        private const string AmmoAtlasPath = "Assets/FBX/Object/AmmoKit/AmmoCrate_Low_Atlas.png";
        private const string ArtDir = "Assets/Art/Supplies";
        private const string LabelFontPath = "Assets/Data/UI/HudTech SDF.asset";

        private sealed class CrateSpec
        {
            public string PrefabPath;
            public string ModelPath;
            public string AtlasPath;
            public string MaterialPath;
            public float Scale;
            public float RingHeight;
            public float RingRadius;
            public float GlowMin;
            public float GlowMax;
            public Color MaterialEmission;
        }

        private static readonly CrateSpec Weapon = new CrateSpec
        {
            PrefabPath = WeaponPrefabPath,
            ModelPath = WeaponModelPath,
            AtlasPath = WeaponAtlasPath,
            MaterialPath = ArtDir + "/Crate_WeaponModel.mat",
            Scale = 1.15f,
            RingHeight = 0.95f,
            RingRadius = 0.55f,
            GlowMin = 0.10f,
            GlowMax = 0.35f,
            MaterialEmission = new Color(0.20f, 0.06f, 0.02f),
        };

        private static readonly CrateSpec Medical = new CrateSpec
        {
            PrefabPath = MedicalPrefabPath,
            ModelPath = MedicalModelPath,
            AtlasPath = MedicalAtlasPath,
            MaterialPath = ArtDir + "/Crate_MedicalModel.mat",
            Scale = 1.35f,
            RingHeight = 0.85f,
            RingRadius = 0.40f,
            GlowMin = 0.03f,
            GlowMax = 0.12f,
            MaterialEmission = new Color(0.06f, 0.10f, 0.07f),
        };

        private static readonly CrateSpec Ammo = new CrateSpec
        {
            PrefabPath = AmmoPrefabPath,
            ModelPath = AmmoModelPath,
            AtlasPath = AmmoAtlasPath,
            MaterialPath = ArtDir + "/Crate_AmmoModel.mat",
            Scale = 1.6f,
            RingHeight = 0.78f,
            RingRadius = 0.42f,
            GlowMin = 0.10f,
            GlowMax = 0.32f,
            MaterialEmission = new Color(0.24f, 0.17f, 0.03f),
        };

        [MenuItem("TopDown/补给/用模型重建补给箱预制体")]
        public static void RebuildAll()
        {
            Rebuild(Weapon);
            Rebuild(Medical);
            RebuildAmmo();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[SupplyCrateModelBuilder] 已用模型重建三个补给箱预制体。");
        }

        /// <summary>弹药箱是新增类型：没有旧预制体时直接新建一个。</summary>
        private static void RebuildAmmo()
        {
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(AmmoPrefabPath) != null;
            GameObject contents;

            if (exists)
            {
                contents = PrefabUtility.LoadPrefabContents(AmmoPrefabPath);
            }
            else
            {
                contents = new GameObject("AmmoSupplyCrate");
                contents.AddComponent<BoxCollider>();
                contents.AddComponent<AmmoSupplyCrate>();
            }

            for (int i = contents.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = contents.transform.GetChild(i);
                if (child.name == "Body" || child.name == "Band" || child.name.StartsWith("Cross"))
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            Material material = BuildModelMaterial(Ammo);
            Transform body = BuildBody(contents.transform, Ammo, material);

            var collider = contents.GetComponent<BoxCollider>();
            if (collider == null) collider = contents.AddComponent<BoxCollider>();
            FitCollider(contents.transform, collider);

            var crate = contents.GetComponent<AmmoSupplyCrate>();
            var so = new SerializedObject(crate);
            so.FindProperty("body").objectReferenceValue = body;
            so.FindProperty("glowRenderer").objectReferenceValue = body.GetComponent<MeshRenderer>();
            so.FindProperty("labelFont").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(LabelFontPath);
            so.FindProperty("spinSpeed").floatValue = 0f;
            so.FindProperty("ringHeight").floatValue = Ammo.RingHeight;
            so.FindProperty("ringRadius").floatValue = Ammo.RingRadius;
            so.FindProperty("ringColor").colorValue = new Color(0.95f, 0.76f, 0.22f);
            so.FindProperty("glowMin").floatValue = Ammo.GlowMin;
            so.FindProperty("glowMax").floatValue = Ammo.GlowMax;
            so.FindProperty("charges").intValue = 3;
            so.FindProperty("cooldownSeconds").floatValue = 25f;
            so.FindProperty("magazineMultiplier").floatValue = 3f;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(contents, AmmoPrefabPath);

            // 新建的对象不是「Prefab 内容」，只能直接销毁；已存在的是 LoadPrefabContents 出来的，要按配套 API 卸载
            if (exists) PrefabUtility.UnloadPrefabContents(contents);
            else Object.DestroyImmediate(contents);

            AssetDatabase.ImportAsset(AmmoPrefabPath, ImportAssetOptions.ForceUpdate);
        }

        private static void Rebuild(CrateSpec spec)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(spec.PrefabPath);
            var crate = contents.GetComponent<SupplyCrateBase>();
            if (crate == null)
            {
                Debug.LogError($"[SupplyCrateModelBuilder] {spec.PrefabPath} 上找不到 SupplyCrateBase。");
                PrefabUtility.UnloadPrefabContents(contents);
                return;
            }

            // 清掉旧的方块外观（Body / Band / CrossA / CrossB）
            for (int i = contents.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = contents.transform.GetChild(i);
                if (child.name == "Body" || child.name == "Band" || child.name.StartsWith("Cross"))
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            Material material = BuildModelMaterial(spec);
            Transform body = BuildBody(contents.transform, spec, material);

            var collider = contents.GetComponent<BoxCollider>();
            if (collider == null) collider = contents.AddComponent<BoxCollider>();
            FitCollider(contents.transform, collider);

            var so = new SerializedObject(crate);
            so.FindProperty("body").objectReferenceValue = body;
            so.FindProperty("glowRenderer").objectReferenceValue = body.GetComponent<MeshRenderer>();
            so.FindProperty("spinSpeed").floatValue = 0f;
            so.FindProperty("ringHeight").floatValue = spec.RingHeight;
            so.FindProperty("ringRadius").floatValue = spec.RingRadius;
            so.FindProperty("glowMin").floatValue = spec.GlowMin;
            so.FindProperty("glowMax").floatValue = spec.GlowMax;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(contents, spec.PrefabPath);
            PrefabUtility.UnloadPrefabContents(contents);
            AssetDatabase.ImportAsset(spec.PrefabPath, ImportAssetOptions.ForceUpdate);
        }

        /// <summary>复制模型自带的 Standard 材质，换成独立资产以便驱动自发光，不污染 FBX 子资产。</summary>
        private static Material BuildModelMaterial(CrateSpec spec)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(spec.ModelPath);
            var source = model != null ? model.GetComponentInChildren<MeshRenderer>() : null;
            if (source == null || source.sharedMaterial == null)
            {
                Debug.LogError($"[SupplyCrateModelBuilder] {spec.ModelPath} 找不到渲染器或材质。");
                return null;
            }

            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(spec.AtlasPath);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(spec.MaterialPath);

            if (material == null)
            {
                material = new Material(source.sharedMaterial);
                material.name = System.IO.Path.GetFileNameWithoutExtension(spec.MaterialPath);
                AssetDatabase.CreateAsset(material, spec.MaterialPath);
            }
            else
            {
                material.shader = source.sharedMaterial.shader;
                material.CopyPropertiesFromMaterial(source.sharedMaterial);
            }

            if (atlas != null) material.SetTexture("_MainTex", atlas);
            material.SetColor("_Color", Color.white);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Glossiness", 0.15f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", spec.MaterialEmission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// 用模型自带网格搭一个 Body：保留 FBX 根节点的 270° 旋转（Z-up → Y-up），
        /// 再按比例放大，让它比真实尺寸稍微醒目一点。
        /// </summary>
        private static Transform BuildBody(Transform parent, CrateSpec spec, Material material)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(spec.ModelPath);
            var sourceFilter = model != null ? model.GetComponentInChildren<MeshFilter>() : null;
            if (sourceFilter == null || sourceFilter.sharedMesh == null)
            {
                Debug.LogError($"[SupplyCrateModelBuilder] {spec.ModelPath} 找不到网格。");
                return null;
            }

            var bodyObject = new GameObject("Body");
            var body = bodyObject.transform;
            body.SetParent(parent, false);
            body.localPosition = Vector3.zero;
            body.localRotation = model.transform.localRotation;
            body.localScale = Vector3.one * spec.Scale;

            var filter = bodyObject.AddComponent<MeshFilter>();
            filter.sharedMesh = sourceFilter.sharedMesh;

            var renderer = bodyObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;

            return body;
        }

        /// <summary>按渲染包围盒拟合碰撞体（根节点在原点、无旋转，直接取世界 AABB 即可）。</summary>
        private static void FitCollider(Transform root, BoxCollider collider)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            collider.center = root.InverseTransformPoint(bounds.center);
            collider.size = bounds.size;
            collider.isTrigger = false;
        }
    }
}
