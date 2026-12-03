using System.Collections.Generic;
using APC.Staff;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 알바 보관함의 이름 사각형 칩 1개.
    /// 클릭(터치) 시 스테이터스 팝업을 열고, 드래그 앤 드롭으로 직무 인덱스나 직무 칸에 배치한다.
    /// </summary>
    public sealed class RosterReserveChip : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField] TMP_Text nameLabel;
        [SerializeField] Image background;

        static readonly Color NormalColor = new(1f, 0.98f, 0.94f);
        static readonly Color SelectedColor = new(0.91f, 0.97f, 0.93f);
        static readonly List<RaycastResult> Hits = new();

        CanvasGroup group;
        Transform originalParent;
        int originalSibling;
        Vector2 grabOffset;
        bool dragging;
        RosterRoleTab hoveredTab;
        RosterPanel ghostPanel;

        public StaffWorker Worker { get; private set; }

        void Awake()
        {
            group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            if (background == null) background = GetComponent<Image>();
        }

        void OnDisable() => EndDragState();

        public void Bind(StaffWorker worker, bool inspecting)
        {
            Worker = worker;
            if (nameLabel != null) nameLabel.text = worker.DisplayName;
            if (background != null) background.color = inspecting ? SelectedColor : NormalColor;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!dragging && Worker != null)
            {
                GetComponentInParent<RosterPanel>()?.ToggleInspect(Worker);
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            var panel = GetComponentInParent<RosterPanel>();
            if (panel == null || Worker == null) return;
            dragging = true;
            group.blocksRaycasts = false;
            ghostPanel = panel.ShowDragGhost(Worker, eventData.position) ? panel : null;
            if (ghostPanel != null)
            {
                // 칩은 제자리에 흐리게 두고, 고스트가 마스크 밖까지 손가락을 따라간다
                group.alpha = 0.4f;
                return;
            }
            originalParent = transform.parent;
            originalSibling = transform.GetSiblingIndex();
            group.alpha = 0.85f;
            transform.SetParent(panel.transform, true);
            transform.SetAsLastSibling();
            grabOffset = (Vector2)transform.position - eventData.position;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging) return;
            if (ghostPanel != null) ghostPanel.MoveDragGhost(eventData.position);
            else transform.position = eventData.position + grabOffset;
            UpdateHover(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!dragging) return;
            var tab = FindRoleTab(eventData);
            var col = tab == null ? FindColumn(eventData) : null;
            var panel = GetComponentInParent<RosterPanel>();
            var overRoleArea = tab == null && col == null && panel != null && panel.IsOverActiveRoleArea(eventData);
            EndDragState();
            if (panel == null || Worker == null) return;
            if (tab != null) panel.DropWorkerToRole(Worker, tab.Role);
            else if (col != null && !col.IsReserve) panel.DropWorkerToRole(Worker, col.Role);
            else if (overRoleArea) panel.DropWorkerToSelectedRole(Worker);
            else panel.RefreshNow();
        }

        void EndDragState()
        {
            dragging = false;
            ClearHover();
            if (ghostPanel != null)
            {
                ghostPanel.HideDragGhost();
                ghostPanel = null;
            }
            if (group != null) { group.blocksRaycasts = true; group.alpha = 1f; }
            if (originalParent != null && transform.parent != originalParent)
            {
                transform.SetParent(originalParent, false);
                transform.SetSiblingIndex(originalSibling);
            }
            originalParent = null;
        }

        void UpdateHover(PointerEventData eventData)
        {
            var next = FindRoleTab(eventData);
            if (next == hoveredTab) return;
            ClearHover();
            hoveredTab = next;
            if (hoveredTab != null) hoveredTab.SetDropHover(true);
        }

        void ClearHover()
        {
            if (hoveredTab != null)
            {
                hoveredTab.SetDropHover(false);
                hoveredTab = null;
            }
        }

        static RosterRoleTab FindRoleTab(PointerEventData eventData)
        {
            Hits.Clear();
            EventSystem.current.RaycastAll(eventData, Hits);
            for (var i = 0; i < Hits.Count; i++)
            {
                var tab = Hits[i].gameObject.GetComponentInParent<RosterRoleTab>();
                if (tab != null) return tab;
            }
            return null;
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
