using System;
using APC.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 명부 탭의 칸 1개 (GDD 11.3): 대기실(M35-1) · 하차 · 스캔 · 운반 · 검수 · 상차 · 지게차. 둥근 상자 안에 제목 `하차 (2)` + 그 직군 알바 줄(RosterCard).
    /// 열리지 않은 직군(지게차, 지게차를 사기 전)은 어둡게 · `잠김`. 칸을 누르면 `Clicked` — 고른 알바를 이 칸으로 옮긴다 (RosterPanel, M35-1).
    /// 알바를 고른 동안 옮길 수 있는 칸은 제목 옆에 `◀ 여기로` 표시.
    /// </summary>
    public sealed class RosterColumn : MonoBehaviour
    {
        [SerializeField] StaffRole role;
        [SerializeField, Tooltip("칸 제목 (`하차 (2)`)")] TMP_Text titleLabel;
        [SerializeField] string displayName;
        [SerializeField, Tooltip("알바 줄이 들어가는 곳 (격자 레이아웃)")] RectTransform content;

        Color? baseColor;

        public StaffRole Role => role;
        public RectTransform Content => content;

        /// <summary>칸(제목 · 빈 곳)을 눌렀다.</summary>
        public event Action Clicked;

        void Awake()
        {
            // 칸 바탕(Image)을 버튼으로 — 안의 알바 줄 버튼이 먼저 받는다
            var button = GetComponent<Button>();
            if (button == null)
            {
                button = gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
            }
            button.onClick.AddListener(() => Clicked?.Invoke());
        }

        public void SetCount(int count, bool open = true, bool target = false)
        {
            if (titleLabel != null)
                titleLabel.text = !open ? $"{displayName} <size=70%>(잠김)</size>"
                    : target ? $"{displayName} <color=#8C6747>({count})</color>  <size=75%><color=#D9662B>◀ 여기로</color></size>"
                    : $"{displayName} <color=#8C6747>({count})</color>";
            if (TryGetComponent<Graphic>(out var background))
            {
                baseColor ??= background.color;
                background.color = open ? baseColor.Value : baseColor.Value * new Color(0.85f, 0.85f, 0.85f);
            }
        }
    }
}
