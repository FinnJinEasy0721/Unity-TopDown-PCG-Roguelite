using System.Collections.Generic;
using TMPro;
using TopDown.UI.Document;
using TopDown.View;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace TopDown.Interaction
{
    /// <summary>
    /// 场景里的一张可阅读文书：平铺的纸面 + 未读时悬浮的问号标识。
    ///
    /// 它只做三件事：维护外观、注册到全局列表供 <see cref="PlayerInteractor"/> 就近查找、
    /// 在交互时把内容交给 <see cref="DocumentReader"/>。文案与排版全部来自
    /// <see cref="DocumentData"/> 资产，所以同一个预制体换一份资产就是另一张纸。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DocumentPickup : MonoBehaviour
    {
        private const float PaperAspect = 1024f / 1536f;

        [Header("内容")]
        [Tooltip("这张纸的内容资产；留空时仍然有纸与问号，但按 F 不会打开")]
        [SerializeField] private DocumentData document;

        [Header("交互")]
        [Tooltip("玩家可以开始阅读的水平距离（米）")]
        [SerializeField, Min(0.5f)] private float interactRadius = 2f;

        [Header("纸张外观")]
        [Tooltip("纸张共享材质（TopDown/PaperSurface）；留空时运行时自动创建")]
        [SerializeField] private Material paperMaterial;
        [Tooltip("文档资产没有指定贴图时使用这张纸；留空则显示纯色纸面")]
        [SerializeField] private Texture2D paperTexture;
        [Tooltip("纸面宽度（米），高度按贴图 3:2 自动换算")]
        [SerializeField, Min(0.05f)] private float paperWidth = 0.62f;
        [Tooltip("纸面离地高度（米），避免与地面 Z-fighting")]
        [SerializeField, Min(0f)] private float paperElevation = 0.012f;
        [Tooltip("已阅读后纸面压暗到的亮度（1 为不变暗）")]
        [SerializeField, Range(0.2f, 1f)] private float readTint = 0.68f;
        [Tooltip("未阅读时是否把纸面显示在地上；关掉后只显示问号，读过后纸才出现")]
        [SerializeField] private bool showPaperBeforeRead = true;

        [Header("未读问号")]
        [Tooltip("问号字体；留空使用 TMP 默认字体")]
        [SerializeField] private TMP_FontAsset markerFont;
        [SerializeField, Min(0.2f)] private float markerHeight = 1.05f;
        [Tooltip("上下浮动幅度（米）与速度")]
        [SerializeField, Min(0f)] private float markerBobAmplitude = 0.055f;
        [SerializeField, Min(0f)] private float markerBobSpeed = 1.7f;
        [SerializeField] private Color markerColor = new Color(0.96f, 0.78f, 0.24f, 1f);
        [SerializeField] private Color markerOutlineColor = new Color(0.05f, 0.045f, 0.035f, 0.95f);

        [Header("交互提示")]
        [Tooltip("提示离地高度；要高于角色头部，否则会被站在纸前的玩家挡住")]
        [SerializeField, Min(0f)] private float promptHeight = 1.55f;
        [SerializeField] private Color promptColor = new Color(0.94f, 0.95f, 0.92f, 1f);
        [SerializeField] private Color promptAccent = new Color(0.84f, 0.19f, 0.09f, 1f);

        [Header("地面微光")]
        [SerializeField] private Color glowColor = new Color(0.95f, 0.68f, 0.25f, 1f);
        [Tooltip("光晕直径相对纸面宽度的倍率")]
        [SerializeField, Min(0.2f)] private float glowSize = 1.9f;

        [Header("已生成的视觉（由构建器/自动重建填充）")]
        [SerializeField] private MeshRenderer paperRenderer;
        [SerializeField] private MeshRenderer shadowRenderer;
        [SerializeField] private Transform markerRoot;
        [SerializeField] private TMP_Text markerGlyph;
        [SerializeField] private Transform promptRoot;
        [SerializeField] private TMP_Text promptText;

        private static readonly List<DocumentPickup> Registered = new List<DocumentPickup>();

        private MaterialPropertyBlock tintBlock;
        private Material runtimePaperMaterial;
        private Material glowMaterial;
        private Texture2D glowTexture;
        private GameObject glowObject;
        private float bobTime;
        private bool focused;
        private bool read;

        /// <summary>是否已经被阅读过（只影响问号与纸面亮度，仍然可以再次查看）。</summary>
        public bool IsRead => read;

        public DocumentData Document => document;
        public Vector3 InteractPosition => transform.position;
        public float InteractRadius => interactRadius;
        public bool IsInteractable => document != null && isActiveAndEnabled;

        private void Awake()
        {
            bobTime = Random.value * 10f;

            if (paperRenderer == null || markerRoot == null || promptRoot == null)
            {
                RebuildVisuals();
            }

            BuildGlow();
            ApplyPaperAppearance();
            ApplyPaperVisibility();
            RefreshPrompt();
        }

        private void OnEnable() => Registered.Add(this);

        private void OnDisable() => Registered.Remove(this);

        private void OnDestroy()
        {
            Registered.Remove(this);

            if (runtimePaperMaterial != null) Destroy(runtimePaperMaterial);
            if (glowMaterial != null) Destroy(glowMaterial);
            if (glowTexture != null) Destroy(glowTexture);
        }

        private void LateUpdate()
        {
            Camera camera = Camera.main;
            if (camera != null)
            {
                Quaternion facing = camera.transform.rotation;
                if (markerRoot != null) markerRoot.rotation = facing;
                if (promptRoot != null) promptRoot.rotation = facing;
            }

            if (markerRoot != null && markerRoot.gameObject.activeSelf)
            {
                bobTime += Time.deltaTime;
                float bob = Mathf.Sin(bobTime * markerBobSpeed) * markerBobAmplitude;
                markerRoot.localPosition = new Vector3(0f, markerHeight + bob, 0f);

                if (markerGlyph != null)
                {
                    float pulse = 0.78f + 0.22f * (Mathf.Sin(bobTime * 2.2f) * 0.5f + 0.5f);
                    Color glyphColor = markerColor;
                    glyphColor.a *= pulse;
                    markerGlyph.color = glyphColor;
                }
            }

            if (glowMaterial != null && glowObject != null && glowObject.activeSelf)
            {
                float pulse = (Mathf.Sin(Time.time * 2.4f) + 1f) * 0.5f;
                Color color = glowColor;
                color.a *= Mathf.Lerp(0.10f, 0.26f, pulse);
                glowMaterial.color = color;
            }
        }

        // ───────────────────────── 交互 ─────────────────────────

        /// <summary>玩家进入/离开交互范围：只负责显示「按 F 阅读」。</summary>
        public void SetFocused(bool value)
        {
            if (focused == value) return;

            focused = value;
            if (promptRoot != null) promptRoot.gameObject.SetActive(value);
            RefreshPrompt();
        }

        /// <summary>打开阅读界面，并标记为已读（问号熄灭、纸面压暗）。</summary>
        public void Open()
        {
            if (document == null)
            {
                Debug.LogWarning($"[{nameof(DocumentPickup)}] 「{name}」没有指定文档资产，无法打开。", this);
                return;
            }

            if (!read)
            {
                read = true;
                if (markerRoot != null) markerRoot.gameObject.SetActive(false);
                if (glowObject != null) glowObject.SetActive(false);
                ApplyPaperAppearance();
                ApplyPaperVisibility();
                RefreshPrompt();
            }

            DocumentReader.Open(document);
        }

        /// <summary>水平距离（俯视视角下高度差忽略）。</summary>
        public float DistanceTo(Vector3 position)
        {
            Vector3 offset = position - transform.position;
            offset.y = 0f;
            return offset.magnitude;
        }

        /// <summary>找离给定位置最近、且仍在交互半径内的文书。</summary>
        public static DocumentPickup FindNearest(Vector3 position)
        {
            DocumentPickup nearest = null;
            float best = float.MaxValue;

            for (int i = 0; i < Registered.Count; i++)
            {
                DocumentPickup pickup = Registered[i];
                if (pickup == null || !pickup.IsInteractable) continue;

                float distance = pickup.DistanceTo(position);
                if (distance > pickup.interactRadius || distance >= best) continue;

                best = distance;
                nearest = pickup;
            }

            return nearest;
        }

        // ───────────────────────── 外观 ─────────────────────────

        /// <summary>重建纸张、阴影、问号与提示（构建器在编辑期调用，序列化进预制体）。</summary>
        [ContextMenu("重建纸张与标识")]
        public void RebuildVisuals()
        {
            DestroyChild("Paper");
            DestroyChild("PaperShadow");
            DestroyChild("Marker");
            DestroyChild("Prompt");

            BuildPaper();
            BuildMarker();
            BuildPrompt();
            ApplyPaperAppearance();
            ApplyPaperVisibility();
            RefreshPrompt();
        }

        private void BuildPaper()
        {
            Material material = ResolvePaperMaterial();

            var paper = CreateFlatQuad("Paper", paperElevation, 1f);
            paperRenderer = paper.GetComponent<MeshRenderer>();
            paperRenderer.sharedMaterial = material;
            paperRenderer.shadowCastingMode = ShadowCastingMode.Off;
            paperRenderer.receiveShadows = false;

            var shadow = CreateFlatQuad("PaperShadow", paperElevation - 0.005f, 1.02f);
            shadowRenderer = shadow.GetComponent<MeshRenderer>();
            shadowRenderer.sharedMaterial = material;
            shadowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            shadowRenderer.receiveShadows = false;
            shadow.transform.localPosition += new Vector3(0.025f, 0f, -0.02f);
        }

        private GameObject CreateFlatQuad(string quadName, float height, float scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = quadName;
            go.transform.SetParent(transform, false);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }

            // 内置 Quad 在 XY 平面、法线朝 -Z；绕 X 转 90° 后法线朝上，Y 轴长度落到世界 Z 上。
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localPosition = new Vector3(0f, height, 0f);
            go.transform.localScale = new Vector3(paperWidth * scale, paperWidth * PaperAspect * scale, 1f);

            return go;
        }

        private void BuildMarker()
        {
            var go = new GameObject("Marker", typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, markerHeight, 0f);
            go.transform.localScale = Vector3.one * 0.0045f;

            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(260f, 260f);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 6;

            markerRoot = go.transform;

            // 两枚同样的字形叠在一起：大的深色做描边，小的亮色压在中间，暗背景里也能读清。
            CreateGlyph(rect, "Outline", markerOutlineColor, 212f);
            markerGlyph = CreateGlyph(rect, "Glyph", markerColor, 176f);

            markerRoot.gameObject.SetActive(!read);
        }

        private TMP_Text CreateGlyph(RectTransform parent, string glyphName, Color color, float size)
        {
            var go = new GameObject(glyphName, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = markerFont != null ? markerFont : TMP_Settings.defaultFontAsset;
            text.text = "?";
            text.fontSize = size;
            text.fontStyle = FontStyles.Bold;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private void BuildPrompt()
        {
            var go = new GameObject("Prompt", typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, promptHeight, 0f);
            go.transform.localScale = Vector3.one * 0.0034f;

            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(320f, 88f);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 7;
            promptRoot = go.transform;

            var backObject = new GameObject("Back", typeof(RectTransform), typeof(Image));
            backObject.transform.SetParent(go.transform, false);
            var backRect = (RectTransform)backObject.transform;
            backRect.anchorMin = Vector2.zero;
            backRect.anchorMax = Vector2.one;
            backRect.offsetMin = Vector2.zero;
            backRect.offsetMax = Vector2.zero;

            var back = backObject.GetComponent<Image>();
            back.color = new Color(0.02f, 0.025f, 0.03f, 0.62f);
            back.raycastTarget = false;

            var accentObject = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            accentObject.transform.SetParent(go.transform, false);
            var accentRect = (RectTransform)accentObject.transform;
            accentRect.anchorMin = new Vector2(0f, 0f);
            accentRect.anchorMax = new Vector2(0f, 1f);
            accentRect.pivot = new Vector2(0f, 0.5f);
            accentRect.offsetMin = Vector2.zero;
            accentRect.offsetMax = new Vector2(6f, 0f);

            var accent = accentObject.GetComponent<Image>();
            accent.color = promptAccent;
            accent.raycastTarget = false;

            var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(go.transform, false);
            var textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(18f, 8f);
            textRect.offsetMax = new Vector2(-14f, -8f);

            promptText = textObject.GetComponent<TextMeshProUGUI>();
            promptText.font = markerFont != null ? markerFont : TMP_Settings.defaultFontAsset;
            promptText.fontSize = 38f;
            promptText.color = promptColor;
            promptText.alignment = TextAlignmentOptions.MidlineLeft;
            promptText.enableWordWrapping = false;
            promptText.overflowMode = TextOverflowModes.Overflow;
            promptText.raycastTarget = false;

            promptRoot.gameObject.SetActive(false);
        }

        private void RefreshPrompt()
        {
            if (promptText == null) return;
            promptText.text = read ? "按 F 再次阅读" : "按 F 阅读";
        }

        private Material ResolvePaperMaterial()
        {
            if (paperMaterial != null) return paperMaterial;
            if (!Application.isPlaying) return null;
            if (runtimePaperMaterial != null) return runtimePaperMaterial;

            Shader shader = Shader.Find("TopDown/PaperSurface");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            runtimePaperMaterial = new Material(shader)
            {
                name = "DocumentPaper (Runtime)",
                hideFlags = HideFlags.DontSave,
            };

            if (paperTexture != null) runtimePaperMaterial.mainTexture = paperTexture;
            return runtimePaperMaterial;
        }

        private void ApplyPaperAppearance()
        {
            if (paperRenderer == null) return;

            // MaterialPropertyBlock 只能在运行时创建，不能写在字段初始化器里。
            if (tintBlock == null) tintBlock = new MaterialPropertyBlock();

            Texture2D texture = document != null && document.PaperTexture != null
                ? document.PaperTexture
                : paperTexture;

            Color tint = document != null ? document.PaperTint : Color.white;
            if (read) tint = tint * readTint;

            tintBlock.Clear();
            if (texture != null) tintBlock.SetTexture("_MainTex", texture);
            tintBlock.SetColor("_Color", tint);
            paperRenderer.SetPropertyBlock(tintBlock);

            if (shadowRenderer != null)
            {
                tintBlock.Clear();
                if (texture != null) tintBlock.SetTexture("_MainTex", texture);
                tintBlock.SetColor("_Color", new Color(0f, 0f, 0f, 0.30f));
                shadowRenderer.SetPropertyBlock(tintBlock);
            }
        }

        private void ApplyPaperVisibility()
        {
            bool show = showPaperBeforeRead || read;
            if (paperRenderer != null) paperRenderer.enabled = show;
            if (shadowRenderer != null) shadowRenderer.enabled = show;
        }

        private void BuildGlow()
        {
            if (!Application.isPlaying || glowObject != null) return;

            var go = new GameObject("Glow");
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localPosition = new Vector3(0f, paperElevation - 0.004f, 0f);
            go.transform.localScale = new Vector3(paperWidth * glowSize, paperWidth * PaperAspect * glowSize, 1f);

            go.AddComponent<MeshFilter>().sharedMesh = RuntimePrimitives.CreateGlowQuadMesh();

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            glowTexture = RuntimePrimitives.CreateRadialTexture(64, 0.15f, "DocumentGlow");
            glowMaterial = RuntimePrimitives.CreateAdditiveMaterial(glowColor);
            glowMaterial.mainTexture = glowTexture;
            glowMaterial.hideFlags = HideFlags.DontSave;
            renderer.sharedMaterial = glowMaterial;

            glowObject = go;
            glowObject.SetActive(!read);
        }

        private void DestroyChild(string childName)
        {
            Transform child = transform.Find(childName);
            if (child == null) return;

            if (Application.isPlaying)
            {
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
            else
            {
                DestroyImmediate(child.gameObject);
            }

            if (childName == "Paper") paperRenderer = null;
            else if (childName == "PaperShadow") shadowRenderer = null;
            else if (childName == "Marker") markerRoot = null;
            else if (childName == "Prompt") promptRoot = null;
        }
    }
}
