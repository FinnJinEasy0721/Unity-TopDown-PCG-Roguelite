using TMPro;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 底部中间的武器槽栏：每个槽显示键位、3D 缩略图与武器名，当前槽高亮、空槽置灰。
    /// 缩略图由 <see cref="WeaponThumbnailRenderer"/> 渲染，面板本身不认识武器逻辑。
    /// </summary>
    public sealed class WeaponSlotsHudWidget : HudWidget
    {
        private const float CellWidth = 160f;
        private const float CellHeight = 92f;
        private const float CellGap = 8f;
        private const float ThumbWidth = 144f;
        private const float ThumbHeight = 47f;

        private sealed class SlotCell
        {
            public RectTransform Root;
            public UImage Fill;
            public UImage Border;
            public UImage TopBar;
            public RawImage Icon;
            public TMP_Text EmptyText;
            public TMP_Text Name;
            public TMP_Text Key;
            public WeaponDefinition Definition;
            public Vector2 BasePosition;
            public float Selected;
        }

        private RectTransform container;
        private TMP_Text header;
        private SlotCell[] cells;

        protected override void Build(RectTransform root)
        {
            container = HudUi.CreateRect(root, "WeaponSlots");
            HudUi.Place(container, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, HudTheme.CornerMargin), new Vector2(832f, 112f));

            header = HudUi.CreateText(container, "Header", Ctx.Font, "装备", HudTheme.LabelSize,
                HudTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            header.characterSpacing = 4f;
            HudUi.Place((RectTransform)header.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f),
                new Vector2(4f, 2f), new Vector2(240f, 14f));

            int count = Mathf.Max(0, Ctx.Model.SlotCount);
            if (count == 0)
            {
                container.gameObject.SetActive(false);
                return;
            }

            float totalWidth = count * CellWidth + (count - 1) * CellGap;
            container.sizeDelta = new Vector2(totalWidth, 112f);

            cells = new SlotCell[count];
            for (int i = 0; i < count; i++)
            {
                cells[i] = BuildCell(container, i);
            }
        }

        private SlotCell BuildCell(RectTransform parent, int index)
        {
            var cell = new SlotCell();
            float x = index * (CellWidth + CellGap);

            cell.Root = HudUi.CreateRect(parent, $"Slot{index + 1}");
            HudUi.Place(cell.Root, Vector2.zero, Vector2.zero, new Vector2(0f, 0f),
                new Vector2(x, 0f), new Vector2(CellWidth, CellHeight));
            cell.BasePosition = new Vector2(x, 0f);

            cell.Fill = HudUi.CreatePanel(cell.Root, "Panel", HudTheme.PanelFillIdle, HudTheme.PanelBorder, out cell.Border);

            cell.TopBar = HudUi.CreateImage(cell.Root, "TopBar", HudArt.White, HudTheme.Accent);
            HudUi.Place((RectTransform)cell.TopBar.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(44f, 3f));

            cell.Icon = HudUi.CreateRawImage(cell.Root, "Icon", null, new Color(1f, 1f, 1f, 0.45f));
            HudUi.Place((RectTransform)cell.Icon.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -9f), new Vector2(ThumbWidth, ThumbHeight));

            cell.EmptyText = HudUi.CreateText(cell.Root, "Empty", Ctx.Font, "空", HudTheme.LabelSize,
                HudTheme.TextFaint, TextAlignmentOptions.Center);
            cell.EmptyText.characterSpacing = 1f;
            HudUi.Place((RectTransform)cell.EmptyText.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -9f), new Vector2(ThumbWidth, ThumbHeight));

            var keyRoot = HudUi.CreateRect(cell.Root, "KeyCap");
            HudUi.Place(keyRoot, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(8f, 8f), new Vector2(16f, 16f));

            cell.Key = HudUi.CreateText(keyRoot, "Number", Ctx.Font, (index + 1).ToString(), 11f,
                HudTheme.TextPrimary, TextAlignmentOptions.Center);
            HudUi.Stretch((RectTransform)cell.Key.transform);

            cell.Name = HudUi.CreateText(cell.Root, "Name", Ctx.Font, "空", 13f,
                HudTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            HudUi.Place((RectTransform)cell.Name.transform,
                Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(30f, 7f), new Vector2(CellWidth - 38f, 20f));

            return cell;
        }

        protected override void Bind()
        {
            Ctx.Model.LoadoutChanged += RefreshAll;
        }

        public override void Dispose()
        {
            Ctx.Model.LoadoutChanged -= RefreshAll;
        }

        protected override void RefreshAll()
        {
            if (cells == null) return;

            for (int i = 0; i < cells.Length; i++)
            {
                SlotCell cell = cells[i];
                WeaponDefinition definition = Ctx.Model.GetSlot(i);

                if (!ReferenceEquals(definition, cell.Definition))
                {
                    cell.Definition = definition;
                    cell.Name.text = definition != null ? definition.DisplayName : "空";
                    cell.EmptyText.gameObject.SetActive(definition == null || definition.Prefab == null);
                    cell.Icon.texture = Ctx.Thumbnails != null ? Ctx.Thumbnails.GetIcon(definition) : null;
                    cell.Icon.gameObject.SetActive(cell.Icon.texture != null);
                }

                cell.Key.color = cell.Definition != null ? HudTheme.TextPrimary : HudTheme.TextFaint;
            }
        }

        public override void Tick(float deltaTime)
        {
            if (cells == null) return;

            int current = Ctx.Model.CurrentSlot;

            for (int i = 0; i < cells.Length; i++)
            {
                SlotCell cell = cells[i];
                float target = current == i ? 1f : 0f;
                cell.Selected = Mathf.MoveTowards(cell.Selected, target, deltaTime * 9f);

                float t = cell.Selected;
                bool empty = cell.Definition == null;

                Color borderColor = Color.Lerp(HudTheme.PanelBorder, HudTheme.PanelBorderActive, t);
                if (empty) borderColor.a *= 0.55f;
                cell.Border.color = borderColor;

                Color fillColor = Color.Lerp(HudTheme.PanelFillIdle, HudTheme.PanelFill, t);
                if (empty) fillColor.a *= 0.6f;
                cell.Fill.color = fillColor;

                Color barColor = HudTheme.Accent;
                barColor.a = t;
                cell.TopBar.color = barColor;

                if (cell.Icon.texture != null)
                {
                    Color iconColor = Color.white;
                    iconColor.a = Mathf.Lerp(0.58f, 1f, t);
                    cell.Icon.color = iconColor;
                }

                cell.Name.color = Color.Lerp(HudTheme.TextDim, HudTheme.TextPrimary, t);
                cell.EmptyText.color = Color.Lerp(HudTheme.TextFaint, HudTheme.TextDim, t);

                cell.Root.localScale = Vector3.one * (1f + 0.045f * t);
                cell.Root.anchoredPosition = cell.BasePosition + new Vector2(0f, 4f * t);
            }
        }
    }
}
