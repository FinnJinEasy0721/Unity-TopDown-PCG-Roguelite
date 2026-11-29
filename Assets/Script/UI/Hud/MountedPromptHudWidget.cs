using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 中下交互提示：靠近固定机枪时显示「F MOUNT ...」，使用中显示「F DISMOUNT」。
    /// 显隐由 <see cref="HudModel"/> 的炮台状态驱动，和射击/武器逻辑无耦合。
    /// </summary>
    public sealed class MountedPromptHudWidget : HudWidget
    {
        private CanvasGroup group;
        private RectTransform root;
        private TMP_Text label;
        private UImage border;
        private UImage keyBorder;
        private float targetAlpha;
        private string lastContent;

        protected override void Build(RectTransform parent)
        {
            root = HudUi.CreateRect(parent, "MountedPrompt");
            HudUi.Place(root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, HudTheme.CornerMargin + 124f), new Vector2(320f, 46f));

            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0f;

            HudUi.CreatePanel(root, "Panel", HudTheme.PanelFill, HudTheme.PanelBorder, out border);

            var keyRoot = HudUi.CreateRect(root, "KeyCap");
            HudUi.Place(keyRoot, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(9f, 9f), new Vector2(28f, 28f));
            HudUi.CreateImage(keyRoot, "Fill", HudArt.KeyFill, HudTheme.KeyCapFill, true);
            keyBorder = HudUi.CreateImage(keyRoot, "Border", HudArt.KeyBorder, HudTheme.Hazard, true);

            TMP_Text key = HudUi.CreateText(keyRoot, "Letter", Ctx.Font, "F", 15f,
                HudTheme.Hazard, TextAlignmentOptions.Center);
            HudUi.Stretch((RectTransform)key.transform);

            label = HudUi.CreateText(root, "Label", Ctx.Font, "使用机枪", 15f,
                HudTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 3f;
            HudUi.Place((RectTransform)label.transform,
                Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(48f, 9f), new Vector2(260f, 28f));
        }

        protected override void Bind()
        {
            Ctx.Model.StatusChanged += RefreshAll;
        }

        public override void Dispose()
        {
            Ctx.Model.StatusChanged -= RefreshAll;
        }

        protected override void RefreshAll()
        {
            if (label == null) return;

            bool mounted = Ctx.Model.IsMounted;
            bool canMount = Ctx.Model.NearbyMountedGun != null;
            targetAlpha = mounted || canMount ? 1f : 0f;

            string content;
            if (mounted)
            {
                content = "离开机枪";
                keyBorder.color = HudTheme.Accent;
            }
            else
            {
                string name = Ctx.Model.NearbyMountedGun != null && Ctx.Model.NearbyMountedGun.Definition != null
                    ? Ctx.Model.NearbyMountedGun.Definition.DisplayName
                    : string.Empty;
                content = string.IsNullOrEmpty(name) ? "使用机枪" : "使用 " + name;
                keyBorder.color = HudTheme.Hazard;
            }

            if (content == lastContent) return;
            lastContent = content;
            label.text = content;

            float width = Mathf.Max(240f, label.GetPreferredValues(content).x + 48f + 16f);
            root.sizeDelta = new Vector2(width, 46f);
            ((RectTransform)label.transform).sizeDelta = new Vector2(width - 48f - 14f, 28f);
        }

        public override void Tick(float deltaTime)
        {
            if (group == null) return;

            group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, deltaTime * 9f);
        }
    }
}
