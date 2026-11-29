#if UNITY_EDITOR
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TopDown.Environment
{
    /// <summary>
    /// 招牌烘焙：把中文店名用 TMP 渲染到 RenderTexture，再存成 PNG 与材质。
    /// 生成建筑时按需烘焙（同文字/同尺寸只烘一次），所以运行时招牌只是一个带贴图的面片。
    /// 烘焙代码放在运行时程序集里并用 UNITY_EDITOR 包住，这样 ProceduralBuilding 直接调用，
    /// 不需要反向依赖编辑器程序集。
    /// </summary>
    public static class BuildingSignBaker
    {
        private const int WideWidth = 512;
        private const int WideHeight = 128;
        private const int TallWidth = 128;
        private const int TallHeight = 512;
        private const int PreviewLayer = 9; // MenuPreview

        /// <summary>根据文字与尺寸得到稳定的资产名（同内容永远同名）。</summary>
        public static string BaseName(string text, BuildingSignStyle style, float width, float height)
        {
            if (string.IsNullOrWhiteSpace(text)) text = "SHOP";

            int hash = StableHash(text);
            int w = Mathf.RoundToInt(Mathf.Max(0.1f, width) * 100f);
            int h = Mathf.RoundToInt(Mathf.Max(0.1f, height) * 100f);
            return $"Sign_{style}_v4_{hash:X8}_{w}x{h}";
        }

        /// <summary>烘焙（或取已有）招牌材质；失败返回 null，由调用方退化为纯色底板。</summary>
        public static Material Bake(string text, BuildingSignStyle style, float width, float height,
            TMP_FontAsset font, Color textColor)
        {
            if (string.IsNullOrWhiteSpace(text)) text = "SHOP";

            string baseName = BaseName(text, style, width, height);
            string materialPath = $"{BuildingAssetPaths.SignFolder}/{baseName}.mat";

            Material existing = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (existing != null) return existing;

            EnsureFolder(BuildingAssetPaths.SignFolder);

            bool tall = height > width * 1.15f;
            int rtWidth = tall ? TallWidth : WideWidth;
            int rtHeight = tall ? TallHeight : WideHeight;

            Texture2D texture = Render(text, style, rtWidth, rtHeight, tall, font, textColor);
            if (texture == null)
            {
                // TMP 动态图集在连续快速烘焙时偶尔会瞬时失效，重试一次
                texture = Render(text, style, rtWidth, rtHeight, tall, font, textColor);
            }

            if (texture == null) return null;

            string texturePath = $"{BuildingAssetPaths.SignFolder}/{baseName}.png";
            File.WriteAllBytes(texturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceUpdate);
            ConfigureImporter(texturePath, rtWidth, rtHeight);

            Texture2D baked = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            Material material = SaveMaterial(baseName, baked, false);
            SaveMaterial(baseName, baked, true);

            AssetDatabase.SaveAssets();
            return material;
        }

        #region 渲染

        private static Texture2D Render(string text, BuildingSignStyle style,
            int rtWidth, int rtHeight, bool tall, TMP_FontAsset font, Color textColor)
        {
            font = RefreshFont(font);

            var root = new GameObject("SignBakeRoot") { hideFlags = HideFlags.HideAndDontSave };
            RenderTexture rt = null;
            Camera camera = null;
            RenderTexture previousActive = RenderTexture.active;
            Texture2D result = null;

            try
            {
                rt = RenderTexture.GetTemporary(rtWidth, rtHeight, 24, RenderTextureFormat.ARGB32);
                rt.Create();

                var cameraGo = new GameObject("Camera");
                cameraGo.transform.SetParent(root.transform, false);
                cameraGo.layer = PreviewLayer;

                camera = cameraGo.AddComponent<Camera>();
                camera.orthographic = true;
                // ScreenSpaceCamera 的 Canvas 以像素为单位铺满视口，所以正交半高取 RT 半高
                camera.orthographicSize = rtHeight * 0.5f;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.transform.rotation = Quaternion.identity;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.cullingMask = 1 << PreviewLayer;
                camera.targetTexture = rt;
                camera.allowHDR = false;
                camera.allowMSAA = false;

                var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasGo.layer = PreviewLayer;
                canvasGo.transform.SetParent(root.transform, false);

                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;

                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;

                var canvasRect = canvasGo.GetComponent<RectTransform>();
                canvasRect.sizeDelta = new Vector2(rtWidth, rtHeight);
                canvasRect.localPosition = Vector3.zero;
                canvasRect.localRotation = Quaternion.identity;
                canvasRect.localScale = Vector3.one;

                CreatePanel(canvasGo.transform, style);

                var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                textGo.layer = PreviewLayer;
                textGo.transform.SetParent(canvasGo.transform, false);

                var tmp = textGo.GetComponent<TextMeshProUGUI>();
                tmp.raycastTarget = false;
                tmp.font = font != null ? font : TMP_Settings.defaultFontAsset;
                PreloadCharacters(tmp.font, text);
                tmp.text = text;
                tmp.color = textColor;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.overflowMode = TextOverflowModes.Overflow;

                var textRect = textGo.GetComponent<RectTransform>();
                textRect.anchorMin = new Vector2(0.5f, 0.5f);
                textRect.anchorMax = new Vector2(0.5f, 0.5f);
                textRect.pivot = new Vector2(0.5f, 0.5f);
                textRect.anchoredPosition = Vector2.zero;

                const float margin = 0.86f;
                if (tall)
                {
                    // 竖牌：逐字换行，字号要按「行高 ≈ 1.18×字号」算，否则首尾字会被裁掉
                    tmp.enableWordWrapping = true;
                    float lines = Mathf.Max(1, text.Length);
                    float fontSize = Mathf.Min(rtWidth * 0.6f, rtHeight * margin / (lines * 1.18f));
                    tmp.fontSize = Mathf.Max(12f, fontSize);
                    textRect.sizeDelta = new Vector2(rtWidth * margin, rtHeight * margin);
                }
                else
                {
                    // 横版：字号必须保证整串字在单行内放得下，否则会自动换行、第二行被底边裁掉
                    tmp.enableWordWrapping = true;
                    float fitByLength = rtWidth * margin / Mathf.Max(1, text.Length) * 0.9f;
                    float fontSize = Mathf.Min(rtHeight * 0.58f, fitByLength);
                    tmp.fontSize = Mathf.Max(12f, fontSize);
                    textRect.sizeDelta = new Vector2(rtWidth * margin, rtHeight * margin);
                }

                // TMP 的文字网格需要显式重建，否则 Camera.Render 可能拿到空网格
                tmp.ForceMeshUpdate(true, true);
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(canvasRect);

                camera.Render();

                RenderTexture.active = rt;
                result = new Texture2D(rtWidth, rtHeight, TextureFormat.RGBA32, false);
                result.ReadPixels(new Rect(0f, 0f, rtWidth, rtHeight), 0, 0);
                result.Apply(false, false);
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"[{nameof(BuildingSignBaker)}] 招牌烘焙失败：{exception.Message}");
            }
            finally
            {
                RenderTexture.active = previousActive;
                if (camera != null) camera.targetTexture = null;
                if (rt != null)
                {
                    rt.Release();
                    RenderTexture.ReleaseTemporary(rt);
                }

                Object.DestroyImmediate(root);
            }

            return result;
        }

        private static void CreatePanel(Transform parent, BuildingSignStyle style)
        {
            var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            panelGo.layer = PreviewLayer;
            panelGo.transform.SetParent(parent, false);

            var rect = panelGo.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var raw = panelGo.GetComponent<RawImage>();
            raw.raycastTarget = false;
            raw.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(
                $"{BuildingAssetPaths.MaterialFolder}/{BuildingAssetPaths.SignPanelName(style)}.png");
        }

        /// <summary>
        /// TMP 动态字体在连续烘焙时会重建图集数组，偶尔出现 atlasTextures 为空/含 null，
        /// 这里刷新定义并清掉失效引用，避免渲染时再动图集。
        /// </summary>
        private static TMP_FontAsset RefreshFont(TMP_FontAsset font)
        {
            if (font == null) font = TMP_Settings.defaultFontAsset;
            if (font == null) return null;

            string path = AssetDatabase.GetAssetPath(font);
            bool invalid = font.atlasTextures == null || font.atlasTextures.Length == 0;
            if (!invalid && font.atlasTextures[0] == null) invalid = true;

            if (invalid && !string.IsNullOrEmpty(path))
            {
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            }

            if (font == null) return null;

            font.ReadFontAssetDefinition();
            return font;
        }

        private static void PreloadCharacters(TMP_FontAsset font, string text)
        {
            if (font == null || font.atlasPopulationMode != AtlasPopulationMode.Dynamic) return;
            if (string.IsNullOrEmpty(text)) return;

            font.TryAddCharacters(text, out _, false);
        }

        #endregion

        #region 资产写入

        private static Material SaveMaterial(string baseName, Texture2D texture, bool fade)
        {
            string assetName = fade ? baseName + "_Fade" : baseName;
            string path = $"{BuildingAssetPaths.SignFolder}/{assetName}.mat";
            Shader shader = Shader.Find(fade ? BuildingAssetPaths.ShaderFade : BuildingAssetPaths.ShaderOpaque);
            if (shader == null) return null;

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetTexture("_MainTex", texture);
            material.SetColor("_Color", Color.white);
            material.SetFloat("_Metallic", 0.05f);
            material.SetFloat("_Glossiness", 0.3f);
            material.SetFloat("_VertexTint", 1f);
            material.SetTexture("_EmissionMap", texture);
            material.SetColor("_EmissionColor", new Color(1f, 0.94f, 0.85f, 1f));
            material.SetFloat("_EmissionStrength", 0.65f);
            if (fade) material.SetFloat("_Alpha", 0.3f);

            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void ConfigureImporter(string path, int width, int height)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null) return;

            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.sRGBTexture = true;
            importer.maxTextureSize = Mathf.Max(width, height);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }

        private static int StableHash(string text)
        {
            unchecked
            {
                int hash = (int)2166136261;
                if (text != null)
                {
                    for (int i = 0; i < text.Length; i++)
                    {
                        hash ^= text[i];
                        hash *= 16777619;
                    }
                }

                return hash & 0x7FFFFFFF;
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        #endregion
    }
}
#endif
