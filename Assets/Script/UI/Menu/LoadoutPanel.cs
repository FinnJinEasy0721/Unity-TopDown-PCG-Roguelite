using System.Collections.Generic;
using TMPro;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 面板四：装备配置。左侧 5 个槽位，中间 3D 预览台与性能参数，右侧是当前槽位可用的武器清单。
    /// 槽位有类别限制（1、2 长枪 / 3 手枪 / 4 重火力 / 5 任意），不符合的武器不显示；
    /// 同一把武器仍只能占用一个槽位。每次改动写入 PlayerPrefs，进入游戏由 PlayerLoadoutBootstrap 套用。
    /// </summary>
    public sealed class LoadoutPanel : MenuPanelBase
    {
        private const int SlotCount = PlayerLoadoutStore.SlotCount;

        private static readonly string[] SlotRoles = { "主武器", "副武器", "手枪", "重火力", "备用" };

        private static readonly string[] DefaultSlotWeapons =
        {
            "AK74", "M4_8", "M1911", string.Empty, "RPG7"
        };

        private static readonly string[] AttributeLabels =
        {
            "伤害", "射速", "弹匣", "换弹", "射程", "射击模式", "弹丸", "基础散布", "爆炸半径"
        };

        private readonly WeaponDefinition[] slots = new WeaponDefinition[SlotCount];
        private readonly List<WeaponDefinition> weapons = new List<WeaponDefinition>();
        private readonly List<WeaponDefinition> visibleWeapons = new List<WeaponDefinition>();
        private readonly List<MenuButtonRow> weaponRowObjects = new List<MenuButtonRow>();

        private MenuButtonRow[] slotRows;
        private readonly List<MenuButtonRow> weaponRows = new List<MenuButtonRow>();
        private TextMeshProUGUI[] roleLabels;
        private TextMeshProUGUI[] attributeValues;
        private TextMeshProUGUI previewName;
        private TextMeshProUGUI previewMeta;
        private TextMeshProUGUI weaponCountLabel;
        private TextMeshProUGUI weaponHintLabel;
        private Image[] legendChips;
        private TextMeshProUGUI[] legendLabels;
        private RectTransform weaponListParent;
        private MenuButtonRow clearRow;

        private WeaponPreviewStage preview;
        private int selectedSlot;
        private int firstSlotRow;
        private int firstWeaponRow;
        private int lastFocus = -2;

        public override string PanelTitle => "装备配置";

        protected override void Build()
        {
            LoadCatalog();
            LoadSlots();
            BuildHeader();
            BuildSlotColumn();
            BuildPreviewColumn();
            BuildWeaponColumn();
        }

        public override void OnShow()
        {
            LoadSlots();
            RebuildWeaponRows();
            RefreshAll();
            SetFocus(selectedSlot, true);
            lastFocus = FocusIndex;
        }

        protected override void Update()
        {
            base.Update();

            int focus = FocusIndex;
            if (focus == lastFocus) return;

            lastFocus = focus;

            int slot = SlotIndexFromRow(focus);
            if (slot >= 0 && slot != selectedSlot)
            {
                // 槽位类别不同才需要重建武器清单（1/2 都是长枪，来回切不抖）
                bool ruleChanged = PlayerLoadoutRules.CategoryForSlot(slot) != PlayerLoadoutRules.CategoryForSlot(selectedSlot);
                selectedSlot = slot;
                if (ruleChanged) RebuildWeaponRows();
            }

            // 焦点在右侧武器条目上时也要刷新，预览与性能参数才会跟着换枪
            RefreshAll();
        }

        // ───────────────────────── 数据 ─────────────────────────

        private void LoadCatalog()
        {
            weapons.Clear();
            WeaponCatalog catalog = Root != null ? Root.Catalog : null;
            if (catalog == null)
            {
                Debug.LogWarning($"[{nameof(LoadoutPanel)}] MenuRoot 未配置 WeaponCatalog，可选武器列表为空。", this);
                return;
            }

            for (int i = 0; i < catalog.Count; i++)
            {
                WeaponDefinition definition = catalog.Get(i);
                if (definition != null) weapons.Add(definition);
            }
        }

        private void LoadSlots()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                string saved = PlayerLoadoutStore.HasSavedLoadout
                    ? PlayerLoadoutStore.ReadSlot(i)
                    : DefaultSlotWeapons[i];

                slots[i] = string.IsNullOrEmpty(saved) ? null : ResolveWeapon(saved);
            }

            RemoveInvalidSlots();
        }

        /// <summary>旧存档里可能有不符合新槽位规则的武器，直接清空并写回。</summary>
        private void RemoveInvalidSlots()
        {
            bool changed = false;
            for (int i = 0; i < SlotCount; i++)
            {
                if (slots[i] == null) continue;
                if (PlayerLoadoutRules.IsAllowed(i, slots[i])) continue;
                slots[i] = null;
                changed = true;
            }

            if (changed) PersistSlots();
        }

        private WeaponDefinition ResolveWeapon(string assetName)
        {
            WeaponCatalog catalog = Root != null ? Root.Catalog : null;
            return catalog != null ? catalog.Find(assetName) : null;
        }

        // ───────────────────────── 布局 ─────────────────────────

        private void BuildHeader()
        {
            TextMeshProUGUI title = MenuUi.Text(
                Area, "Title", "装备配置", 34f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 6f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -6f), new Vector2(420f, 44f));

            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "LOADOUT // 1·2 长枪　3 手枪　4 重火力　5 任意", 17f,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.92f), TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 2.5f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -50f), new Vector2(900f, 24f));

            Image rule = MenuUi.Image(Area, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.4f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(4f, -76f), new Vector2(520f, 7f));
        }

        private void BuildSlotColumn()
        {
            RectTransform column = MenuUi.Rect(
                Area, "SlotColumn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -96f), new Vector2(470f, 640f));

            TextMeshProUGUI heading = MenuUi.Text(
                column, "Heading", "列装方案", 28f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 4f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(320f, 38f));

            TextMeshProUGUI kicker = MenuUi.Text(
                column, "Kicker", "点击槽位后再到右侧选枪", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 2f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -38f), new Vector2(440f, 20f));

            Image rule = MenuUi.Image(column, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.32f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(2f, -64f), new Vector2(360f, 7f));

            slotRows = new MenuButtonRow[SlotCount];
            roleLabels = new TextMeshProUGUI[SlotCount];
            firstSlotRow = RowCount;

            for (int i = 0; i < SlotCount; i++)
            {
                int slotIndex = i;
                float y = -88f - i * 72f;

                TextMeshProUGUI role = MenuUi.Text(
                    column, "Role" + i, SlotRoles[i], MenuTheme.SmallSize,
                    MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
                role.characterSpacing = 2f;
                MenuUi.Place(role.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, y), new Vector2(92f, 32f));
                roleLabels[i] = role;

                MenuButtonRow row = null;
                row = MenuButtonRow.Create(
                    column,
                    "Slot" + i,
                    (i + 1).ToString("00"),
                    "空槽",
                    new Vector2(370f, 58f),
                    () => SelectSlot(slotIndex),
                    () => FocusRow(row),
                    "—",
                    26f,
                    116f);
                MenuUi.Place(row.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(96f, y), new Vector2(370f, 58f));

                AddRow(row);
                slotRows[i] = row;
            }

            float actionsY = -88f - SlotCount * 72f - 20f;

            clearRow = null;
            clearRow = MenuButtonRow.Create(
                column, "ClearRow", "DEL", "清空当前槽位",
                new Vector2(466f, 54f), ClearSelectedSlot, () => FocusRow(clearRow));
            MenuUi.Place(clearRow.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, actionsY), new Vector2(466f, 54f));
            AddRow(clearRow);

            MenuButtonRow backRow = null;
            backRow = MenuButtonRow.Create(
                column, "BackRow", "ESC", "返回主菜单",
                new Vector2(466f, 54f), Back, () => FocusRow(backRow));
            MenuUi.Place(backRow.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, actionsY - 64f), new Vector2(466f, 54f));
            AddRow(backRow);
        }

        private void BuildPreviewColumn()
        {
            RectTransform column = MenuUi.Rect(
                Area, "PreviewColumn", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -96f), new Vector2(470f, 700f));

            RectTransform card = MenuUi.SectionCard(
                column, "PreviewCard", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(470f, 290f), 140f);

            // 冷灰展台底：比卡片亮一档，浅色/深色枪身都能从底上分出来
            Image photo = MenuUi.Image(card, "Photo", null, new Color(0.30f, 0.31f, 0.32f, 1f));
            MenuUi.Fill(photo.rectTransform, 18f, 18f, 18f, 52f);

            var stageObject = new GameObject("WeaponPreviewStage");
            stageObject.transform.SetParent(card, false);
            preview = stageObject.AddComponent<WeaponPreviewStage>();
            preview.Build();

            var rawObject = new GameObject("PreviewImage", typeof(RectTransform), typeof(RawImage));
            rawObject.transform.SetParent(card, false);
            var rawImage = rawObject.GetComponent<RawImage>();
            rawImage.texture = preview.Target;
            rawImage.color = Color.white;
            rawImage.raycastTarget = false;
            MenuUi.Fill((RectTransform)rawObject.transform, 28f, 28f, 26f, 60f);

            Image vignette = MenuUi.Image(card, "PhotoVignette", MenuArt.Vignette, new Color(1f, 1f, 1f, 0.32f));
            MenuUi.Fill(vignette.rectTransform, 28f, 28f, 26f, 60f);

            TextMeshProUGUI corner = MenuUi.Text(
                card, "Corner", "MODEL VIEW", MenuTheme.TinySize,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.75f), TextAlignmentOptions.TopRight);
            corner.characterSpacing = 5f;
            MenuUi.Place(corner.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -28f), new Vector2(220f, 20f));

            previewName = MenuUi.Text(
                card, "Name", "未选择", 24f, MenuTheme.Ink, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
            previewName.characterSpacing = 2f;
            MenuUi.Place(previewName.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30f, 20f), new Vector2(300f, 28f));

            previewMeta = MenuUi.Text(
                card, "Meta", "EMPTY SLOT", MenuTheme.TinySize,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.85f), TextAlignmentOptions.BottomRight);
            previewMeta.characterSpacing = 3f;
            MenuUi.Place(previewMeta.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 22f), new Vector2(240f, 22f));

            BuildAttributes(column, -306f);
        }

        private void BuildAttributes(RectTransform column, float top)
        {
            TextMeshProUGUI heading = MenuUi.Text(
                column, "AttrHeading", "性能参数", 24f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 4f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, top), new Vector2(300f, 32f));

            Image rule = MenuUi.Image(column, "AttrRule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.32f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(2f, top - 26f), new Vector2(360f, 7f));

            attributeValues = new TextMeshProUGUI[AttributeLabels.Length];
            for (int i = 0; i < AttributeLabels.Length; i++)
            {
                float y = top - 44f - i * 31f;

                TextMeshProUGUI label = MenuUi.Text(
                    column, "Attr" + i, AttributeLabels[i], MenuTheme.SmallSize, MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
                label.characterSpacing = 2f;
                MenuUi.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, y), new Vector2(220f, 28f));

                TextMeshProUGUI value = MenuUi.Text(
                    column, "AttrValue" + i, "—", MenuTheme.SmallSize, MenuTheme.Ink, TextAlignmentOptions.MidlineRight);
                MenuUi.Place(value.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-4f, y), new Vector2(240f, 28f));
                attributeValues[i] = value;

                if (i < AttributeLabels.Length - 1)
                {
                    Image line = MenuUi.Image(column, "AttrLine" + i, MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.09f));
                    MenuUi.Place(line.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(4f, y - 15f), new Vector2(462f, 6f));
                }
            }
        }

        private void BuildWeaponColumn()
        {
            RectTransform column = MenuUi.Rect(
                Area, "WeaponColumn", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -96f), new Vector2(500f, 700f));
            weaponListParent = column;

            TextMeshProUGUI heading = MenuUi.Text(
                column, "Heading", "可选武器", 28f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 4f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(300f, 38f));

            weaponCountLabel = MenuUi.Text(
                column, "Count", "00", 24f,
                MenuTheme.StampRedSoft, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            MenuUi.Place(weaponCountLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(168f, 0f), new Vector2(60f, 38f));

            weaponHintLabel = MenuUi.Text(
                column, "Kicker", "点击或按 Enter 装备到当前槽位", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            weaponHintLabel.characterSpacing = 2f;
            MenuUi.Place(weaponHintLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -38f), new Vector2(470f, 20f));

            Image rule = MenuUi.Image(column, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.32f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(2f, -64f), new Vector2(400f, 7f));

            firstWeaponRow = RowCount;
            RebuildWeaponRows();

            TextMeshProUGUI footer = MenuUi.Text(
                column, "Footer", "灰色条目已被其它槽位占用", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.BottomLeft);
            footer.characterSpacing = 2f;
            MenuUi.Place(footer.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(2f, 8f), new Vector2(420f, 20f));

            BuildSlotLegend(column);
        }

        /// <summary>列底的槽位类别速查条：一眼看出每个槽位要选什么类别的枪。</summary>
        private void BuildSlotLegend(RectTransform column)
        {
            TextMeshProUGUI heading = MenuUi.Text(
                column, "LegendHeading", "槽位类别", 15f,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.85f), TextAlignmentOptions.BottomLeft);
            heading.characterSpacing = 3f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(2f, 72f), new Vector2(200f, 20f));

            const float chipWidth = 94f;
            const float gap = 6f;

            legendChips = new Image[SlotCount];
            legendLabels = new TextMeshProUGUI[SlotCount];

            for (int i = 0; i < SlotCount; i++)
            {
                RectTransform chip = MenuUi.Rect(
                    column, "LegendChip" + i, new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(2f + i * (chipWidth + gap), 34f), new Vector2(chipWidth, 30f));

                Image back = MenuUi.Image(chip, "Back", null, new Color(1f, 1f, 1f, 0f));
                MenuUi.Fill(back.rectTransform);
                legendChips[i] = back;

                TextMeshProUGUI index = MenuUi.Text(
                    chip, "Index", (i + 1).ToString("00"), 13f, MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
                MenuUi.Place(index.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(24f, 24f));

                TextMeshProUGUI name = MenuUi.Text(
                    chip, "Name", PlayerLoadoutRules.CategoryName(PlayerLoadoutRules.CategoryForSlot(i)),
                    16f, MenuUi.WithAlpha(MenuTheme.InkSoft, 0.68f), TextAlignmentOptions.MidlineLeft);
                MenuUi.Place(name.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(chipWidth - 34f, 24f));
                legendLabels[i] = name;

                Image rule = MenuUi.Image(chip, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.12f));
                MenuUi.Place(rule.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(2f, 3f), new Vector2(chipWidth - 6f, 6f));
            }
        }

        /// <summary>按当前槽位的类别重建武器清单（不符合的武器直接不出现）。</summary>
        private void RebuildWeaponRows()
        {
            if (weaponListParent == null) return;

            TrimRows(firstWeaponRow);

            foreach (MenuButtonRow row in weaponRowObjects)
            {
                if (row == null) continue;
                // 先隐藏再销毁，避免新行与旧行在同一帧重叠
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }

            weaponRowObjects.Clear();
            weaponRows.Clear();
            visibleWeapons.Clear();

            WeaponCategory? rule = PlayerLoadoutRules.CategoryForSlot(selectedSlot);

            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponDefinition definition = weapons[i];
                if (rule.HasValue && definition.Category != rule.Value) continue;
                visibleWeapons.Add(definition);
            }

            // 条目少时把行距拉开，避免下方留下大片空白；8 把时收紧，保证不撞到速查条
            float spacing = visibleWeapons.Count > 1
                ? Mathf.Clamp(470f / (visibleWeapons.Count - 1), 62f, 92f)
                : 92f;

            for (int i = 0; i < visibleWeapons.Count; i++)
            {
                int weaponIndex = i;
                WeaponDefinition definition = visibleWeapons[i];
                float y = -84f - i * spacing;

                MenuButtonRow row = null;
                row = MenuButtonRow.Create(
                    weaponListParent,
                    "Weapon" + i,
                    (i + 1).ToString("00"),
                    definition.DisplayName,
                    new Vector2(496f, 54f),
                    () => AssignWeapon(weaponIndex),
                    () => FocusRow(row),
                    DescribeLine(definition),
                    25f,
                    214f);
                MenuUi.Place(row.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, y), new Vector2(496f, 54f));

                AddRow(row);
                weaponRowObjects.Add(row);
                weaponRows.Add(row);
            }

            if (weaponCountLabel != null) weaponCountLabel.text = visibleWeapons.Count.ToString("00");
            if (weaponHintLabel != null)
            {
                weaponHintLabel.text = rule.HasValue
                    ? $"当前槽位仅限{PlayerLoadoutRules.CategoryName(rule)} · 点击或按 Enter 装备"
                    : "当前槽位不限类别 · 点击或按 Enter 装备";
            }
        }

        // ───────────────────────── 交互 ─────────────────────────

        private void SelectSlot(int index)
        {
            int slot = Mathf.Clamp(index, 0, SlotCount - 1);
            bool ruleChanged = slot != selectedSlot
                && PlayerLoadoutRules.CategoryForSlot(slot) != PlayerLoadoutRules.CategoryForSlot(selectedSlot);
            selectedSlot = slot;

            if (ruleChanged) RebuildWeaponRows();
            RefreshAll();
        }

        private void AssignWeapon(int weaponIndex)
        {
            if (weaponIndex < 0 || weaponIndex >= visibleWeapons.Count) return;

            WeaponDefinition definition = visibleWeapons[weaponIndex];
            if (definition == null || !PlayerLoadoutRules.IsAllowed(selectedSlot, definition)) return;
            if (IsTakenElsewhere(definition)) return;

            slots[selectedSlot] = definition;
            PersistSlots();
            RefreshAll();
        }

        private void ClearSelectedSlot()
        {
            slots[selectedSlot] = null;
            PersistSlots();
            RefreshAll();
        }

        /// <summary>把当前 5 个槽位整体落盘。</summary>
        private void PersistSlots()
        {
            var names = new string[SlotCount];
            for (int i = 0; i < SlotCount; i++) names[i] = slots[i] != null ? slots[i].name : string.Empty;
            PlayerLoadoutStore.WriteAll(names);
        }

        private bool IsTakenElsewhere(WeaponDefinition definition)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (i != selectedSlot && slots[i] == definition) return true;
            }
            return false;
        }

        private int SlotIndexFromRow(int row)
        {
            int index = row - firstSlotRow;
            return index >= 0 && index < SlotCount ? index : -1;
        }

        private int WeaponIndexFromRow(int row)
        {
            int index = row - firstWeaponRow;
            return index >= 0 && index < visibleWeapons.Count ? index : -1;
        }

        // ───────────────────────── 刷新 ─────────────────────────

        private void RefreshAll()
        {
            RefreshSlotRows();
            RefreshRoleLabels();
            RefreshWeaponRows();
            RefreshSlotLegend();
            UpdatePreview();
        }

        private void RefreshSlotRows()
        {
            if (slotRows == null) return;

            for (int i = 0; i < slotRows.Length; i++)
            {
                WeaponDefinition definition = slots[i];
                slotRows[i].SetText(definition != null ? definition.DisplayName : "空槽");
                slotRows[i].SetValue(
                    definition != null
                        ? ShortCategory(definition)
                        : PlayerLoadoutRules.CategoryName(PlayerLoadoutRules.CategoryForSlot(i)));
            }

            if (clearRow != null) clearRow.SetInteractable(slots[selectedSlot] != null);
        }

        private void RefreshRoleLabels()
        {
            if (roleLabels == null) return;

            for (int i = 0; i < roleLabels.Length; i++)
            {
                bool active = i == selectedSlot;
                roleLabels[i].color = active ? MenuTheme.StampRedSoft : MenuTheme.InkFaint;
                roleLabels[i].fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
            }
        }

        private void RefreshWeaponRows()
        {
            if (weaponRows.Count == 0) return;

            for (int i = 0; i < weaponRows.Count && i < visibleWeapons.Count; i++)
            {
                WeaponDefinition definition = visibleWeapons[i];
                bool usedElsewhere = IsTakenElsewhere(definition);
                weaponRows[i].SetInteractable(!usedElsewhere);
                weaponRows[i].SetValue(usedElsewhere ? "已占用" : DescribeLine(definition));
            }
        }

        private void RefreshSlotLegend()
        {
            if (legendChips == null) return;

            for (int i = 0; i < legendChips.Length; i++)
            {
                bool active = i == selectedSlot;
                legendChips[i].color = new Color(MenuTheme.StampRed.r, MenuTheme.StampRed.g, MenuTheme.StampRed.b, active ? 0.10f : 0f);
                legendLabels[i].color = active ? MenuTheme.StampRedSoft : MenuUi.WithAlpha(MenuTheme.InkSoft, 0.68f);
                legendLabels[i].fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
            }
        }

        private void UpdatePreview()
        {
            WeaponDefinition definition = FocalWeapon();

            if (preview != null) preview.SetWeapon(definition);
            if (previewName != null) previewName.text = definition != null ? definition.DisplayName : "未选择";
            if (previewMeta != null) previewMeta.text = definition != null ? DescribeLine(definition) : "EMPTY SLOT";

            UpdateAttributes(definition);
        }

        private WeaponDefinition FocalWeapon()
        {
            int row = FocusIndex;
            int weaponIndex = WeaponIndexFromRow(row);
            if (weaponIndex >= 0) return visibleWeapons[weaponIndex];

            int slotIndex = SlotIndexFromRow(row);
            if (slotIndex >= 0) return slots[slotIndex];

            return slots[selectedSlot];
        }

        private void UpdateAttributes(WeaponDefinition definition)
        {
            if (attributeValues == null) return;

            if (definition == null)
            {
                for (int i = 0; i < attributeValues.Length; i++) attributeValues[i].text = "—";
                return;
            }

            WeaponCombatData combat = definition.Combat;
            attributeValues[0].text = combat.Pellets > 1 ? $"{combat.Damage:0} × {combat.Pellets}" : $"{combat.Damage:0}";
            attributeValues[1].text = $"{combat.RoundsPerMinute:0} 发 / 分";
            attributeValues[2].text = $"{combat.MagazineSize} 发";
            attributeValues[3].text = $"{combat.ReloadSeconds:0.0} s";
            attributeValues[4].text = $"{combat.Range:0} m";
            attributeValues[5].text = FireModeName(combat.FireMode);
            attributeValues[6].text = $"{combat.Pellets} 颗";
            attributeValues[7].text = $"{combat.BaseSpreadDegrees:0.0}°";
            attributeValues[8].text = combat.HasExplosion ? $"{combat.ExplosionRadius:0.0} m" : "—";
        }

        // ───────────────────────── 文案 ─────────────────────────

        private static string FireModeName(WeaponFireMode mode)
        {
            switch (mode)
            {
                case WeaponFireMode.FullAuto: return "全自动";
                case WeaponFireMode.SemiAuto: return "半自动";
                default: return "单发";
            }
        }

        private static string ShortCategory(WeaponDefinition definition)
        {
            WeaponCombatData combat = definition.Combat;
            if (combat.IsProjectile) return "发射器";
            if (combat.Pellets > 1) return "霰弹枪";

            switch (definition.Category)
            {
                case WeaponCategory.Pistol:
                    return "手枪";
                case WeaponCategory.Heavy:
                    return combat.MagazineSize >= 90 ? "机枪" : "狙击枪";
                default:
                    return combat.AudioKind == WeaponAudioKind.Pistol ? "冲锋枪" : "步枪";
            }
        }

        private static string DescribeLine(WeaponDefinition definition)
        {
            WeaponCombatData combat = definition.Combat;
            string mode = FireModeName(combat.FireMode);
            // 间隔号不留空格：等宽字体下整串会撑出列表行的宽度而换行
            return $"{ShortCategory(definition)}·{combat.Damage:0} 伤·{mode}";
        }
    }
}
