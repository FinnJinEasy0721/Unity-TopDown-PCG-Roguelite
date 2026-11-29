using TopDown.Core;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 受击屏幕反馈：血溅贴图 + 红色暗角 + 指向伤害来源的弧形指示。
    /// 从旧的 PlayerDamageFeedbackHud 迁移而来，改为挂在 HUD 的 EffectLayer 下，
    /// 仍然只订阅 <see cref="HudModel.Damaged"/>。
    /// </summary>
    public sealed class DamageFeedbackHudWidget : HudWidget
    {
        private static readonly Color SplatColor = new Color(0.62f, 0.03f, 0.03f, 1f);
        private static readonly Color VignetteColor = new Color(0.55f, 0.02f, 0.02f, 1f);
        private static readonly Color ArcColor = new Color(0.95f, 0.15f, 0.10f, 1f);

        private const float SplatSeconds = 0.9f;
        private const float VignetteSeconds = 0.4f;
        private const float ArcSeconds = 0.85f;
        private const float SplatAlpha = 0.7f;
        private const float VignetteAlpha = 0.5f;
        private const float ArcAlpha = 0.9f;

        private RectTransform splatRect;
        private UImage splat;
        private UImage vignette;
        private RectTransform arcRect;
        private UImage arc;

        private float splatTimer;
        private float vignetteTimer;
        private float arcTimer;
        private float lastWidth;
        private float lastHeight;

        protected override void Build(RectTransform parent)
        {
            splatRect = HudUi.CreateRect(Ctx.EffectLayer, "BloodSplat");
            HudUi.Stretch(splatRect);
            splat = splatRect.gameObject.AddComponent<UImage>();
            splat.sprite = HudArt.Splatter;
            splat.color = new Color(1f, 1f, 1f, 0f);
            splat.raycastTarget = false;

            var vignetteRect = HudUi.CreateRect(Ctx.EffectLayer, "DamageVignette");
            HudUi.Stretch(vignetteRect);
            vignette = vignetteRect.gameObject.AddComponent<UImage>();
            vignette.sprite = HudArt.Vignette;
            vignette.color = new Color(1f, 1f, 1f, 0f);
            vignette.raycastTarget = false;

            arcRect = HudUi.CreateRect(Ctx.EffectLayer, "DamageArc");
            HudUi.Place(arcRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1000f, 1000f));
            arc = arcRect.gameObject.AddComponent<UImage>();
            arc.sprite = HudArt.Arc;
            arc.color = new Color(1f, 1f, 1f, 0f);
            arc.raycastTarget = false;
        }

        protected override void Bind()
        {
            Ctx.Model.Damaged += HandleDamaged;
        }

        public override void Dispose()
        {
            Ctx.Model.Damaged -= HandleDamaged;
        }

        private void HandleDamaged(DamageInfo info)
        {
            Camera viewCamera = Ctx.ViewCamera != null ? Ctx.ViewCamera : Camera.main;
            Vector3 origin = Ctx.Player != null ? Ctx.Player.position : Vector3.zero;

            Vector3 toSource = info.SourcePosition - origin;
            toSource.y = 0f;
            if (toSource.sqrMagnitude < 1e-4f)
            {
                toSource = -info.Direction;
                toSource.y = 0f;
            }

            float arcAngle = 0f;
            if (viewCamera != null && toSource.sqrMagnitude > 1e-4f)
            {
                Vector3 up = viewCamera.transform.up;
                up.y = 0f;
                Vector3 right = viewCamera.transform.right;
                right.y = 0f;

                if (up.sqrMagnitude > 1e-4f && right.sqrMagnitude > 1e-4f)
                {
                    up.Normalize();
                    right.Normalize();
                    arcAngle = Mathf.Atan2(Vector3.Dot(toSource, right), Vector3.Dot(toSource, up)) * Mathf.Rad2Deg;
                }
            }

            splatRect.localEulerAngles = new Vector3(0f, 0f, Random.Range(0f, 360f));
            splatRect.localScale = Vector3.one * Random.Range(0.95f, 1.12f);
            arcRect.localEulerAngles = new Vector3(0f, 0f, -arcAngle);

            // 飙血档位关掉时不再弹血溅与暗角；方向弧是受伤提示，保留
            bool blood = GameplaySettings.BloodEnabled;
            splatTimer = blood ? SplatSeconds : 0f;
            vignetteTimer = blood ? VignetteSeconds : 0f;
            arcTimer = ArcSeconds;
        }

        public override void Tick(float deltaTime)
        {
            if (splatTimer > 0f) splatTimer = Mathf.Max(0f, splatTimer - deltaTime);
            if (vignetteTimer > 0f) vignetteTimer = Mathf.Max(0f, vignetteTimer - deltaTime);
            if (arcTimer > 0f) arcTimer = Mathf.Max(0f, arcTimer - deltaTime);

            ApplyVisuals();
            ResizeArc();
        }

        private void ApplyVisuals()
        {
            float bloodScale = Mathf.Clamp(GameplaySettings.BloodScale, 0f, 1.25f);

            if (splat != null)
            {
                float t = Mathf.Clamp01(splatTimer / SplatSeconds);
                Color color = SplatColor;
                color.a = SplatAlpha * t * t * bloodScale;
                splat.color = color;
            }

            if (vignette != null)
            {
                float t = Mathf.Clamp01(vignetteTimer / VignetteSeconds);
                Color color = VignetteColor;
                color.a = VignetteAlpha * t * t * bloodScale;
                vignette.color = color;
            }

            if (arc != null)
            {
                float t = Mathf.Clamp01(arcTimer / ArcSeconds);
                Color color = ArcColor;
                color.a = ArcAlpha * t;
                arc.color = color;
            }
        }

        private void ResizeArc()
        {
            if (arcRect == null || Ctx.EffectLayer == null) return;

            Rect rect = Ctx.EffectLayer.rect;
            if (Mathf.Approximately(rect.width, lastWidth) && Mathf.Approximately(rect.height, lastHeight)) return;

            lastWidth = rect.width;
            lastHeight = rect.height;
            float size = Mathf.Min(rect.width, rect.height) * 1.12f;
            arcRect.sizeDelta = new Vector2(size, size);
        }
    }
}
