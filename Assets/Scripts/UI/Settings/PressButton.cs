using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 플랫 3D 프레스 버튼 연출 (설정 창). 누르면 면(Face)이 그림자 쪽으로 내려가고, 떼면 살짝 튀며 올라온다.
    /// 구조: 루트(Button + UIRaycastArea + 이 컴포넌트) → Shadow(아래로 밀린 진한 판) · Face(면, 글자 포함).
    /// 클릭 처리는 같은 오브젝트의 Button.onClick (기능 연결은 그쪽에서).
    /// 시간 정지(timeScale 0) 중에도 움직이도록 unscaled 시간으로 돈다.
    /// </summary>
    public sealed class PressButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField, Tooltip("눌리면 내려가는 면")] RectTransform face;
        [SerializeField, Tooltip("interactable이 꺼지면 눌림 연출도 안 함 (비우면 항상 연출)")] Selectable selectable;
        [SerializeField, Min(0f), Tooltip("눌렸을 때 내려가는 거리")] float pressDepth = 14f;
        [SerializeField, Min(0f)] float downDuration = 0.07f;
        [SerializeField, Min(0f)] float upDuration = 0.22f;
        [SerializeField, Min(0f), Tooltip("올라올 때 튀는 정도 (OutBack overshoot)")] float upOvershoot = 2.2f;

        Vector2 restPosition;
        bool cached, held;
        Tween tween;

        void Awake() => Cache();

        void Cache()
        {
            if (cached || face == null) return;
            restPosition = face.anchoredPosition;
            cached = true;
        }

        bool Interactable => selectable == null || selectable.IsInteractable();

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !Interactable) return;
            held = true;
            Animate(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !held) return;
            held = false;
            Animate(false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (held) Animate(true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (held) Animate(false);
        }

        void Animate(bool down)
        {
            if (face == null) return;
            Cache();
            tween?.Kill();
            float y = restPosition.y - (down ? pressDepth : 0f);
            tween = face.DOAnchorPosY(y, down ? downDuration : upDuration)
                .SetEase(down ? Ease.OutQuad : Ease.OutBack, down ? 0f : upOvershoot)
                .SetUpdate(true)
                .SetLink(gameObject);
        }

        void OnDisable()
        {
            tween?.Kill();
            tween = null;
            held = false;
            if (cached && face != null) face.anchoredPosition = restPosition;
        }
    }
}
