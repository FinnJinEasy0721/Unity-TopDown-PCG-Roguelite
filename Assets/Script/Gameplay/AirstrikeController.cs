using System;
using TMPro;
using TopDown.Controls;
using TopDown.Core;
using TopDown.Interaction;
using TopDown.Player;
using TopDown.UI.Hud;
using TopDown.UI.Radial;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.Gameplay
{
    /// <summary>
    /// 空投呼叫器：轮盘选中「呼叫空投」后进入选点阶段。
    ///
    /// 选点阶段玩家仍可移动，但开火/瞄准被组合根抑制（左键用于投放、右键取消）。
    /// 落点限制：只接受地面/路面（法线朝上且高度 ≤ 0.45m），距玩家 3~35m。
    /// 投放成功后立刻开始 180 秒冷却，并生成 20 秒红烟 + 从高空坠落的空投箱。
    /// </summary>
    [DefaultExecutionOrder(60)]
    [DisallowMultipleComponent]
    public sealed class AirstrikeController : MonoBehaviour
    {
        [Header("空投")]
        [SerializeField] private GameObject airdropPrefab;
        [SerializeField] private float cooldownSeconds = 180f;
        [SerializeField] private float minRange = 3f;
        [SerializeField] private float maxRange = 35f;
        [Tooltip("落点允许的最大地面高度：路面与人行道 0.15m，留余量到 0.45m")]
        [SerializeField] private float maxGroundHeight = 0.45f;
        [Tooltip("地面法线的最小竖直分量，低于它视为墙面/斜面")]
        [SerializeField, Range(0.1f, 1f)] private float minGroundNormal = 0.55f;

        [Header("坠落")]
        [SerializeField] private float skyHeight = 30f;
        [SerializeField] private float fallMinSeconds = 5f;
        [SerializeField] private float fallMaxSeconds = 9f;
        [SerializeField] private float smokeSeconds = 20f;
        [Tooltip("空投箱落地点相对红烟中心的水平偏移范围（米）")]
        [SerializeField] private float crateOffsetMin = 1.2f;
        [SerializeField] private float crateOffsetMax = 2.4f;

        [Header("引用（留空自动查找）")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private PlayerWeaponLoadout loadout;
        [SerializeField] private PlayerWeaponView weaponView;
        [SerializeField] private PlayerHealth health;
        [SerializeField] private LayerMask groundMask = Physics.DefaultRaycastLayers;

        private const int RaycastBufferSize = 16;
        private const int CursorSortingOrder = 200;

        private readonly RaycastHit[] hits = new RaycastHit[RaycastBufferSize];

        private Canvas cursorCanvas;
        private RectTransform cursorRect;
        private RectTransform pulseRing;
        private UImage pulseRingImage;
        private UImage arrow;
        private TMP_Text hint;
        private TMP_Text invalidLabel;
        private float pulseTime;

        private Camera viewCamera;
        private bool targeting;
        private int targetingStartFrame = -1;
        private float nextAvailableTime;
        private Vector2 lastPointer;

        /// <summary>是否正在选点。</summary>
        public bool IsTargeting => targeting;

        /// <summary>距离下一次可呼叫还剩多少秒（0 表示可用）。用游戏时间，暂停时不会偷跑冷却。</summary>
        public float CooldownRemaining => Mathf.Max(0f, nextAvailableTime - Time.time);

        public bool IsOnCooldown => Time.time < nextAvailableTime;

        private void Awake()
        {
            if (loadout == null) loadout = GetComponent<PlayerWeaponLoadout>();
            if (weaponView == null) weaponView = GetComponent<PlayerWeaponView>();
            if (health == null) health = GetComponent<PlayerHealth>();

            BuildCursor();
            HideCursor();
        }

        private void OnDisable()
        {
            if (targeting) CancelTargeting();
        }

        private void OnDestroy()
        {
            if (targeting)
            {
                Cursor.visible = loadout == null || !loadout.IsArmed;
            }
        }

        // ───────────────────────── 对外 API ─────────────────────────

        public void BeginTargeting()
        {
            if (targeting || IsOnCooldown) return;
            if (health != null && health.IsDead) return;
            if (airdropPrefab == null)
            {
                Debug.LogError($"[{nameof(AirstrikeController)}] 未指定空投箱预制体，无法呼叫空投。", this);
                return;
            }

            viewCamera = Camera.main != null ? Camera.main : FindObjectOfType<Camera>();
            if (viewCamera == null)
            {
                Debug.LogError($"[{nameof(AirstrikeController)}] 找不到相机，无法选点。", this);
                return;
            }

            targeting = true;
            targetingStartFrame = Time.frameCount;
            pulseTime = 0f;
            lastPointer = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;

            // 选点期间放下瞄准姿势，准星由组合根隐藏
            if (weaponView != null) weaponView.SetAiming(false);

            Cursor.visible = false;
            if (cursorCanvas != null) cursorCanvas.gameObject.SetActive(true);
            UpdateCursor(lastPointer, false);
        }

        public void CancelTargeting()
        {
            if (!targeting) return;

            targeting = false;
            HideCursor();

            // 暂停菜单/文书/弹窗可能刚刚接管了光标与 HUD，这时不要把系统光标重新压掉
            if (GameplayLock.IsLocked) return;

            Cursor.visible = loadout == null || !loadout.IsArmed;
        }

        /// <summary>
        /// 屏幕坐标 → 合法落点。只接受最近的那个非玩家碰撞体：
        /// 点到墙、楼顶、车顶或空中都会失败，不会「穿过去找后面的地面」。
        /// </summary>
        public bool TryGetLandingPoint(Vector2 screenPosition, out Vector3 point)
        {
            point = Vector3.zero;

            Camera camera = viewCamera != null ? viewCamera : Camera.main;
            if (camera == null) return false;

            Ray ray = camera.ScreenPointToRay(screenPosition);
            int count = Physics.RaycastNonAlloc(ray, hits, 300f, groundMask, QueryTriggerInteraction.Ignore);
            if (count <= 0) return false;

            RaycastHit nearest = default;
            float best = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null) continue;
                if (hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.distance >= best) continue;

                best = hit.distance;
                nearest = hit;
                found = true;
            }

            if (!found) return false;

            if (nearest.normal.y < minGroundNormal) return false;
            if (nearest.point.y > maxGroundHeight) return false;

            Vector3 delta = nearest.point - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            if (distance < minRange || distance > maxRange) return false;

            point = nearest.point;
            return true;
        }

        /// <summary>
        /// 直接在世界坐标投放（测试、剧情或后续 AI 用）。
        /// 向下重新贴合一次地面，再走与鼠标投放相同的校验。
        /// </summary>
        public bool TryPlaceAt(Vector3 point)
        {
            if (IsOnCooldown || airdropPrefab == null) return false;

            Vector3 normal = Vector3.up;
            if (Physics.Raycast(point + Vector3.up * 3f, Vector3.down, out RaycastHit ground, 8f,
                    groundMask, QueryTriggerInteraction.Ignore))
            {
                point = ground.point;
                normal = ground.normal;
            }

            if (!IsValidLanding(point, normal)) return false;

            CallAirstrike(point);
            return true;
        }

        // ───────────────────────── 更新 ─────────────────────────

        private void Update()
        {
            if (!targeting) return;

            if (GameplayLock.IsLocked || (health != null && health.IsDead))
            {
                CancelTargeting();
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            // 组合根每帧会把准星切到「空手」状态，而 CrosshairHud 会顺手把系统光标打开；
            // 这里持续压住系统光标，只留下我们自己画的向下箭头。
            Cursor.visible = false;

            lastPointer = mouse.position.ReadValue();

            bool valid = TryGetLandingPoint(lastPointer, out Vector3 landing);
            UpdateCursor(lastPointer, valid);
            AnimateCursor(valid);

            if (Time.frameCount == targetingStartFrame) return;

            if (mouse.rightButton.wasPressedThisFrame)
            {
                CancelTargeting();
                return;
            }

            if (!mouse.leftButton.wasPressedThisFrame) return;

            if (valid)
            {
                CallAirstrike(landing);
                return;
            }

            // 点击无效位置：红色提示闪一下，保持选点状态
            if (invalidLabel != null)
            {
                invalidLabel.gameObject.SetActive(true);
                invalidLabel.text = "无效落点 —— 只能投放在 3~35m 内的地面";
            }
        }

        private bool IsValidLanding(Vector3 point, Vector3 normal)
        {
            if (normal.y < minGroundNormal) return false;
            if (point.y > maxGroundHeight) return false;

            Vector3 delta = point - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            return distance >= minRange && distance <= maxRange;
        }

        private void CallAirstrike(Vector3 point)
        {
            nextAvailableTime = Time.time + Mathf.Max(0f, cooldownSeconds);

            AirdropSmoke.Create(point, smokeSeconds);

            Vector2 offset = UnityEngine.Random.insideUnitCircle;
            if (offset.sqrMagnitude < 0.0001f) offset = Vector2.right;
            offset = offset.normalized * UnityEngine.Random.Range(crateOffsetMin, Mathf.Max(crateOffsetMin, crateOffsetMax));

            Vector3 landing = point + new Vector3(offset.x, 0f, offset.y);

            // 落点离玩家太近时把偏移翻到另一侧：3m 的最短投放距离 + 2.4m 的箱体偏移
            // 有可能让箱体正好砸在玩家头上。
            Vector3 toPlayer = landing - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.magnitude < 1.2f)
            {
                landing = point - new Vector3(offset.x, 0f, offset.y);
            }

            if (Physics.Raycast(landing + Vector3.up * 3f, Vector3.down, out RaycastHit ground, 8f,
                    groundMask, QueryTriggerInteraction.Ignore))
            {
                landing.y = ground.point.y;
            }
            else
            {
                landing.y = point.y;
            }

            GameObject instance = Instantiate(airdropPrefab, landing, airdropPrefab.transform.rotation);
            instance.name = "AirdropSupply";

            AirdropCrate crate = instance.GetComponent<AirdropCrate>();
            if (crate == null)
            {
                Debug.LogError($"[{nameof(AirstrikeController)}] 空投预制体上没有 {nameof(AirdropCrate)} 组件。", this);
                Destroy(instance);
                CancelTargeting();
                return;
            }

            float duration = UnityEngine.Random.Range(
                Mathf.Max(0.5f, Mathf.Min(fallMinSeconds, fallMaxSeconds)),
                Mathf.Max(fallMinSeconds, fallMaxSeconds));

            crate.BeginDrop(landing, Mathf.Max(2f, skyHeight), duration);
            CancelTargeting();
        }

        // ───────────────────────── 软件光标 ─────────────────────────

        private void BuildCursor()
        {
            var canvasObject = new GameObject("AirstrikeCursorCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CursorSortingOrder;
            cursorCanvas = canvas;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            RectTransform root = (RectTransform)canvasObject.transform;

            // 落点脉冲环：跟着鼠标位置，用缩放+淡出提示「这里可以投」
            pulseRing = HudUi.CreateRect(root, "PulseRing");
            HudUi.Place(pulseRing, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(96f, 96f));
            pulseRingImage = HudUi.CreateImage(pulseRing, "Ring", RadialMenuArt.TargetRing,
                new Color(1f, 1f, 1f, 0f));
            HudUi.Stretch(pulseRingImage.rectTransform);

            cursorRect = HudUi.CreateRect(root, "Arrow");
            HudUi.Place(cursorRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.04f),
                Vector2.zero, new Vector2(84f, 84f));

            arrow = HudUi.CreateImage(cursorRect, "Image", RadialMenuArt.ArrowValid, Color.white);
            HudUi.Stretch(arrow.rectTransform);

            hint = HudUi.CreateText(root, "Hint", font, "左键投放空投　·　右键取消", 18f,
                HudTheme.TextPrimary, TextAlignmentOptions.Center);
            hint.characterSpacing = 1f;
            HudUi.Place((RectTransform)hint.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 238f), new Vector2(900f, 26f));

            invalidLabel = HudUi.CreateText(root, "Invalid", font, "无效落点 —— 只能投放在 3~35m 内的地面", 16f,
                HudTheme.Accent, TextAlignmentOptions.Center);
            HudUi.Place((RectTransform)invalidLabel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 276f), new Vector2(900f, 24f));
        }

        private void UpdateCursor(Vector2 screenPosition, bool valid)
        {
            if (cursorCanvas == null || cursorRect == null) return;

            if (!cursorCanvas.gameObject.activeSelf) cursorCanvas.gameObject.SetActive(true);

            RectTransform root = (RectTransform)cursorCanvas.transform;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenPosition, null, out Vector2 local))
            {
                cursorRect.anchoredPosition = local;
                if (pulseRing != null) pulseRing.anchoredPosition = local;
            }

            if (arrow != null)
            {
                arrow.sprite = valid ? RadialMenuArt.ArrowValid : RadialMenuArt.ArrowInvalid;
                arrow.color = valid ? Color.white : new Color(1f, 0.85f, 0.82f, 1f);
            }

            if (invalidLabel != null) invalidLabel.gameObject.SetActive(!valid);
            if (invalidLabel != null && !valid)
            {
                invalidLabel.text = "无效落点 —— 只能投放在 3~35m 内的地面";
                invalidLabel.color = new Color(HudTheme.Accent.r, HudTheme.Accent.g, HudTheme.Accent.b, 0.9f);
            }

            if (hint != null)
            {
                hint.color = valid ? HudTheme.TextPrimary : HudTheme.TextFaint;
            }
        }

        /// <summary>
        /// 选点光标的动效：箭头亮度呼吸 + 落点脉冲环扩散。
        /// 奖励面板打开时 timeScale=0，但这里用 unscaledDeltaTime，任何时候都不会定住。
        /// </summary>
        private void AnimateCursor(bool valid)
        {
            pulseTime += Time.unscaledDeltaTime;

            if (pulseRing != null)
            {
                float t = Mathf.Repeat(pulseTime / 1.1f, 1f);
                float scale = Mathf.Lerp(0.55f, 1.5f, t);
                pulseRing.localScale = new Vector3(scale, scale, 1f);

                if (pulseRingImage != null)
                {
                    // 合法用工业黄、非法用警戒红：亮路面上的白色细环几乎看不见
                    Color ringColor = valid
                        ? new Color(HudTheme.Hazard.r, HudTheme.Hazard.g, HudTheme.Hazard.b, 1f)
                        : new Color(HudTheme.Accent.r, HudTheme.Accent.g, HudTheme.Accent.b, 1f);
                    ringColor.a = (1f - t) * 0.70f;
                    pulseRingImage.color = ringColor;
                }
            }

            if (arrow != null)
            {
                Color color = arrow.color;
                color.a = 0.68f + 0.32f * Mathf.Sin(pulseTime * 5f);
                arrow.color = color;
            }

            if (hint != null)
            {
                Color color = hint.color;
                color.a = 0.75f + 0.25f * Mathf.Sin(pulseTime * 4f);
                hint.color = color;
            }

            if (invalidLabel != null && invalidLabel.gameObject.activeSelf)
            {
                Color color = invalidLabel.color;
                color.a = 0.62f + 0.38f * Mathf.Sin(pulseTime * 8f);
                invalidLabel.color = color;
            }
        }

        private void HideCursor()
        {
            if (cursorCanvas != null) cursorCanvas.gameObject.SetActive(false);
        }
    }
}
