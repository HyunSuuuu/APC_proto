using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 설정 창 프레임 선택 — Floating Notch 연출. 칸(30 · 60 · 120)을 누르면 떠 있는 노치가 그 칸으로 튀며 미끄러지고,
    /// 고른 칸 글자는 밝게 · 살짝 위로 뜬다. 오른쪽 위 배지에 "60 FPS".
    /// 기능 연결: <see cref="onFpsChanged"/>(사용자가 고를 때만, 값 = FPS)를 구독하고,
    /// 저장된 값을 보여 줄 땐 <see cref="SetFps"/>(이벤트 없음)를 부른다.
    /// </summary>
    public sealed class FpsNotchSelector : MonoBehaviour
    {
        [SerializeField, Tooltip("떠 있는 노치 (칸과 같은 부모 · 같은 앵커)")] RectTransform notch;
        [SerializeField] Button[] slots;
        [SerializeField] TMP_Text[] labels;
        [SerializeField, Tooltip("오른쪽 위 \"60 FPS\" 배지 글자 (비워도 됨)")] TMP_Text readout;
        [SerializeField] string readoutFormat = "{0} FPS";
        [SerializeField] int[] values = { 30, 60, 120 };
        [SerializeField] int index = 1;

        [Header("연출")]
        [SerializeField] Color selectedColor = new(0.980f, 0.961f, 0.925f, 1f);
        [SerializeField] Color normalColor = new(0.431f, 0.345f, 0.263f, 1f);
        [SerializeField, Tooltip("고른 칸 글자가 뜨는 높이")] float labelLift = 11f;
        [SerializeField, Min(0f)] float moveDuration = 0.34f;
        [SerializeField, Min(0f), Tooltip("노치가 튀는 정도 (OutBack overshoot)")] float overshoot = 1.6f;
        [SerializeField, Min(0f)] float colorDuration = 0.15f;

        [Tooltip("사용자가 칸을 골랐을 때 (값 = FPS)")]
        public UnityEvent<int> onFpsChanged = new();

        float[] labelRestY;

        public int Index => index;
        public int Fps => values[Mathf.Clamp(index, 0, values.Length - 1)];

        void Awake()
        {
            labelRestY = new float[labels.Length];
            for (int i = 0; i < labels.Length; i++)
                labelRestY[i] = labels[i] != null ? labels[i].rectTransform.anchoredPosition.y : 0f;

            for (int i = 0; i < slots.Length; i++)
            {
                int captured = i;
                if (slots[i] != null) slots[i].onClick.AddListener(() => Select(captured));
            }
        }

        void OnEnable() => Apply(false);

        void OnDisable() => DOTween.Kill(this);

        /// <summary>사용자 입력과 같다 — 연출 + <see cref="onFpsChanged"/>.</summary>
        public void Select(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= values.Length) return;
            bool changed = slotIndex != index;
            index = slotIndex;
            Apply(true);
            if (changed) onFpsChanged.Invoke(values[index]);
        }

        /// <summary>저장된 값을 보여 줄 때 (이벤트 없음). 목록에 없는 값이면 무시.</summary>
        public void SetFps(int fps, bool animate = false)
        {
            int i = System.Array.IndexOf(values, fps);
            if (i < 0) return;
            index = i;
            if (isActiveAndEnabled) Apply(animate);
        }

        void Apply(bool animate)
        {
            if (labelRestY == null) return; // Awake 전
            DOTween.Kill(this);
            index = Mathf.Clamp(index, 0, Mathf.Min(slots.Length, values.Length) - 1);

            if (notch != null && slots[index] != null)
            {
                float x = ((RectTransform)slots[index].transform).anchoredPosition.x;
                if (animate)
                    notch.DOAnchorPosX(x, moveDuration).SetEase(Ease.OutBack, overshoot).SetUpdate(true).SetLink(gameObject).SetId(this);
                else
                    notch.anchoredPosition = new Vector2(x, notch.anchoredPosition.y);
            }

            for (int i = 0; i < labels.Length; i++)
            {
                var label = labels[i];
                if (label == null) continue;
                bool on = i == index;
                Color color = on ? selectedColor : normalColor;
                float y = labelRestY[i] + (on ? labelLift : 0f);
                if (animate)
                {
                    DOTween.To(() => label.color, c => label.color = c, color, colorDuration).SetUpdate(true).SetLink(gameObject).SetId(this);
                    label.rectTransform.DOAnchorPosY(y, moveDuration).SetEase(Ease.OutBack, overshoot).SetUpdate(true).SetLink(gameObject).SetId(this);
                }
                else
                {
                    label.color = color;
                    var p = label.rectTransform.anchoredPosition;
                    label.rectTransform.anchoredPosition = new Vector2(p.x, y);
                }
            }

            if (readout != null) readout.text = string.Format(readoutFormat, values[index]);
        }
    }
}
