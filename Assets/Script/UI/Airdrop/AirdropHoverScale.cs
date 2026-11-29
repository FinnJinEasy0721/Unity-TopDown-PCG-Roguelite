using UnityEngine;
using UnityEngine.EventSystems;

namespace TopDown.UI.Airdrop
{
    /// <summary>
    /// 空投面板卡片/行的悬停反馈：轻微放大 + 按下回弹。
    /// 用 unscaledDeltaTime，奖励面板 timeScale=0 时也能正常动。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AirdropHoverScale : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private RectTransform target;
        [SerializeField, Range(1f, 1.05f)] private float hoverScale = 1.018f;
        [SerializeField, Range(0.95f, 1f)] private float pressScale = 0.995f;
        [SerializeField, Min(1f)] private float speed = 16f;

        private bool hovered;
        private bool pressed;

        private void Awake()
        {
            if (target == null) target = transform as RectTransform;
        }

        private void OnDisable()
        {
            hovered = false;
            pressed = false;
            if (target != null) target.localScale = Vector3.one;
        }

        private void Update()
        {
            if (target == null) return;

            float wanted = pressed ? pressScale : (hovered ? hoverScale : 1f);
            target.localScale = Vector3.Lerp(target.localScale, Vector3.one * wanted,
                1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
        }

        public void OnPointerEnter(PointerEventData eventData) => hovered = true;

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            pressed = false;
        }

        public void OnPointerDown(PointerEventData eventData) => pressed = true;

        public void OnPointerUp(PointerEventData eventData) => pressed = false;
    }
}
