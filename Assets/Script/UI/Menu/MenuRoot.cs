using TMPro;
using TopDown.Environment;
using TopDown.Online.UI;
using TopDown.UI.Hud;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 主菜单组合根：搭深色战术面板、创建画布/事件系统、注册六个面板并负责切换。
    /// 视觉语言与局内暂停菜单一致：近黑背景 + 深色斜切玻璃 + 骨白字 + 警戒红，
    /// 面板布局仍沿用原来的坐标，因此各面板不需要跟着改版式。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuRoot : MonoBehaviour, IMenuNavigator
    {
        [Header("场景")]
        [Tooltip("点地图后异步加载的场景名（必须已加入 Build Settings）")]
        [SerializeField] private string gameplaySceneName = "SampleScene";

        [Header("封面文案")]
        [SerializeField] private string title = "TOP DOWN";
        [SerializeField] private string subtitle = "城市清剿档案";
        [SerializeField] private string fileNumber = "TD-0714 // 绝密 · 禁止外传";

        [Header("资源")]
        [Tooltip("菜单统一字体；留空时使用 TMP 默认字体（中文走全局 fallback）")]
        [SerializeField] private TMP_FontAsset menuFont;
        [Tooltip("列装武器目录；装备配置面板已从主菜单下线，保留给后续武器获取流程使用")]
        [SerializeField] private WeaponCatalog weaponCatalog;
        [Tooltip("加载界面提示语 JSON（格式见 Assets/Data/UI/LoadingTips.json）")]
        [SerializeField] private TextAsset loadingTips;

        private Canvas canvas;
        private RectTransform canvasRect;
        private RectTransform sheetRect;
        private RectTransform content;
        private MenuPanelBase current;
        private MenuTransition transition;
        private int selectedMapIndex;

        private Vector2 parallax;
        private Vector2 parallaxTarget;

        private readonly Vector3[] panelCorners = new Vector3[4];

        private Image skylineImage;
        private RawImage cityImage;
        private RawImage panelCityImage;
        private Material panelCityMaterial;
        private Color skyWeatherTint = Color.white;

        private MainMenuPanel mainMenu;
        private ModeSelectPanel modeSelect;
        private MapSelectPanel mapSelect;
        private LoadingPanel loading;
        private OptionsPanel options;
        private CreditsPanel credits;
        private OnlineProfilePanel profile;
        private OnlineRoomListPanel onlineRoomList;
        private OnlineCreateRoomPanel onlineCreate;
        private OnlineRoomPanel onlineRoom;

        public string Title => title;
        public string Subtitle => subtitle;
        public string FileNumber => fileNumber;

        /// <summary>地图页的可选区域数量。</summary>
        public int MapCount => MapTable.Count;

        /// <summary>地图页当前选中的区域下标。</summary>
        public int SelectedMapIndex => selectedMapIndex;

        public MapEntry SelectedMap => MapTable.Get(selectedMapIndex);

        /// <summary>要加载的场景：优先用地图页选中的区域，表为空时退回序列化字段。</summary>
        public string GameplaySceneName
        {
            get
            {
                MapEntry entry = SelectedMap;
                return entry != null && !string.IsNullOrEmpty(entry.sceneName) ? entry.sceneName : gameplaySceneName;
            }
        }

        public WeaponCatalog Catalog => weaponCatalog;
        public TextAsset LoadingTips => loadingTips;
        public MenuPanelBase Current => current;

        /// <summary>切换地图页选中的区域，并记到本机。</summary>
        public void SelectMap(int index)
        {
            int wrapped = MapTable.Wrap(index);
            if (wrapped == selectedMapIndex) return;

            selectedMapIndex = wrapped;
            MapSelection.Set(wrapped);
        }

        private void Awake()
        {
            MenuTheme.UseFont(menuFont);
            MenuOptions.Apply();
            selectedMapIndex = MapSelection.Current;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            BuildChrome();
            BuildPanels();
            SwapPanel(mainMenu);
        }

        // ───────────────────────── 对外流程 ─────────────────────────

        public void OpenMainMenu() => ShowPanel(mainMenu);
        public void OpenModeSelect() => ShowPanel(modeSelect);
        public void OpenMapSelect() => ShowPanel(mapSelect);
        public void OpenOptions() => ShowPanel(options);
        public void OpenCredits() => ShowPanel(credits);
        public void OpenLoading() => ShowPanel(loading);
        public void OpenProfile() => ShowPanel(profile);
        public void OpenOnlineRoomList() => ShowPanel(onlineRoomList);
        public void OpenOnlineCreate() => ShowPanel(onlineCreate);
        public void OpenOnlineRoom() => ShowPanel(onlineRoom);

        public void ShowPanel(MenuPanelBase panel)
        {
            if (panel == null || panel == current) return;

            if (current == null || transition == null || !isActiveAndEnabled)
            {
                SwapPanel(panel);
                return;
            }

            // 扫描转场扫到屏幕正中时才真正换页
            transition.Play(() => SwapPanel(panel));
        }

        private void SwapPanel(MenuPanelBase panel)
        {
            if (panel == null || panel == current) return;

            if (current != null)
            {
                current.OnHide();
                current.gameObject.SetActive(false);
            }

            current = panel;
            panel.gameObject.SetActive(true);
            panel.OnShow();
            panel.PlayEnterAnimation();
        }

        public void Back(MenuPanelBase from)
        {
            if (from == null || !from.CanGoBack) return;
            if (from == mainMenu) return;

            // 地图选择的上一级是模式选择；联机子页回房间列表；其余子页都回主菜单
            if (from == mapSelect && modeSelect != null)
            {
                ShowPanel(modeSelect);
                return;
            }

            if (from == onlineCreate || from == onlineRoom)
            {
                ShowPanel(onlineRoomList);
                return;
            }

            ShowPanel(mainMenu);
        }

        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private const float CityScale = 1.06f;
        private const float CityParallaxX = 18f;
        private const float CityParallaxY = 11f;
        private const float SkylineScale = 1.035f;
        private const float SkylineParallaxX = 9f;
        private const float SkylineParallaxY = 5f;

        private void LateUpdate()
        {
            UpdateParallax();

            // 背景缓慢呼吸：7 秒一个周期，亮度在 ±3% 之间，几乎不打扰阅读
            float t = (Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 7f) + 1f) * 0.5f;
            float k = Mathf.Lerp(0.97f, 1.03f, t);
            Color tint = new Color(k * skyWeatherTint.r, k * skyWeatherTint.g, k * skyWeatherTint.b, 1f);

            if (skylineImage != null) skylineImage.color = tint;
            if (cityImage != null) cityImage.color = tint;

            // 加色层：只让楼影与窗灯以很低的亮度透出，暗部几乎不增加
            if (panelCityImage != null)
            {
                float level = panelCityMaterial != null ? 0.26f : 0.18f;
                float value = k * level;
                panelCityImage.color = new Color(value, value, value, level);

                // 让面板内的 RT 取景与全屏背景完全对齐，避免同一栋楼/同一辆车在两层里错位
                if (canvasRect != null && sheetRect != null)
                {
                    sheetRect.GetWorldCorners(panelCorners);
                    Vector2 min = canvasRect.InverseTransformPoint(panelCorners[0]);
                    Vector2 max = canvasRect.InverseTransformPoint(panelCorners[2]);
                    Rect canvasArea = canvasRect.rect;
                    float width = Mathf.Max(1f, canvasArea.width);
                    float height = Mathf.Max(1f, canvasArea.height);

                    float left = (min.x - canvasArea.xMin) / width;
                    float bottom = (min.y - canvasArea.yMin) / height;
                    float spanX = (max.x - min.x) / width;
                    float spanY = (max.y - min.y) / height;

                    // 全屏背景被放大并平移了，这里按同样的变换把 uv 反推回去
                    float shiftX = -parallax.x * CityParallaxX / width;
                    float shiftY = -parallax.y * CityParallaxY / height;
                    float u0 = ((left - 0.5f - shiftX) / CityScale) + 0.5f;
                    float v0 = ((bottom - 0.5f - shiftY) / CityScale) + 0.5f;

                    panelCityImage.uvRect = new Rect(u0, v0, spanX / CityScale, spanY / CityScale);
                }
            }
        }

        private void UpdateParallax()
        {
            Vector3 mouse = Input.mousePosition;
            float nx = Mathf.Clamp((mouse.x / Mathf.Max(1f, Screen.width)) * 2f - 1f, -1f, 1f);
            float ny = Mathf.Clamp((mouse.y / Mathf.Max(1f, Screen.height)) * 2f - 1f, -1f, 1f);
            parallaxTarget = new Vector2(nx, ny);

            float blend = 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime);
            parallax = Vector2.Lerp(parallax, parallaxTarget, blend);

            ApplyParallax(skylineImage, SkylineScale, SkylineParallaxX, SkylineParallaxY);
            ApplyParallax(cityImage, CityScale, CityParallaxX, CityParallaxY);
        }

        private void ApplyParallax(Graphic image, float scale, float rangeX, float rangeY)
        {
            if (image == null) return;

            RectTransform rect = image.rectTransform;
            rect.localScale = new Vector3(scale, scale, 1f);
            rect.anchoredPosition = new Vector2(-parallax.x * rangeX, -parallax.y * rangeY);
        }

        private void OnDestroy()
        {
            if (panelCityMaterial != null)
            {
                Destroy(panelCityMaterial);
                panelCityMaterial = null;
            }
        }

        private void Start()
        {
            // 背景相机与 RenderTexture 由场景里的 MenuCityBackdrop 创建（它可能比本组件后 Awake）
            MenuCityBackdrop backdrop = FindObjectOfType<MenuCityBackdrop>();
            if (backdrop == null) return;

            if (cityImage != null) cityImage.texture = backdrop.Texture;
            if (panelCityImage != null) panelCityImage.texture = backdrop.Texture;

            // 雷雨/大雨时把 UI 的天空贴图压暗，避免菜单天空比 3D 场景亮出一截
            TimeWeatherController weather = FindObjectOfType<TimeWeatherController>();
            if (weather == null) return;

            switch (weather.CurrentWeather)
            {
                case WeatherType.Thunderstorm:
                    skyWeatherTint = new Color(0.30f, 0.34f, 0.48f);
                    break;
                case WeatherType.HeavyRain:
                    skyWeatherTint = new Color(0.52f, 0.57f, 0.68f);
                    break;
                case WeatherType.LightRain:
                case WeatherType.Cloudy:
                    skyWeatherTint = new Color(0.72f, 0.76f, 0.84f);
                    break;
            }
        }

        // ───────────────────────── 构建 ─────────────────────────

        private void BuildChrome()
        {
            var canvasObject = new GameObject("MenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(MenuTheme.ReferenceWidth, MenuTheme.ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            canvasRect = (RectTransform)canvasObject.transform;

            EnsureEventSystem();

            // 冷灰蓝城市天际线 + 实时渲染的三维楼群（透明底）+ 暗角
            skylineImage = MenuUi.Image(canvasObject.transform, "Skyline", MenuArt.Skyline, Color.white);
            MenuUi.Fill(skylineImage.rectTransform);

            cityImage = AddRawImage(canvasObject.transform, "CityBackdrop", null, Color.white);

            Image vignette = MenuUi.Image(canvasObject.transform, "Vignette", MenuArt.Vignette, new Color(1f, 1f, 1f, 0.85f));
            MenuUi.Fill(vignette.rectTransform);

            // 主面板：深色斜切玻璃。尺寸与旧纸张一致，所有面板的坐标都不用改。
            RectTransform sheet = MenuUi.Node(canvasObject.transform, "NoticeSheet");
            sheet.anchorMin = Vector2.zero;
            sheet.anchorMax = Vector2.one;
            sheet.pivot = new Vector2(0.5f, 0.5f);
            sheet.offsetMin = new Vector2(70f, 52f);
            sheet.offsetMax = new Vector2(-70f, -52f);
            sheetRect = sheet;

            Image panelFill = MenuUi.Image(sheet, "PanelFill", HudArt.ChamferFill, MenuTheme.PanelFill, Image.Type.Sliced);
            MenuUi.Fill(panelFill.rectTransform);

            // 面板内部再叠一层同源 RT：用加色混合，只让窗灯与亮部透出来。
            // 亮度必须压得很低——它是按钮文字背后唯一的"脏背景"来源。
            panelCityImage = AddRawImage(sheet, "PanelCity", null, new Color(1f, 1f, 1f, 0.22f));

            Shader additive = Shader.Find("TopDown/MenuCityAdditive");
            if (additive != null)
            {
                panelCityMaterial = new Material(additive)
                {
                    name = "PanelCityAdditive",
                    hideFlags = HideFlags.DontSave,
                };
                panelCityImage.material = panelCityMaterial;
                panelCityImage.color = new Color(0.26f, 0.26f, 0.26f, 0.26f);
            }

            // 暗衬：底部最重，把按钮区从城市实拍里"压"出来
            Image scrim = MenuUi.Image(sheet, "PanelScrim", MenuArt.PanelScrim, Color.white);
            MenuUi.Fill(scrim.rectTransform, 1f, 1f, 1f, 1f);

            // 循环扫描光带：压在内容之下，只照亮底板，不扫过文字
            Image sweep = MenuUi.Image(sheet, "ScanSweep", MenuArt.ScanBand,
                new Color(0.95f, 0.42f, 0.34f, 0.085f));
            RectTransform sweepRect = sweep.rectTransform;
            sweepRect.anchorMin = new Vector2(0.5f, 0f);
            sweepRect.anchorMax = new Vector2(0.5f, 1f);
            sweepRect.pivot = new Vector2(0.5f, 0.5f);
            sweepRect.sizeDelta = new Vector2(260f, 0f);
            sweepRect.anchoredPosition = new Vector2(-2000f, 0f);
            sweep.gameObject.AddComponent<MenuScanSweep>();

            Image panelBorder = MenuUi.Image(sheet, "PanelBorder", HudArt.ChamferBorder, MenuTheme.PanelBorder, Image.Type.Sliced);
            MenuUi.Fill(panelBorder.rectTransform);

            // 顶部红色短标 + 上下极细线
            Image topAccent = MenuUi.Image(sheet, "TopAccent", null, MenuTheme.StampRed);
            MenuUi.Place(topAccent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(56f, -2f), new Vector2(260f, 3f));

            AddEdge(sheet, "EdgeTop", MenuUi.WithAlpha(MenuTheme.Ink, 0.10f), 1f, true);
            AddEdge(sheet, "EdgeBottom", MenuUi.WithAlpha(MenuTheme.Ink, 0.08f), 1f, false);
            AddEdgeSide(sheet, "EdgeLeft", MenuUi.WithAlpha(MenuTheme.Ink, 0.08f), 1f, true);
            AddEdgeSide(sheet, "EdgeRight", MenuUi.WithAlpha(MenuTheme.Ink, 0.08f), 1f, false);

            // 四角红色角标
            AddCornerBracket(sheet, "CornerTL", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -40f), 46f, 2f);
            AddCornerBracket(sheet, "CornerTR", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -40f), 46f, 2f);
            AddCornerBracket(sheet, "CornerBL", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 40f), 46f, 2f);
            AddCornerBracket(sheet, "CornerBR", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 40f), 46f, 2f);

            TextMeshProUGUI tag = MenuUi.Text(
                sheet, "SecureTag", "SECURE LINE // 07", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopRight);
            tag.characterSpacing = 5f;
            MenuUi.Place(tag.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-64f, -36f), new Vector2(420f, 20f));

            // 右上角极淡的红色呼吸洗光（压在内容之下）
            Image beacon = MenuUi.Image(sheet, "BeaconWash", MenuArt.SoftCircle, new Color(0.95f, 0.17f, 0.11f, 1f));
            RectTransform beaconRect = beacon.rectTransform;
            beaconRect.anchorMin = new Vector2(1f, 1f);
            beaconRect.anchorMax = new Vector2(1f, 1f);
            beaconRect.pivot = new Vector2(0.5f, 0.5f);
            beaconRect.anchoredPosition = new Vector2(-220f, -120f);
            beaconRect.sizeDelta = new Vector2(900f, 900f);
            beacon.gameObject.AddComponent<MenuAlertBeacon>();
            beacon.transform.SetSiblingIndex(0);

            // 档案编号：放右下角，和左下角的操作提示分开，不挤在一起
            TextMeshProUGUI serial = MenuUi.Text(
                sheet, "Serial", fileNumber, MenuTheme.TinySize, MenuTheme.InkFaint, TextAlignmentOptions.BottomRight);
            serial.characterSpacing = 4f;
            RectTransform serialRect = serial.rectTransform;
            serialRect.anchorMin = new Vector2(1f, 0f);
            serialRect.anchorMax = new Vector2(1f, 0f);
            serialRect.pivot = new Vector2(1f, 0f);
            serialRect.anchoredPosition = new Vector2(-112f, 42f);
            serialRect.sizeDelta = new Vector2(560f, 24f);

            // 面板内容区：尺寸仍是 1604×834（面板缩小后内边距相应调整），各面板版式不变
            content = MenuUi.Node(sheet, "Content");
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 0.5f);
            content.offsetMin = new Vector2(88f, 71f);
            content.offsetMax = new Vector2(-88f, -71f);

            // 转场层必须挂在画布最后，盖住包括面板内容在内的所有东西
            transition = MenuTransition.Create(canvasObject.transform);
        }

        private static Image AddEdge(RectTransform parent, string name, Color color, float thickness, bool top)
        {
            Image image = MenuUi.Image(parent, name, null, color);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(0f, top ? 1f : 0f);
            rect.anchorMax = new Vector2(1f, top ? 1f : 0f);
            rect.pivot = new Vector2(0.5f, top ? 1f : 0f);
            rect.offsetMin = new Vector2(0f, top ? -thickness : 0f);
            rect.offsetMax = new Vector2(0f, top ? 0f : thickness);
            return image;
        }

        private static Image AddEdgeSide(RectTransform parent, string name, Color color, float thickness, bool left)
        {
            Image image = MenuUi.Image(parent, name, null, color);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(left ? 0f : 1f, 0f);
            rect.anchorMax = new Vector2(left ? 0f : 1f, 1f);
            rect.pivot = new Vector2(left ? 0f : 1f, 0.5f);
            rect.offsetMin = new Vector2(left ? 0f : -thickness, 0f);
            rect.offsetMax = new Vector2(left ? thickness : 0f, 0f);
            return image;
        }

        private static void AddCornerBracket(RectTransform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, float length, float thickness)
        {
            Color color = MenuUi.WithAlpha(MenuTheme.StampRed, 0.75f);

            Image horizontal = MenuUi.Image(parent, name + "_H", null, color);
            MenuUi.Place(horizontal.rectTransform, anchor, pivot, position, new Vector2(length, thickness));

            Image vertical = MenuUi.Image(parent, name + "_V", null, color);
            MenuUi.Place(vertical.rectTransform, anchor, pivot, position, new Vector2(thickness, length));
        }

        private static RawImage AddRawImage(Transform parent, string name, Texture texture, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);

            var raw = go.GetComponent<RawImage>();
            raw.texture = texture;
            raw.color = color;
            raw.raycastTarget = false;
            MenuUi.Fill((RectTransform)go.transform);
            return raw;
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;

            var eventSystemObject = new GameObject("MenuEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystemObject.transform.SetParent(transform, false);

            var module = eventSystemObject.GetComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        private void BuildPanels()
        {
            mainMenu = CreatePanel<MainMenuPanel>("MainMenuPanel");
            modeSelect = CreatePanel<ModeSelectPanel>("ModeSelectPanel");
            mapSelect = CreatePanel<MapSelectPanel>("MapSelectPanel");
            loading = CreatePanel<LoadingPanel>("LoadingPanel");
            options = CreatePanel<OptionsPanel>("OptionsPanel");
            credits = CreatePanel<CreditsPanel>("CreditsPanel");
            profile = CreatePanel<OnlineProfilePanel>("OnlineProfilePanel");
            onlineRoomList = CreatePanel<OnlineRoomListPanel>("OnlineRoomListPanel");
            onlineCreate = CreatePanel<OnlineCreateRoomPanel>("OnlineCreateRoomPanel");
            onlineRoom = CreatePanel<OnlineRoomPanel>("OnlineRoomPanel");
        }

        private T CreatePanel<T>(string name) where T : MenuPanelBase
        {
            var panelObject = new GameObject(name, typeof(RectTransform));
            panelObject.transform.SetParent(content, false);
            MenuUi.Fill((RectTransform)panelObject.transform);

            var panel = panelObject.AddComponent<T>();
            panel.Initialize(this, (RectTransform)panelObject.transform);
            return panel;
        }
    }
}
