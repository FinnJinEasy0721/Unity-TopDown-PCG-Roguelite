using System;
using System.Collections.Generic;
using TopDown.Gameplay;
using TopDown.Zombie;
using UnityEditor;
using UnityEngine;

namespace TopDown.Zombie.EditorTools
{
    /// <summary>
    /// 丧尸属性可视化配置器：左侧列出工程里所有 <see cref="ZombieDefinition"/>，
    /// 右侧分组编辑名字、生命、移速、奔跑、攻击、感知与外观，修改实时写回资产（可撤销）。
    /// 底部按场景里 GameModeDirector 的难度曲线预览无尽模式各波的血量 / 速度 / 奔跑概率。
    /// </summary>
    public sealed class ZombieTunerWindow : EditorWindow
    {
        private const int PreviewWaveCount = 30;
        private const int PreviewTextureWidth = 420;
        private const int PreviewTextureHeight = 168;

        private readonly List<ZombieDefinition> definitions = new List<ZombieDefinition>();

        private ZombieDefinition selected;
        private SerializedObject serialized;
        private int page;
        private string[] definitionLabels = Array.Empty<string>();

        private static readonly string[] PageNames =
        {
            "基础", "生命", "移动", "感知", "攻击", "巡逻", "外观", "无尽预览",
        };

        private Texture2D previewTexture;
        private int previewHash = int.MinValue;

        // 曲线参数：优先读场景里的 GameModeDirector，读不到就退回代码默认值
        private float healthGrowth = 0.08f;
        private float speedGrowth = 0.04f;
        private float maxMultiplier = 2f;
        private float runChanceGrowth = 0.02f;
        private float maxRunChance = 0.75f;
        private bool curveFromDirector;

        [MenuItem("TopDown/丧尸/丧尸属性配置器")]
        private static void Open()
        {
            var window = GetWindow<ZombieTunerWindow>();
            window.titleContent = new GUIContent("丧尸属性配置器");
            window.minSize = new Vector2(720f, 560f);
            window.Show();
        }

        private void OnEnable()
        {
            RefreshDefinitions();
            RefreshCurveParameters();
        }

        private void OnFocus()
        {
            RefreshCurveParameters();
            Repaint();
        }

        private void OnDisable()
        {
            DestroyPreviewTexture();
            if (selected != null) AssetDatabase.SaveAssets();
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Repaint)
            {
                // 团结引擎的 EditorWindow 在部分情况下不会完整清屏，旧帧会叠在新帧上；
                // 这里主动铺一层背景，保证每次重绘都是干净的。
                EditorGUI.DrawRect(
                    new Rect(0f, 0f, position.width, position.height),
                    new Color(0.16f, 0.16f, 0.16f, 1f));
            }

            EnsureBinding();
            serialized?.Update();

            DrawToolbar();

            if (selected == null || serialized == null)
            {
                EditorGUILayout.HelpBox("工程里还没有丧尸定义，点上方「新建定义」创建一份。", MessageType.Info);
                return;
            }

            page = GUILayout.Toolbar(page, PageNames);
            GUILayout.Space(8f);

            DrawCurrentPage();

            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField(
                "修改会立即写入资产（可撤销），仍需保存场景 / 资产。",
                EditorStyles.miniLabel);

            if (serialized != null && serialized.ApplyModifiedProperties())
            {
                EditorUtility.SetDirty(selected);
            }
        }

        /// <summary>资产被删除或脚本重编译后，窗口里的 SerializedObject 会失效，这里负责重建。</summary>
        private void EnsureBinding()
        {
            if (serialized != null && serialized.targetObject == null) Select(null);

            if (selected == null)
            {
                RefreshDefinitions();
                return;
            }

            if (serialized == null) Bind(selected);
        }

        // ───────────────────────── 工具栏 ─────────────────────────

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(52f)))
                {
                    RefreshDefinitions();
                }

                if (GUILayout.Button("新建", EditorStyles.toolbarButton, GUILayout.Width(52f)))
                {
                    // 资产创建会触发重导入与 OnValidate，放到 GUI 事件之外执行
                    EditorApplication.delayCall += CreateDefinition;
                }

                using (new EditorGUI.DisabledScope(selected == null))
                {
                    if (GUILayout.Button("复制", EditorStyles.toolbarButton, GUILayout.Width(52f)))
                    {
                        EditorApplication.delayCall += DuplicateDefinition;
                    }

                    if (GUILayout.Button("定位", EditorStyles.toolbarButton, GUILayout.Width(52f)))
                    {
                        Selection.activeObject = selected;
                        EditorGUIUtility.PingObject(selected);
                    }
                }

                if (GUILayout.Button("保存", EditorStyles.toolbarButton, GUILayout.Width(52f)))
                {
                    AssetDatabase.SaveAssets();
                }

                GUILayout.FlexibleSpace();
                GUILayout.Label($"共 {definitions.Count} 份定义", EditorStyles.miniLabel);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (definitionLabels.Length != definitions.Count) RebuildDefinitionLabels();

                using (new EditorGUI.DisabledScope(definitions.Count == 0))
                {
                    int current = definitions.IndexOf(selected);
                    int picked = EditorGUILayout.Popup(
                        new GUIContent("丧尸定义", "选择要编辑的 ZombieDefinition 资产"),
                        current,
                        definitionLabels);

                    if (picked != current && picked >= 0 && picked < definitions.Count)
                    {
                        Select(definitions[picked]);
                    }
                }
            }
        }

        private void RebuildDefinitionLabels()
        {
            definitionLabels = new string[definitions.Count];
            for (int i = 0; i < definitions.Count; i++)
            {
                definitionLabels[i] = definitions[i].DisplayName;
            }
        }

        // ───────────────────────── 分页内容 ─────────────────────────

        private void DrawCurrentPage()
        {
            switch (page)
            {
                case 0:
                    DrawIdentity();
                    break;

                case 1:
                    DrawField("maxHealth", "基础生命值", "丧尸刚出生时的最大生命值（无尽模式会按波次乘血量倍率）");
                    DrawField("attackDamage", "攻击力", "每次挥击对玩家造成的伤害");
                    DrawDerivedAttack();
                    break;

                case 2:
                    DrawField("walkSpeed", "基础移速（巡逻）", "巡逻时使用的速度");
                    DrawField("chaseSpeed", "追击速度", "发现玩家但未奔跑时使用的速度");
                    DrawField("runSpeed", "奔跑速度", "进入追击时掷中奔跑概率后使用的速度，默认是追击速度的两倍");
                    DrawField("turnSpeedDegreesPerSecond", "转身速度（度/秒）");
                    DrawDerivedMovement();
                    break;

                case 3:
                    DrawField("aggroRange", "发现玩家范围", "水平距离小于该值时进入追击");
                    DrawField("loseAggroRange", "放弃追击范围", "超过该距离丢目标回到待机");
                    DrawField("runChance", "奔跑概率", "每次发现玩家进入追击时掷一次骰子，整段追击保持");
                    break;

                case 4:
                    DrawField("attackRange", "攻击距离", "伸手能够到玩家的距离");
                    DrawField("attackWindupSeconds", "抬手时间（秒）", "抬手到挥出的时间");
                    DrawField("attackIntervalSeconds", "攻击间隔（秒）", "两次攻击之间的最小冷却");
                    DrawDerivedAttack();
                    break;

                case 5:
                    DrawField("patrolRadius", "巡逻半径（米）");
                    DrawField("idleSeconds", "发呆时间（秒）");
                    break;

                case 6:
                    DrawField("bodyScale", "体型缩放");
                    DrawField("tint", "皮肤染色");
                    DrawField("healthBarHeight", "血条高度（米）");
                    break;

                default:
                    DrawWavePreview();
                    break;
            }
        }

        private void DrawIdentity()
        {
            EditorGUILayout.Space(6f);
            DrawField("displayName", "丧尸名字", "列表与调试信息里显示的名字；资产文件名不会跟着变");

            EditorGUILayout.LabelField("资产路径", AssetDatabase.GetAssetPath(selected), EditorStyles.miniLabel);
        }

        private void DrawField(string propertyName, string label, string tooltip = null)
        {
            SerializedProperty property = serialized?.FindProperty(propertyName);
            if (property == null)
            {
                EditorGUILayout.HelpBox($"ZombieDefinition 上缺少字段 {propertyName}", MessageType.Error);
                return;
            }

            EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip), true);
        }

        private void DrawDerivedMovement()
        {
            if (selected.ChaseSpeed <= 0.001f)
            {
                EditorGUILayout.HelpBox("追击速度为 0，丧尸无法接近玩家。", MessageType.Warning);
                return;
            }

            float runRatio = selected.RunSpeed / selected.ChaseSpeed;
            EditorGUILayout.LabelField(
                $"奔跑 / 追击 = {runRatio:0.00}×（奔跑 {selected.RunSpeed:0.00} m/s）",
                EditorStyles.miniLabel);
        }

        private void DrawDerivedAttack()
        {
            float dps = selected.AttackIntervalSeconds > 0.001f
                ? selected.AttackDamage / selected.AttackIntervalSeconds
                : 0f;
            float hitsPerMinute = selected.AttackIntervalSeconds > 0.001f
                ? 60f / selected.AttackIntervalSeconds
                : 0f;

            EditorGUILayout.LabelField(
                $"理论 DPS {dps:0.0} · 每分钟最多 {hitsPerMinute:0} 次挥击",
                EditorStyles.miniLabel);

            if (selected.AttackRange >= selected.AggroRange)
            {
                EditorGUILayout.HelpBox("攻击距离不小于发现范围，发现即进入攻击距离。", MessageType.Warning);
            }
        }

        // ───────────────────────── 无尽曲线预览 ─────────────────────────

        private void DrawWavePreview()
        {
            EditorGUILayout.LabelField(
                curveFromDirector
                    ? "曲线取自场景里的 GameModeDirector"
                    : "场景里没有 GameModeDirector，使用默认成长参数",
                EditorStyles.miniLabel);

            float baseRunChance = selected.RunChance;
            EnsurePreviewTexture(baseRunChance);

            Rect rect = GUILayoutUtility.GetRect(
                0f, PreviewTextureHeight, GUILayout.ExpandWidth(true));

            if (previewTexture != null)
            {
                GUI.DrawTexture(rect, previewTexture, ScaleMode.StretchToFill, false);
            }

            DrawPreviewAxis(rect);
            DrawPreviewLegend();
        }

        private void DrawPreviewAxis(Rect rect)
        {
            var mini = new GUIStyle(EditorStyles.miniLabel);
            mini.normal.textColor = new Color(1f, 1f, 1f, 0.55f);

            GUI.Label(new Rect(rect.x + 4f, rect.y + 1f, 60f, 16f), "上限", mini);
            GUI.Label(new Rect(rect.x + 4f, rect.yMax - 16f, 60f, 16f), "0", mini);

            for (int wave = 1; wave <= PreviewWaveCount; wave += 10)
            {
                float t = (wave - 1f) / (PreviewWaveCount - 1f);
                GUI.Label(
                    new Rect(rect.x + rect.width * t - 10f, rect.yMax - 16f, 44f, 16f),
                    wave.ToString(),
                    mini);
            }
        }

        private void DrawPreviewLegend()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                LegendItem("血量/上限", new Color(88f / 255f, 148f / 255f, 1f));
                LegendItem("速度/上限", new Color(78f / 255f, 224f / 255f, 210f / 255f));
                LegendItem("奔跑概率", new Color(232f / 255f, 88f / 255f, 72f / 255f));
            }

            EditorGUILayout.LabelField(
                $"奔跑概率：基础 {selected.RunChance:P0} → 第 {PreviewWaveCount} 波 " +
                $"{RunChanceAt(PreviewWaveCount, selected.RunChance):P0}（上限 {maxRunChance:P0}）",
                EditorStyles.miniLabel);
        }

        private static void LegendItem(string text, Color color)
        {
            var style = new GUIStyle(EditorStyles.miniLabel);
            style.normal.textColor = color;
            GUILayout.Label($"■ {text}", style, GUILayout.Width(96f));
        }

        private float HealthMultiplierAt(float wave)
        {
            return Mathf.Min(maxMultiplier, 1f + healthGrowth * (wave - 1f));
        }

        private float SpeedMultiplierAt(float wave)
        {
            return Mathf.Min(maxMultiplier, 1f + speedGrowth * (wave - 1f));
        }

        private float RunChanceAt(float wave, float baseRunChance)
        {
            return Mathf.Clamp01(Mathf.Min(maxRunChance, baseRunChance + runChanceGrowth * (wave - 1f)));
        }

        private void EnsurePreviewTexture(float baseRunChance)
        {
            int hash = ComputePreviewHash(baseRunChance);
            if (previewTexture != null && hash == previewHash) return;

            DestroyPreviewTexture();

            previewTexture = new Texture2D(
                PreviewTextureWidth, PreviewTextureHeight, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            var pixels = new Color32[PreviewTextureWidth * PreviewTextureHeight];
            var background = new Color32(16, 19, 22, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = background;

            var grid = new Color32(255, 255, 255, 22);
            for (int wave = 5; wave < PreviewWaveCount; wave += 5)
            {
                DrawVerticalLine(pixels, WaveToX(wave), grid);
            }

            for (int i = 1; i <= 3; i++)
            {
                DrawHorizontalLine(pixels, PreviewTextureHeight * i / 4, grid);
            }

            float normalizedMax = Mathf.Max(0.01f, maxMultiplier);
            PlotCurve(pixels, wave => HealthMultiplierAt(wave) / normalizedMax,
                new Color32(88, 148, 255, 255));
            PlotCurve(pixels, wave => SpeedMultiplierAt(wave) / normalizedMax,
                new Color32(78, 224, 210, 255));
            PlotCurve(pixels, wave => RunChanceAt(wave, baseRunChance),
                new Color32(232, 88, 72, 255));

            previewTexture.SetPixels32(pixels);
            previewTexture.Apply(false, false);
            previewHash = hash;
        }

        private int WaveToX(float wave)
        {
            float t = Mathf.Clamp01((wave - 1f) / (PreviewWaveCount - 1f));
            return Mathf.Clamp(Mathf.RoundToInt(t * (PreviewTextureWidth - 1)), 0, PreviewTextureWidth - 1);
        }

        private void PlotCurve(Color32[] pixels, Func<float, float> valueAt, Color32 color)
        {
            for (int x = 0; x < PreviewTextureWidth; x++)
            {
                float wave = 1f + (PreviewWaveCount - 1f) * x / (PreviewTextureWidth - 1f);
                float value = Mathf.Clamp01(valueAt(wave));
                int y = Mathf.Clamp(Mathf.RoundToInt(value * (PreviewTextureHeight - 1)), 0,
                    PreviewTextureHeight - 1);

                for (int offset = -1; offset <= 1; offset++)
                {
                    int py = y + offset;
                    if (py < 0 || py >= PreviewTextureHeight) continue;
                    pixels[py * PreviewTextureWidth + x] = color;
                }
            }
        }

        private static void DrawVerticalLine(Color32[] pixels, int x, Color32 color)
        {
            for (int y = 0; y < PreviewTextureHeight; y++)
            {
                pixels[y * PreviewTextureWidth + x] = color;
            }
        }

        private static void DrawHorizontalLine(Color32[] pixels, int y, Color32 color)
        {
            if (y < 0 || y >= PreviewTextureHeight) return;

            int start = y * PreviewTextureWidth;
            for (int x = 0; x < PreviewTextureWidth; x++) pixels[start + x] = color;
        }

        private int ComputePreviewHash(float baseRunChance)
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + (selected != null ? selected.GetInstanceID() : 0);
                hash = hash * 31 + healthGrowth.GetHashCode();
                hash = hash * 31 + speedGrowth.GetHashCode();
                hash = hash * 31 + maxMultiplier.GetHashCode();
                hash = hash * 31 + runChanceGrowth.GetHashCode();
                hash = hash * 31 + maxRunChance.GetHashCode();
                hash = hash * 31 + baseRunChance.GetHashCode();
                return hash;
            }
        }

        private void DestroyPreviewTexture()
        {
            if (previewTexture == null) return;

            DestroyImmediate(previewTexture);
            previewTexture = null;
            previewHash = int.MinValue;
        }

        private void RefreshCurveParameters()
        {
            curveFromDirector = false;

            var director = FindObjectOfType<GameModeDirector>(true);
            if (director == null) return;

            var directorObject = new SerializedObject(director);
            healthGrowth = ReadFloat(directorObject, "healthGrowthPerWave", healthGrowth);
            speedGrowth = ReadFloat(directorObject, "speedGrowthPerWave", speedGrowth);
            maxMultiplier = ReadFloat(directorObject, "maxDifficultyMultiplier", maxMultiplier);
            runChanceGrowth = ReadFloat(directorObject, "runChanceGrowthPerWave", runChanceGrowth);
            maxRunChance = ReadFloat(directorObject, "maxRunChance", maxRunChance);
            curveFromDirector = true;
        }

        private static float ReadFloat(SerializedObject target, string propertyName, float fallback)
        {
            SerializedProperty property = target.FindProperty(propertyName);
            return property != null ? property.floatValue : fallback;
        }

        // ───────────────────────── 资产操作 ─────────────────────────

        private void RefreshDefinitions()
        {
            definitions.Clear();
            definitionLabels = Array.Empty<string>();

            string[] guids = AssetDatabase.FindAssets("t:ZombieDefinition");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var definition = AssetDatabase.LoadAssetAtPath<ZombieDefinition>(path);
                if (definition != null) definitions.Add(definition);
            }

            definitions.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.Ordinal));

            if (selected == null || !definitions.Contains(selected))
            {
                Select(definitions.Count > 0 ? definitions[0] : null);
            }

            Repaint();
        }

        private void Select(ZombieDefinition definition)
        {
            Bind(definition);
        }

        private void Bind(ZombieDefinition definition)
        {
            selected = definition;
            serialized = definition != null ? new SerializedObject(definition) : null;
        }

        private void CreateDefinition()
        {
            if (this == null) return;

            const string folder = "Assets/Data/Zombies";
            if (!AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.CreateFolder("Assets/Data", "Zombies");
            }

            var definition = CreateInstance<ZombieDefinition>();
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/ZombieDefinition.asset");
            AssetDatabase.CreateAsset(definition, path);
            AssetDatabase.SaveAssets();

            RefreshDefinitions();
            Select(definition);
            Selection.activeObject = definition;
            EditorGUIUtility.PingObject(definition);
        }

        private void DuplicateDefinition()
        {
            if (this == null || selected == null) return;

            string sourcePath = AssetDatabase.GetAssetPath(selected);
            string directory = System.IO.Path.GetDirectoryName(sourcePath)?.Replace('\\', '/') ?? "Assets/Data/Zombies";
            string fileName = System.IO.Path.GetFileNameWithoutExtension(sourcePath);

            var copy = Instantiate(selected);
            copy.name = fileName + "_Copy";

            string path = AssetDatabase.GenerateUniqueAssetPath($"{directory}/{copy.name}.asset");
            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssets();

            RefreshDefinitions();
            Select(copy);
            Selection.activeObject = copy;
            EditorGUIUtility.PingObject(copy);
        }
    }
}
