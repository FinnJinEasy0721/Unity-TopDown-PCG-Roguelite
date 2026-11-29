using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Environment
{
    /// <summary>
    /// 单栋程序化低多边形房屋。类型、层数、尺寸、破败度与招牌文字都可配置，
    /// 生成结果是一个合并网格（墙体/饰条/屋顶/门窗/涂鸦分 submesh）+ 独立招牌面片 + LOD1，
    /// 根节点挂一个整栋 BoxCollider、亮灯开关与遮挡淡出组件。
    /// 菜单：TopDown/建筑/...
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralBuilding : MonoBehaviour
    {
        public const string BodyLod0Name = "Body_LOD0";
        public const string BodyLod1Name = "Body_LOD1";
        public const string SignPrefix = "Sign_";

        [Header("类型")]
        [SerializeField] private BuildingKind kind = BuildingKind.Shop;
        [Tooltip("招牌名字表；留空时尝试从 Assets/Data/Buildings 加载默认表")]
        [SerializeField] private BuildingSignTable signTable;
        [Tooltip("打开时层数/破损/亮窗比例按类型预设与种子随机；关掉后用下面的手动值")]
        [SerializeField] private bool randomizeFromPreset = true;

        [Header("风格")]
        [Tooltip("跟随类型预设的默认风格（办公楼=现代，其余=经典）；关掉后用手动值")]
        [SerializeField] private bool usePresetStyle = true;
        [SerializeField] private BuildingStyle facadeStyle = BuildingStyle.Classic;

        [Header("手动参数（randomizeFromPreset 关闭时生效）")]
        [SerializeField, Min(1)] private int floors = 2;
        [SerializeField, Min(5f)] private float width = 11f;
        [SerializeField, Min(5f)] private float depth = 10f;
        [SerializeField, Min(3f)] private float firstFloorHeight = 4.2f;
        [SerializeField, Min(2.8f)] private float floorHeight = 3.6f;
        [SerializeField] private BuildingWallStyle wallStyle = BuildingWallStyle.Brick;
        [SerializeField] private Color wallTint = Color.white;
        [SerializeField] private Color trimTint = new Color(0.76f, 0.78f, 0.8f);
        [SerializeField] private BuildingRoofType roof = BuildingRoofType.Auto;
        [SerializeField] private BuildingSignStyle signStyle = BuildingSignStyle.Dark;
        [SerializeField, Range(0f, 1f)] private float damage = 0.25f;
        [SerializeField, Range(0f, 1f)] private float litRatio = 0.45f;

        [Header("附属件")]
        [SerializeField] private bool awning;
        [SerializeField] private bool rollerDoor;
        [SerializeField] private bool columns;
        [SerializeField] private bool fireEscape;
        [SerializeField] private bool outdoorStairs;
        [SerializeField] private bool balconies;
        [SerializeField] private bool standingSign;

        [Header("招牌")]
        [Tooltip("留空时从名字表按种子取一个")]
        [SerializeField] private string signText = "";

        [Header("亮灯")]
        [SerializeField] private bool lightsOn;

        [Header("生成")]
        [SerializeField] private int seed = 2026;
        [Tooltip("编辑期改参数后自动重建")]
        [SerializeField] private bool autoRebuild = true;
        [SerializeField] private bool generateCollider = true;
        [Tooltip("碰撞盒向内收多少米，减少子弹停在盒面（空气）里的感觉")]
        [SerializeField, Min(0f)] private float colliderInset = 0.15f;

        [Header("材质（自动填充，勿手改）")]
        [SerializeField] private Material wallMaterial;
        [SerializeField] private Material wallMaterialFade;
        [SerializeField] private Material trimMaterial;
        [SerializeField] private Material trimMaterialFade;
        [SerializeField] private Material roofMaterial;
        [SerializeField] private Material roofMaterialFade;
        [SerializeField] private Material openingsMaterial;
        [SerializeField] private Material openingsMaterialFade;
        [SerializeField] private Material graffitiMaterial;
        [SerializeField] private Material graffitiMaterialFade;
        [SerializeField] private Material signPanelMaterial;
        [SerializeField] private Material signPanelMaterialFade;

        [Header("现代材质（自动填充，勿手改）")]
        [SerializeField] private Material wallWhiteMaterial;
        [SerializeField] private Material wallWhiteMaterialFade;
        [SerializeField] private Material glassMaterial;
        [SerializeField] private Material glassMaterialFade;
        [SerializeField] private Material metalLightMaterial;
        [SerializeField] private Material metalLightMaterialFade;
        [SerializeField] private Material greeneryMaterial;
        [SerializeField] private Material greeneryMaterialFade;

        [SerializeField, HideInInspector] private BuildingWallStyle appliedWallStyle = (BuildingWallStyle)(-1);
        [SerializeField, HideInInspector] private BuildingStyle appliedStyle = (BuildingStyle)(-1);
        [SerializeField, HideInInspector] private BuildingSignStyle appliedSignStyle = (BuildingSignStyle)(-1);
        [SerializeField, HideInInspector] private List<Material> signMaterials = new List<Material>();
        [SerializeField, HideInInspector] private List<Material> signMaterialFades = new List<Material>();

        // 烘焙成预制体后 currentLayout 不序列化，这里存一份摘要供实例查询
        [SerializeField, HideInInspector] private int bakedFloors;
        [SerializeField, HideInInspector] private float bakedWidth;
        [SerializeField, HideInInspector] private float bakedDepth;
        [SerializeField, HideInInspector] private float bakedHeight;

        private LODGroup lodGroup;
        private MeshRenderer bodyLod0;
        private MeshRenderer bodyLod1;
        private BuildingWindowLights windowLights;
        private BuildingOcclusionFader fader;
        private BuildingLayout currentLayout;

        #region 对外属性

        public BuildingKind Kind => kind;
        public BuildingLayout CurrentLayout => currentLayout;
        public int Floors => currentLayout != null ? currentLayout.Floors : bakedFloors;
        public float FootprintWidth => currentLayout != null ? currentLayout.Width : bakedWidth;
        public float FootprintDepth => currentLayout != null ? currentLayout.Depth : bakedDepth;
        public float TotalHeight => currentLayout != null ? currentLayout.Height : bakedHeight;
        public bool LightsOn => lightsOn;
        public bool RandomizeFromPreset => randomizeFromPreset;
        public float Damage => currentLayout != null ? damage : damage;

        #endregion

        #region 对外接口

        /// <summary>街区生成用：一次设定类型/平面尺寸/种子/风格，层数保持预设随机。</summary>
        public void Configure(BuildingKind newKind, float newWidth, float newDepth, int newSeed,
            string newSignText = null, int newFloors = 0, BuildingStyle? style = null)
        {
            kind = newKind;
            width = Mathf.Max(5f, newWidth);
            depth = Mathf.Max(5f, newDepth);
            seed = newSeed;

            if (!string.IsNullOrWhiteSpace(newSignText)) signText = newSignText;

            if (style.HasValue)
            {
                usePresetStyle = false;
                facadeStyle = style.Value;
            }
            else
            {
                usePresetStyle = true;
            }

            if (newFloors > 0)
            {
                floors = Mathf.Clamp(newFloors, 1, 18);
                randomizeFromPreset = false;
            }
            else
            {
                randomizeFromPreset = true;
            }
        }

        public void SetKind(BuildingKind newKind)
        {
            if (kind == newKind) return;
            kind = newKind;
            RebuildIfAuto();
        }

        public void SetStyle(BuildingStyle style)
        {
            usePresetStyle = false;
            facadeStyle = style;
            RebuildIfAuto();
        }

        public void SetUsePresetStyle(bool value)
        {
            usePresetStyle = value;
            RebuildIfAuto();
        }

        public void SetFloors(int value)
        {
            floors = Mathf.Clamp(value, 1, 18);
            randomizeFromPreset = false;
            RebuildIfAuto();
        }

        public void SetSize(float newWidth, float newDepth)
        {
            width = Mathf.Max(5f, newWidth);
            depth = Mathf.Max(5f, newDepth);
            RebuildIfAuto();
        }

        public void SetDamage(float value)
        {
            damage = Mathf.Clamp01(value);
            randomizeFromPreset = false;
            RebuildIfAuto();
        }

        public void SetLitRatio(float value)
        {
            litRatio = Mathf.Clamp01(value);
            randomizeFromPreset = false;
            RebuildIfAuto();
        }

        public void SetSignText(string text)
        {
            signText = text ?? string.Empty;
            RebuildIfAuto();
        }

        public void SetSeed(int value)
        {
            seed = value;
            RebuildIfAuto();
        }

        public void SetLightsOn(bool on)
        {
            lightsOn = on;
            if (windowLights != null) windowLights.SetLightsOn(on);
        }

        [ContextMenu("建筑/换一个种子")]
        public void RandomizeSeed()
        {
            seed = Random.Range(1, 999999);
            RebuildIfAuto();
        }

        [ContextMenu("建筑/重建")]
        public void Rebuild()
        {
            // 预制体资产（不在场景里）不能重建：资产内禁止改父子关系、也不能销毁已持久化的 mesh
            if (!Application.isPlaying && !gameObject.scene.IsValid()) return;

#if UNITY_EDITOR
            // 场景里的预制体实例：网格来自预制体资产，重建会生成内嵌网格把场景撑大。
            // 这里只同步材质与灯光；要改结构请重新烘焙预制体。
            if (!Application.isPlaying && UnityEditor.PrefabUtility.IsPartOfPrefabInstance(gameObject)
                && !UnityEditor.PrefabUtility.IsPartOfPrefabAsset(gameObject))
            {
                EnsureStructure();

                // 只换招牌材质，不重建网格：改了 signText / 名字表后名字能立刻生效，
                // 又不会把网格内嵌进场景。
                RefreshSignMaterials();
                return;
            }
#endif

            BuildingRequest request = BuildRequest();

            currentLayout = BuildingLayoutBuilder.Build(request);
            EnsureMaterials(request);
            EnsureStructure();

            ApplyBodyMeshes(request);
            BuildSigns(request);
            ConfigureLodGroup();
            ConfigureCollider();
            ApplyRendererState();

            bakedFloors = currentLayout.Floors;
            bakedWidth = currentLayout.Width;
            bakedDepth = currentLayout.Depth;
            bakedHeight = currentLayout.Height;

            // 预设随机出来的层数写回字段，预制体实例在 Inspector 里也能看到真实层数
            if (randomizeFromPreset) floors = currentLayout.Floors;
        }

        #endregion

        #region 参数合成

        private BuildingRequest BuildRequest()
        {
            BuildingPreset preset = BuildingPresets.Get(kind);
            BuildingStyle style = usePresetStyle ? preset.defaultStyle : facadeStyle;

            var request = new BuildingRequest
            {
                kind = kind,
                style = style,
                width = Mathf.Max(5f, width),
                depth = Mathf.Max(5f, depth),
                seed = seed,
                signStyle = style == BuildingStyle.Modern ? BuildingSignStyle.Modern : signStyle,
                signText = signText,
            };

            if (randomizeFromPreset)
            {
                var rng = new System.Random(seed * 31 + 7);

                int minFloors = style == BuildingStyle.Modern ? preset.modernMinFloors : preset.minFloors;
                int maxFloors = style == BuildingStyle.Modern ? preset.modernMaxFloors : preset.maxFloors;

                request.floors = Mathf.Clamp(
                    minFloors + rng.Next(Mathf.Max(1, maxFloors - minFloors + 1)), 1, 18);
                request.width = Range(rng, preset.minWidth, preset.maxWidth);
                request.depth = Range(rng, preset.minDepth, preset.maxDepth);
                request.firstFloorHeight = style == BuildingStyle.Modern
                    ? Mathf.Max(preset.firstFloorHeight, 4.8f)
                    : preset.firstFloorHeight;
                request.floorHeight = style == BuildingStyle.Modern
                    ? Mathf.Max(preset.floorHeight, 4f)
                    : preset.floorHeight;
                request.wallStyle = preset.wallStyle;
                request.wallTint = style == BuildingStyle.Modern
                    ? new Color(0.97f, 0.97f, 0.97f, 1f)
                    : preset.wallTint;
                request.trimTint = style == BuildingStyle.Modern
                    ? new Color(0.76f, 0.78f, 0.8f, 1f)
                    : preset.trimTint;
                request.roof = roof == BuildingRoofType.Auto ? preset.roofType : roof;
                request.pitchedRoofChance = preset.pitchedRoofChance;
                request.damage = preset.defaultDamage;
                request.litRatio = preset.defaultLitRatio;
                request.awning = preset.awning;
                request.rollerDoor = preset.rollerDoor;
                request.columns = preset.columns;
                request.fireEscape = preset.fireEscape;
                request.outdoorStairs = preset.outdoorStairs;
                request.balconies = preset.balconies;
                request.standingSign = preset.standingSign;
            }
            else
            {
                request.floors = Mathf.Clamp(floors, 1, 18);
                request.firstFloorHeight = Mathf.Max(3f, firstFloorHeight);
                request.floorHeight = Mathf.Max(2.8f, floorHeight);
                request.wallStyle = wallStyle;
                request.wallTint = style == BuildingStyle.Modern
                    ? new Color(0.97f, 0.97f, 0.97f, 1f)
                    : wallTint;
                request.trimTint = style == BuildingStyle.Modern
                    ? new Color(0.76f, 0.78f, 0.8f, 1f)
                    : trimTint;
                request.roof = roof;
                request.pitchedRoofChance = 0.5f;
                request.damage = Mathf.Clamp01(damage);
                request.litRatio = Mathf.Clamp01(litRatio);
                request.awning = awning;
                request.rollerDoor = rollerDoor;
                request.columns = columns;
                request.fireEscape = fireEscape;
                request.outdoorStairs = outdoorStairs;
                request.balconies = balconies;
                request.standingSign = standingSign;
            }

            if (string.IsNullOrWhiteSpace(request.signText))
            {
                BuildingSignTable table = ResolveSignTable();
                if (table != null) request.signText = table.Pick(kind, seed);
            }

            return request;
        }

        private BuildingSignTable ResolveSignTable()
        {
            if (signTable != null) return signTable;

#if UNITY_EDITOR
            signTable = UnityEditor.AssetDatabase.LoadAssetAtPath<BuildingSignTable>(
                $"{BuildingAssetPaths.DataFolder}/BuildingSignTable.asset");
#endif
            return signTable;
        }

        private static float Range(System.Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }

        #endregion

        #region 结构

        private void EnsureStructure()
        {
            lodGroup = GetComponent<LODGroup>();
            if (lodGroup == null) lodGroup = gameObject.AddComponent<LODGroup>();

            bodyLod0 = EnsureBodyRenderer(BodyLod0Name);
            bodyLod1 = EnsureBodyRenderer(BodyLod1Name);

            windowLights = GetComponent<BuildingWindowLights>();
            if (windowLights == null) windowLights = gameObject.AddComponent<BuildingWindowLights>();

            fader = GetComponent<BuildingOcclusionFader>();
            if (fader == null) fader = gameObject.AddComponent<BuildingOcclusionFader>();
        }

        private MeshRenderer EnsureBodyRenderer(string childName)
        {
            Transform child = transform.Find(childName);
            if (child == null)
            {
                var go = new GameObject(childName);
                go.transform.SetParent(transform, false);
                child = go.transform;
            }

            MeshFilter filter = child.GetComponent<MeshFilter>();
            if (filter == null) filter = child.gameObject.AddComponent<MeshFilter>();

            MeshRenderer renderer = child.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = child.gameObject.AddComponent<MeshRenderer>();

            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
            return renderer;
        }

        private void ApplyBodyMeshes(in BuildingRequest request)
        {
            Mesh bodyMesh = BuildingMeshBuilder.BuildBody(currentLayout, $"{name}_Body");
            ReplaceMesh(bodyLod0, bodyMesh);
            bodyLod0.sharedMaterials = BuildBodyMaterials(false);

            Mesh lod1Mesh = BuildingMeshBuilder.BuildLod1(currentLayout, request.wallTint, $"{name}_LOD1");
            ReplaceMesh(bodyLod1, lod1Mesh);
            bodyLod1.sharedMaterials = BuildLod1Materials();
        }

        private void ReplaceMesh(MeshRenderer renderer, Mesh mesh)
        {
            if (renderer == null) return;

            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (filter == null) filter = renderer.gameObject.AddComponent<MeshFilter>();

            Mesh previous = filter.sharedMesh;
            filter.sharedMesh = mesh;

            if (previous != null && previous != mesh) DestroySafely(previous);
        }

        private Material[] BuildBodyMaterials(bool fade)
        {
            bool modern = appliedStyle == BuildingStyle.Modern;

            return new[]
            {
                modern
                    ? (fade ? wallWhiteMaterialFade : wallWhiteMaterial)
                    : (fade ? wallMaterialFade : wallMaterial),
                modern
                    ? (fade ? metalLightMaterialFade : metalLightMaterial)
                    : (fade ? trimMaterialFade : trimMaterial),
                fade ? roofMaterialFade : roofMaterial,
                fade ? openingsMaterialFade : openingsMaterial,
                fade ? graffitiMaterialFade : graffitiMaterial,
                modern
                    ? (fade ? glassMaterialFade : glassMaterial)
                    : (fade ? openingsMaterialFade : openingsMaterial),
                modern
                    ? (fade ? greeneryMaterialFade : greeneryMaterial)
                    : (fade ? trimMaterialFade : trimMaterial),
            };
        }

        private Material[] BuildLod1Materials()
        {
            Material fallback = appliedStyle == BuildingStyle.Modern ? wallWhiteMaterial : wallMaterial;
            var materials = new Material[7];
            for (int i = 0; i < materials.Length; i++) materials[i] = fallback;
            return materials;
        }

        private void ConfigureLodGroup()
        {
            if (lodGroup == null) return;

            var lod0 = new List<Renderer> { bodyLod0 };
            for (int i = 0; i < signMaterials.Count; i++)
            {
                Transform sign = transform.Find($"{SignPrefix}{i:00}");
                MeshRenderer renderer = sign != null ? sign.GetComponent<MeshRenderer>() : null;
                if (renderer != null) lod0.Add(renderer);
            }

            var lod1 = new List<Renderer> { bodyLod1 };

            lodGroup.SetLODs(new[]
            {
                new LOD(0.12f, lod0.ToArray()),
                new LOD(0.03f, lod1.ToArray()),
            });
            lodGroup.RecalculateBounds();
        }

        private void ConfigureCollider()
        {
            BoxCollider collider = GetComponent<BoxCollider>();

            if (!generateCollider)
            {
                if (collider != null) DestroySafely(collider);
                return;
            }

            if (collider == null) collider = gameObject.AddComponent<BoxCollider>();

            float inset = Mathf.Max(0f, colliderInset);
            float roofHeight = currentLayout.PitchedRoof
                ? Mathf.Max(0.6f, currentLayout.Depth * 0.18f)
                : 0.7f;

            float totalHeight = currentLayout.Height + roofHeight;
            collider.center = new Vector3(0f, totalHeight * 0.5f, 0f);
            collider.size = new Vector3(
                Mathf.Max(0.5f, currentLayout.Width - inset * 2f),
                totalHeight,
                Mathf.Max(0.5f, currentLayout.Depth - inset * 2f));
        }

        private void ApplyRendererState()
        {
            if (bodyLod0 == null) bodyLod0 = transform.Find(BodyLod0Name)?.GetComponent<MeshRenderer>();
            if (bodyLod1 == null) bodyLod1 = transform.Find(BodyLod1Name)?.GetComponent<MeshRenderer>();
            if (windowLights == null) windowLights = GetComponent<BuildingWindowLights>();
            if (fader == null) fader = GetComponent<BuildingOcclusionFader>();

            Material[] opaqueBody = BuildBodyMaterials(false);
            Material[] fadeBody = BuildBodyMaterials(true);
            Material[] lod1Materials = BuildLod1Materials();

            if (bodyLod0 != null) bodyLod0.sharedMaterials = opaqueBody;
            if (bodyLod1 != null) bodyLod1.sharedMaterials = lod1Materials;

            var states = new List<BuildingOcclusionFader.RendererState>();
            if (bodyLod0 != null)
            {
                states.Add(new BuildingOcclusionFader.RendererState
                {
                    renderer = bodyLod0,
                    opaque = opaqueBody,
                    fade = fadeBody,
                });
            }

            if (bodyLod1 != null)
            {
                states.Add(new BuildingOcclusionFader.RendererState
                {
                    renderer = bodyLod1,
                    opaque = lod1Materials,
                    fade = lod1Materials,
                });
            }

            for (int i = 0; i < signMaterials.Count; i++)
            {
                Transform sign = transform.Find($"{SignPrefix}{i:00}");
                MeshRenderer renderer = sign != null ? sign.GetComponent<MeshRenderer>() : null;
                if (renderer == null) continue;

                Material opaque = signMaterials[i];
                Material fade = i < signMaterialFades.Count && signMaterialFades[i] != null
                    ? signMaterialFades[i]
                    : opaque;

                states.Add(new BuildingOcclusionFader.RendererState
                {
                    renderer = renderer,
                    opaque = new[] { opaque },
                    fade = new[] { fade },
                });
            }

            if (fader != null) fader.Configure(states);
            if (windowLights != null)
            {
                windowLights.Configure(bodyLod0);
                windowLights.SetLightsOn(lightsOn);
            }
        }

        #endregion

        #region 招牌

        private void BuildSigns(in BuildingRequest request)
        {
            ClearSigns();
            signMaterials.Clear();
            signMaterialFades.Clear();

            for (int i = 0; i < currentLayout.Signs.Count; i++)
            {
                LayoutSign sign = currentLayout.Signs[i];
                string signName = $"{SignPrefix}{i:00}";

                var go = new GameObject(signName);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = sign.center;

                Vector3 normal = Vector3.Cross(sign.right, sign.up).normalized;
                Quaternion rotation = Quaternion.LookRotation(normal, sign.up);
                if (Mathf.Abs(sign.tilt) > 0.01f) rotation *= Quaternion.Euler(sign.tilt, 0f, 0f);
                go.transform.localRotation = rotation;
                go.transform.localScale = Vector3.one;

                MeshFilter filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = BuildingMeshBuilder.BuildSignQuad(sign.width, sign.height, $"{name}_{signName}");

                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                Material material = ResolveSignMaterial(sign);
                Material fade = ResolveSignMaterialFade(material);
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                signMaterials.Add(material);
                signMaterialFades.Add(fade);
            }
        }

        /// <summary>
        /// 只重新烘焙并替换招牌材质（不动 mesh、不改层级），用于修改 signText 或名字表后即时生效。
        /// 招牌数量/尺寸变化仍需要完整重建或重新烘焙预制体。
        /// </summary>
        [ContextMenu("建筑/只刷新招牌文字")]
        public void RefreshSignMaterials()
        {
            if (!Application.isPlaying && !gameObject.scene.IsValid()) return;

            BuildingRequest request = BuildRequest();
            currentLayout = BuildingLayoutBuilder.Build(request);

            int count = Mathf.Min(currentLayout.Signs.Count, CountSignChildren());
            for (int i = 0; i < count; i++)
            {
                Transform signTransform = transform.Find($"{SignPrefix}{i:00}");
                MeshRenderer renderer = signTransform != null ? signTransform.GetComponent<MeshRenderer>() : null;
                if (renderer == null) continue;

                LayoutSign layoutSign = currentLayout.Signs[i];
                Material material = ResolveSignMaterial(layoutSign);
                Material fade = ResolveSignMaterialFade(material);

                renderer.sharedMaterial = material;
                if (i < signMaterials.Count) signMaterials[i] = material;
                else signMaterials.Add(material);

                if (i < signMaterialFades.Count) signMaterialFades[i] = fade;
                else signMaterialFades.Add(fade);
            }

            bakedFloors = currentLayout.Floors;
            bakedWidth = currentLayout.Width;
            bakedDepth = currentLayout.Depth;
            bakedHeight = currentLayout.Height;

            ApplyRendererState();
        }

        private int CountSignChildren()
        {
            int count = 0;
            for (int i = 0; i < transform.childCount; i++)
            {
                if (transform.GetChild(i).name.StartsWith(SignPrefix, System.StringComparison.Ordinal)) count++;
            }

            return count;
        }

        private Material ResolveSignMaterial(in LayoutSign sign)
        {
#if UNITY_EDITOR
            BuildingSignTable table = ResolveSignTable();
            TMP_FontAsset font = table != null ? table.signFont : null;
            Color color = table != null ? table.textColor : new Color(0.96f, 0.95f, 0.92f, 1f);

            Material baked = BuildingSignBaker.Bake(
                sign.text, sign.style, sign.width, sign.height, font, color);
            if (baked != null) return baked;
#endif
            return signPanelMaterial != null ? signPanelMaterial : openingsMaterial;
        }

        private Material ResolveSignMaterialFade(Material material)
        {
            if (material == null) return null;

#if UNITY_EDITOR
            if (!material.name.EndsWith("_Fade", System.StringComparison.Ordinal))
            {
                Material fade = LoadMaterial(material.name + "_Fade");
                if (fade != null) return fade;
            }
#endif
            return material;
        }

        private void ClearSigns()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (!child.name.StartsWith(SignPrefix, System.StringComparison.Ordinal)) continue;

                MeshFilter filter = child.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null) DestroySafely(filter.sharedMesh);

                DestroySafely(child.gameObject);
            }
        }

        #endregion

        #region 材质

        private void EnsureMaterials(in BuildingRequest request)
        {
#if UNITY_EDITOR
            appliedStyle = request.style;
            bool modern = request.style == BuildingStyle.Modern;

            if (modern)
            {
                if (wallWhiteMaterial == null)
                {
                    wallWhiteMaterial = LoadMaterial(BuildingAssetPaths.WallWhite);
                    wallWhiteMaterialFade = LoadMaterial(BuildingAssetPaths.WallWhite + "_Fade");
                }

                if (metalLightMaterial == null)
                {
                    metalLightMaterial = LoadMaterial(BuildingAssetPaths.MetalLight);
                    metalLightMaterialFade = LoadMaterial(BuildingAssetPaths.MetalLight + "_Fade");
                }

                if (glassMaterial == null)
                {
                    glassMaterial = LoadMaterial(BuildingAssetPaths.FacadeGlass);
                    glassMaterialFade = LoadMaterial(BuildingAssetPaths.FacadeGlass + "_Fade");
                }

                if (greeneryMaterial == null)
                {
                    greeneryMaterial = LoadMaterial(BuildingAssetPaths.Greenery);
                    greeneryMaterialFade = LoadMaterial(BuildingAssetPaths.Greenery + "_Fade");
                }
            }
            else if (wallMaterial == null || appliedWallStyle != request.wallStyle)
            {
                string wallName = BuildingAssetPaths.WallMaterialName(request.wallStyle);
                wallMaterial = LoadMaterial(wallName);
                wallMaterialFade = LoadMaterial(wallName + "_Fade");
                appliedWallStyle = request.wallStyle;
            }

            if (trimMaterial == null)
            {
                trimMaterial = LoadMaterial(BuildingAssetPaths.Metal);
                trimMaterialFade = LoadMaterial(BuildingAssetPaths.Metal + "_Fade");
            }

            if (roofMaterial == null)
            {
                roofMaterial = LoadMaterial(BuildingAssetPaths.Roof);
                roofMaterialFade = LoadMaterial(BuildingAssetPaths.Roof + "_Fade");
            }

            if (openingsMaterial == null)
            {
                openingsMaterial = LoadMaterial(BuildingAssetPaths.Openings);
                openingsMaterialFade = LoadMaterial(BuildingAssetPaths.Openings + "_Fade");
            }

            if (graffitiMaterial == null)
            {
                graffitiMaterial = LoadMaterial(BuildingAssetPaths.Graffiti);
                graffitiMaterialFade = LoadMaterial(BuildingAssetPaths.Graffiti + "_Fade");
            }

            if (signPanelMaterial == null || appliedSignStyle != request.signStyle)
            {
                string panelName = BuildingAssetPaths.SignPanelName(request.signStyle);
                signPanelMaterial = LoadMaterial(panelName);
                signPanelMaterialFade = LoadMaterial(panelName + "_Fade");
                appliedSignStyle = request.signStyle;
            }
#endif
        }

        private static Material LoadMaterial(string assetName)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                $"{BuildingAssetPaths.MaterialFolder}/{assetName}.mat");
#else
            return null;
#endif
        }

        #endregion

        #region 生命周期

        private void Reset()
        {
            seed = Random.Range(1, 999999);
            ApplyPresetDefaultsToFields();

#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null) Rebuild();
            };
#endif
        }

        private void ApplyPresetDefaultsToFields()
        {
            BuildingPreset preset = BuildingPresets.Get(kind);
            floors = Mathf.Clamp((preset.minFloors + preset.maxFloors) / 2, 1, 18);
            width = (preset.minWidth + preset.maxWidth) * 0.5f;
            depth = (preset.minDepth + preset.maxDepth) * 0.5f;
            firstFloorHeight = preset.firstFloorHeight;
            floorHeight = preset.floorHeight;
            wallStyle = preset.wallStyle;
            wallTint = preset.wallTint;
            trimTint = preset.trimTint;
            roof = BuildingRoofType.Auto;
            facadeStyle = preset.defaultStyle;
            usePresetStyle = true;
            damage = preset.defaultDamage;
            litRatio = preset.defaultLitRatio;
            awning = preset.awning;
            rollerDoor = preset.rollerDoor;
            columns = preset.columns;
            fireEscape = preset.fireEscape;
            outdoorStairs = preset.outdoorStairs;
            balconies = preset.balconies;
            standingSign = preset.standingSign;
        }

        private void OnEnable()
        {
            ApplyRendererState();
        }

        private void OnValidate()
        {
#if UNITY_EDITOR
            if (Application.isPlaying) return;
            if (!gameObject.scene.IsValid()) return;

            UnityEditor.EditorApplication.delayCall -= DelayedRebuild;
            UnityEditor.EditorApplication.delayCall += DelayedRebuild;
#endif
        }

        private void RebuildIfAuto()
        {
            if (!autoRebuild) return;
            Rebuild();
        }

#if UNITY_EDITOR
        private void DelayedRebuild()
        {
            if (this == null || !autoRebuild || Application.isPlaying) return;
            if (!gameObject.scene.IsValid()) return;

            UnityEditor.EditorUtility.SetDirty(this);
            Rebuild();
        }
#endif

        private static void DestroySafely(Object target)
        {
            if (target == null) return;

#if UNITY_EDITOR
            // 已持久化的资产（烘焙后的 mesh、预制体资产内的对象）不能 DestroyImmediate
            if (!Application.isPlaying && UnityEditor.AssetDatabase.Contains(target)) return;
#endif

            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        #endregion
    }
}
