using System.Collections.Generic;
using APC.Data;
using APC.Staff;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 배치 탭(알바 명부)의 알바 카드 1장. 클릭 또는 드래그 앤 드롭으로 직무 · 보관함에 배치한다.
    /// </summary>
    public sealed class RosterCard : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField] Image colorBar;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField, Tooltip("시급")] TMP_Text statsLabel;
        [SerializeField] TMP_Text speedLabel;
        [SerializeField, Tooltip("게이지 채움 (가로 늘림, anchorMax.x = 비율)")] Image speedBar;
        [SerializeField] TMP_Text accuracyLabel;
        [SerializeField] Image accuracyBar;
        [SerializeField] TMP_Text carryLabel;
        [SerializeField] Image carryBar;
        [SerializeField] Button fireButton;
        [SerializeField, Tooltip("옛 근무 파트 토글 (숨김)")] Button[] shiftButtons;
        [SerializeField] Color shiftOnColor = new(0.25f, 0.7f, 0.4f);
        [SerializeField] Color shiftOffColor = new(0.75f, 0.75f, 0.75f);

        [Header("선택 (세로 템플릿 등, 비워도 됨)")]
        [SerializeField, Tooltip("캐릭터 이미지 자리: 직무 색 사각형")] Image avatar;
        [SerializeField, Tooltip("캐릭터 이미지 자리: 직무 첫 글자")] TMP_Text avatarLabel;
        [SerializeField, Tooltip("켜면 이동 속도 · 적재 글자에 수치만 (아이콘 옆)")] bool valuesOnly;

        static readonly Color ReserveColor = new(0.62f, 0.54f, 0.45f);
        static readonly Color SelectedTint = new(1f, 0.94f, 0.76f);
        static readonly List<RaycastResult> Hits = new();

        CanvasGroup group;
        Graphic bg;
        Color bgColor;
        Transform originalParent;
        int originalSibling;
        Vector2 grabOffset;
        bool dragging;
        ScrollRect forwardTo;

        public StaffWorker Worker { get; private set; }

        void Awake()
        {
            group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            bg = GetComponent<Graphic>();
            if (bg != null) bgColor = bg.color;
            fireButton.onClick.AddListener(() => GetComponentInParent<RosterPanel>()?.AskFire(Worker));
            if (shiftButtons != null)
            {
                for (var i = 0; i < shiftButtons.Length; i++)
                {
                    if (shiftButtons[i] != null) shiftButtons[i].gameObject.SetActive(false);
                }
            }
        }

        void OnDisable() => EndDragState();

        public void Bind(StaffWorker worker, StaffRules rules, int part, bool selected)
        {
            Worker = worker;
            var role = worker.GetRoleForPart(part);
            var roleColor = role is { } r ? rules.GetRoleColor(r) : ReserveColor;
            if (colorBar != null) colorBar.color = roleColor;
            if (avatar != null) avatar.color = roleColor;
            if (avatarLabel != null) avatarLabel.text = role is { } rv ? HireCard.RoleName(rv).Substring(0, 1) : "보";
            nameLabel.text = role == null ? $"{worker.DisplayName}  <size=75%><color=#888888>보관중</color></size>" : worker.DisplayName;

            var stats = worker.Stats;
            var fixedCarry = role == StaffRole.Forklift;
            if (valuesOnly)
            {
                speedLabel.text = $"{stats.moveSpeed}/{rules.StatMax}";
                if (accuracyLabel != null) accuracyLabel.text = $"{stats.accuracy}%";
                carryLabel.text = fixedCarry ? $"{rules.GetCarry(StaffRole.Forklift, stats.carry)}개 고정" : $"{stats.carry}/{rules.StatMax}";
            }
            else
            {
                speedLabel.text = $"이동 속도  {stats.moveSpeed}/{rules.StatMax}";
                if (accuracyLabel != null) accuracyLabel.text = $"정확도  {stats.accuracy}%";
                carryLabel.text = fixedCarry ? $"적재  {rules.GetCarry(StaffRole.Forklift, stats.carry)}개 고정" : $"힘  {stats.carry}/{rules.StatMax}";
            }
            if (speedBar != null) speedBar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)stats.moveSpeed / rules.StatMax), 1f);
            if (accuracyBar != null) accuracyBar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(stats.accuracy / 100f), 1f);
            if (carryBar != null) carryBar.rectTransform.anchorMax = new Vector2(fixedCarry ? 1f : Mathf.Clamp01((float)stats.carry / rules.StatMax), 1f);
            statsLabel.text = $"<size=70%>시급</size>\n{rules.GetWage(stats.Total):N0}";

            transform.localScale = Vector3.one * (selected ? 1.03f : 1f);
            if (bg != null) bg.color = selected ? bgColor * SelectedTint : bgColor;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!dragging) GetComponentInParent<RosterPanel>()?.SelectCard(this);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            var panel = GetComponentInParent<RosterPanel>();
            if (panel == null || Worker == null) return;
            dragging = true;
            originalParent = transform.parent;
            originalSibling = transform.GetSiblingIndex();
            group.blocksRaycasts = false;
            group.alpha = 0.85f;
            transform.SetParent(panel.transform, true);
            transform.SetAsLastSibling();
            grabOffset = (Vector2)transform.position - eventData.position;
            panel.SelectCard(this, true);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (forwardTo != null) { forwardTo.OnDrag(eventData); return; }
            if (!dragging) return;
            transform.position = eventData.position + grabOffset;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (forwardTo != null) { forwardTo.OnEndDrag(eventData); forwardTo = null; return; }
            if (!dragging) return;
            var target = FindColumn(eventData);
            var panel = GetComponentInParent<RosterPanel>();
            EndDragState();
            if (panel != null && target != null) panel.DropCard(this, target);
            else panel?.RefreshNow();
        }

        void EndDragState()
        {
            dragging = false;
            forwardTo = null;
            if (group != null) { group.blocksRaycasts = true; group.alpha = 1f; }
            if (originalParent != null && transform.parent != originalParent)
            {
                transform.SetParent(originalParent, false);
                transform.SetSiblingIndex(originalSibling);
            }
            originalParent = null;
        }

        static RosterColumn FindColumn(PointerEventData eventData)
        {
            Hits.Clear();
            EventSystem.current.RaycastAll(eventData, Hits);
            for (var i = 0; i < Hits.Count; i++)
            {
                var col = Hits[i].gameObject.GetComponentInParent<RosterColumn>();
                if (col != null) return col;
            }
            return null;
        }
    }
}
