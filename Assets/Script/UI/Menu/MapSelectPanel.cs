using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 面板二：作战地图。整张地图钉在面板上，每个可选区域一个图钉；
    /// 点图钉（或 ←/→、A/D）切换区域，右下任务卡与底部行动项跟着刷新，Enter 进入加载。
    /// 区域数据在 <see cref="MapTable"/> 里，这里只负责排版与交互。
    /// </summary>
    public sealed class MapSelectPanel : MenuPanelBase
    {
        private static readonly string[] MetaLabels = { "威胁等级", "建议编制", "天气", "感染者" };

        /// <summary>地图上的一个区域图钉。</summary>
        private sealed class PinGroup
        {
            public RectTransform Root;
            public Image Glow;
            public Image Sprite;
            public Image Hotspot;
            public TextMeshProUGUI Label;
        }

        private RectTransform mapRect;
        private readonly List<PinGroup> pins = new List<PinGroup>();

        private TextMeshProUGUI kickerText;
        private TextMeshProUGUI nameText;
        private TextMeshProUGUI regionText;
        private TextMeshProUGUI[] metaValues;
        private MenuButtonRow enterRow;
        private int selected;

        public override string PanelTitle => "地图选择";

        protected override void Build()
        {
            selected = MapTable.Wrap(Root != null ? Root.SelectedMapIndex : MapSelection.Current);

            BuildMapSheet();
            BuildHeader();
            BuildBriefCard();
            BuildPins();
            BuildLegend();
            BuildActions();

            RefreshSelection();
        }

        // ───────────────────────── 地图 ─────────────────────────

        private void BuildMapSheet()
        {
            // 压到 0.78 灰：地图本身线条很密，太亮会和上层文字抢注意力
            Image map = MenuUi.Image(Area, "MapSheet", MenuArt.MapPaper, new Color(0.78f, 0.80f, 0.78f, 1f));
            mapRect = map.rectTransform;
            mapRect.anchorMin = Vector2.zero;
            mapRect.anchorMax = Vector2.one;
            mapRect.pivot = new Vector2(0.5f, 0.5f);
            mapRect.offsetMin = new Vector2(26f, 26f);
            // 顶部留出 118px 给标题：标题不再压在图的等高线上
            mapRect.offsetMax = new Vector2(-26f, -118f);
            mapRect.localRotation = Quaternion.Euler(0f, 0f, -0.8f);

            var mapOutline = map.gameObject.AddComponent<Outline>();
            mapOutline.effectColor = MenuUi.WithAlpha(MenuTheme.Ink, 0.16f);
            mapOutline.effectDistance = new Vector2(1f, -1f);

            AddMapLabel("商业带", new Vector2(0.30f, 0.62f), 22f, 0.55f);
            AddMapLabel("旧 港 区", new Vector2(0.12f, 0.24f), 18f, 0.45f);
            AddMapLabel("工业园", new Vector2(0.55f, 0.80f), 18f, 0.45f);
            AddMapLabel("SECTOR-07", new Vector2(0.70f, 0.16f), 26f, 0.35f);

            MenuUi.Stamp(mapRect, "ClassifiedStamp", "绝密", new Vector2(1f, 1f), new Vector2(-168f, -128f), 152f, 8f);
        }

        private void AddMapLabel(string text, Vector2 anchor, float size, float alpha)
        {
            TextMeshProUGUI label = MenuUi.Text(
                mapRect, "Label_" + text, text, size,
                MenuUi.WithAlpha(MenuTheme.InkSoft, alpha), TextAlignmentOptions.Center);
            label.characterSpacing = 6f;
            MenuUi.Place(label.rectTransform, anchor, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(320f, 40f));
            label.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -3f);
        }

        private void BuildHeader()
        {
            RectTransform header = MenuUi.Rect(
                Area, "Header", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -26f), new Vector2(620f, 74f));

            TextMeshProUGUI title = MenuUi.Text(
                header, "Title", "作战地图", 34f, MenuTheme.InkStrong, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 8f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(420f, 44f));

            kickerText = MenuUi.Text(
                header, "Kicker", "TACTICAL MAP // 可选区域 01 / 02", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            kickerText.characterSpacing = 6f;
            MenuUi.Place(kickerText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -44f), new Vector2(520f, 20f));

            Image rule = MenuUi.Image(header, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.45f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(2f, 6f), new Vector2(420f, 7f));
        }

        // ───────────────────────── 任务卡 ─────────────────────────

        private void BuildBriefCard()
        {
            RectTransform card = MenuUi.SectionCard(
                Area, "SectorCard", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(38f, -128f), new Vector2(452f, 300f), 130f);

            nameText = MenuUi.Text(
                card, "Name", "任务区 07", 30f, MenuTheme.InkStrong, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            nameText.characterSpacing = 4f;
            MenuUi.Place(nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -28f), new Vector2(300f, 36f));

            regionText = MenuUi.Text(
                card, "Place", "商业带 · 立体停车场", MenuTheme.SmallSize, MenuTheme.InkSoft, TextAlignmentOptions.TopLeft);
            regionText.characterSpacing = 2f;
            regionText.enableWordWrapping = false;
            MenuUi.Place(regionText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -68f), new Vector2(396f, 26f));

            Image rule = MenuUi.Image(card, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.35f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(28f, -102f), new Vector2(300f, 7f));

            metaValues = new TextMeshProUGUI[MetaLabels.Length];
            for (int i = 0; i < MetaLabels.Length; i++)
            {
                float y = -120f - i * 30f;

                TextMeshProUGUI label = MenuUi.Text(
                    card, "MetaLabel" + i, MetaLabels[i], MenuTheme.SmallSize,
                    MenuUi.WithAlpha(MenuTheme.InkFaint, 0.95f), TextAlignmentOptions.MidlineLeft);
                label.characterSpacing = 2f;
                MenuUi.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(28f, y), new Vector2(120f, 26f));

                TextMeshProUGUI value = MenuUi.Text(
                    card, "MetaValue" + i, "—", MenuTheme.SmallSize, MenuTheme.Ink, TextAlignmentOptions.MidlineLeft);
                value.characterSpacing = 1.5f;
                value.enableWordWrapping = false;
                MenuUi.Place(value.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(150f, y), new Vector2(272f, 26f));
                metaValues[i] = value;
            }

            TextMeshProUGUI hint = MenuUi.Text(
                card, "Hint", "点击图钉切换区域 · Enter 开始行动", MenuTheme.TinySize,
                MenuTheme.StampRedSoft, TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 3f;
            MenuUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(28f, 20f), new Vector2(400f, 20f));
        }

        // ───────────────────────── 图钉 ─────────────────────────

        private void BuildPins()
        {
            pins.Clear();

            for (int i = 0; i < MapTable.Count; i++)
            {
                MapEntry entry = MapTable.Get(i);
                if (entry == null) continue;

                RectTransform root = MenuUi.Rect(
                    mapRect, "Pin" + i, entry.pinAnchor, new Vector2(0.5f, 0.06f), Vector2.zero, new Vector2(64f, 64f));

                Image glow = MenuUi.Image(root, "Glow", MenuArt.SoftCircle, new Color(0.72f, 0.16f, 0.11f, 0.22f));
                MenuUi.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 10f), new Vector2(150f, 150f));

                Image pinImage = MenuUi.Image(root, "Pin", MenuArt.Pin, Color.white);
                MenuUi.Place(pinImage.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    Vector2.zero, new Vector2(64f, 64f));

                // 点击只切换区域；开始行动交给下面的行动项，避免点一下就直接读场景
                Image hotspot = MenuUi.Image(root, "Hotspot", null, new Color(1f, 1f, 1f, 0f), Image.Type.Simple, true);
                MenuUi.Place(hotspot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 18f), new Vector2(170f, 170f));

                int index = i;
                MenuClickArea.Attach(
                    hotspot.gameObject,
                    () => SelectArea(index),
                    () => FocusRow(enterRow));

                TextMeshProUGUI label = MenuUi.Text(
                    root, "Label", $"{i + 1:00}　{entry.pinLabel}", MenuTheme.TinySize,
                    MenuTheme.InkSoft, TextAlignmentOptions.Center);
                label.characterSpacing = 4f;
                label.enableWordWrapping = false;
                MenuUi.Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 8f), new Vector2(200f, 20f));

                pins.Add(new PinGroup
                {
                    Root = root,
                    Glow = glow,
                    Sprite = pinImage,
                    Hotspot = hotspot,
                    Label = label,
                });
            }
        }

        // ───────────────────────── 图例与行动 ─────────────────────────

        private void BuildLegend()
        {
            RectTransform card = MenuUi.SectionCard(
                Area, "Legend", new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-38f, 118f), new Vector2(246f, 172f), 96f);

            TextMeshProUGUI heading = MenuUi.Text(card, "Heading", "图例", MenuTheme.SmallSize, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 4f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -18f), new Vector2(160f, 24f));

            Image routeLine = MenuUi.Image(card, "Route", MenuArt.DashedLine, MenuUi.WithAlpha(MenuTheme.StampRed, 0.8f));
            MenuUi.Place(routeLine.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(20f, -58f), new Vector2(72f, 10f));
            TextMeshProUGUI routeText = MenuUi.Text(card, "RouteText", "进攻路线", MenuTheme.TinySize, MenuTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
            MenuUi.Place(routeText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(102f, -58f), new Vector2(130f, 20f));

            Image dot = MenuUi.Image(card, "Dot", MenuArt.Pin, Color.white);
            MenuUi.Place(dot.rectTransform, new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(52f, -92f), new Vector2(24f, 24f));
            TextMeshProUGUI dotText = MenuUi.Text(card, "DotText", "可选区域 / 撤离点", MenuTheme.TinySize, MenuTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
            MenuUi.Place(dotText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(102f, -92f), new Vector2(140f, 20f));

            Image scale = MenuUi.Image(card, "Scale", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.55f));
            MenuUi.Place(scale.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(20f, -128f), new Vector2(96f, 2f));
            TextMeshProUGUI scaleText = MenuUi.Text(card, "ScaleText", "0 —— 200m", MenuTheme.TinySize, MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            MenuUi.Place(scaleText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(126f, -128f), new Vector2(110f, 20f));
        }

        private void BuildActions()
        {
            MapEntry entry = MapTable.Get(selected);

            enterRow = null;
            enterRow = MenuButtonRow.Create(
                Area, "EnterRow", "▶", "开始行动",
                new Vector2(520f, 62f), StartAction, () => FocusRow(enterRow),
                entry != null ? entry.displayName : "开始行动",
                MenuTheme.ButtonSize, 200f);
            PlaceBottom(enterRow.Rect, new Vector2(40f, 44f), new Vector2(520f, 62f));
            AddRow(enterRow);

            MenuButtonRow backRow = null;
            backRow = MenuButtonRow.Create(
                Area, "BackRow", "ESC", "返回模式选择",
                new Vector2(420f, 54f), Back, () => FocusRow(backRow));
            PlaceBottom(backRow.Rect, new Vector2(40f, 0f), new Vector2(420f, 54f));
            AddRow(backRow);
        }

        private static void PlaceBottom(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private void StartAction()
        {
            Root.OpenLoading();
        }

        // ───────────────────────── 选择 ─────────────────────────

        /// <summary>切换当前区域：刷新任务卡与图钉状态，并把选择记到 MenuRoot/本机。</summary>
        public void SelectArea(int index)
        {
            int wrapped = MapTable.Wrap(index);
            if (wrapped == selected) return;

            selected = wrapped;
            Root?.SelectMap(wrapped);
            RefreshSelection();
        }

        /// <summary>当前选中的区域下标。</summary>
        public int SelectedArea => selected;

        private void RefreshSelection()
        {
            MapEntry entry = MapTable.Get(selected);
            if (entry == null) return;

            if (nameText != null) nameText.text = entry.displayName;
            if (regionText != null) regionText.text = entry.region;
            if (kickerText != null) kickerText.text = $"TACTICAL MAP // 可选区域 {selected + 1:00} / {MapTable.Count:00}";

            if (metaValues != null)
            {
                if (metaValues.Length > 0) metaValues[0].text = entry.threat;
                if (metaValues.Length > 1) metaValues[1].text = entry.squad;
                if (metaValues.Length > 2) metaValues[2].text = entry.weather;
                if (metaValues.Length > 3) metaValues[3].text = entry.infected;
            }

            if (enterRow != null) enterRow.SetValue(entry.displayName);

            for (int i = 0; i < pins.Count; i++)
            {
                bool active = i == selected;
                PinGroup pin = pins[i];

                if (pin.Sprite != null)
                {
                    pin.Sprite.color = active
                        ? Color.white
                        : new Color(0.62f, 0.62f, 0.62f, 0.85f);
                }

                if (pin.Label != null)
                {
                    pin.Label.color = active ? MenuTheme.StampRedSoft : MenuUi.WithAlpha(MenuTheme.InkSoft, 0.7f);
                    pin.Label.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
                }

                if (pin.Glow != null) pin.Glow.enabled = active;
                if (pin.Root != null) pin.Root.localScale = active ? Vector3.one * 1.08f : Vector3.one;
            }
        }

        /// <summary>←/→ 与 A/D 用来切换区域（本页没有需要微调的滑杆）。</summary>
        protected override void AdjustFocus(int direction)
        {
            SelectArea(selected + direction);
        }

        protected override void Update()
        {
            base.Update();

            if (pins.Count == 0) return;

            // 只有选中的图钉有呼吸光晕
            PinGroup pin = pins[Mathf.Clamp(selected, 0, pins.Count - 1)];
            if (pin.Glow == null) return;

            float pulse = 1f + Mathf.Sin(Time.unscaledTime * 2.4f) * 0.09f;
            pin.Glow.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
        }
    }
}
