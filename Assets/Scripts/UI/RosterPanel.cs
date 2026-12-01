using System.Collections.Generic;
using APC.Core;
using APC.Data;
using APC.Staff;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 클립보드 책상 팝업의 배치 탭 = 알바 명부 (GDD 11.3, UI 샘플 ClipboardScene 직원 명부 방식 2026-11-19).
    /// 하차 · 보관 · 상차 · 반품 · 지게차 직군 칸(둥근 상자, 제목에 인원 수)에 그 직군 알바 줄(스탯 게이지 · 시급 · [해고]). 세로 스크롤.
    /// 반품 · 지게차 칸은 그 구역을 지은 뒤에 열린다 (StaffService.IsRoleOpen, 표시만).
    /// [해고] → 확인 창 → [해고] (고용금은 돌려받지 않음). 직무 변경 · 끌어서 옮기기는 없다.
    /// 명단 규칙은 StaffService가 정한다.
    /// </summary>
    public sealed class RosterPanel : MonoBehaviour
    {
        [SerializeField, Tooltip("보관함 · 직군 칸")] RosterColumn[] columns;
        [SerializeField, Tooltip("카드 템플릿 (가로 · 세로 화면이 각자 다른 모양으로 씬에 둔다)")] RosterCard cardTemplate;
        [SerializeField, Tooltip("알바 n/최대")] TMP_Text headerLabel;

        [Header("파트 탭 (오전 · 오후 · 새벽)")]
        [SerializeField] Button[] partButtons;
        [SerializeField] Color partOnColor = new(0.31f, 0.62f, 0.45f);
        [SerializeField] Color partOffColor = new(0.93f, 0.88f, 0.80f);

        [Header("해고 확인")]
        [SerializeField] GameObject confirm;
        [SerializeField] TMP_Text confirmLabel;
        [SerializeField] Button confirmButton;
        [SerializeField] Button cancelButton;

        readonly List<RosterCard> cards = new();
        StaffWorker pendingFire;
        StaffWorker selectedWorker;
        int selectedPart = 1;

        void Awake()
        {
            if (headerLabel != null) headerLabel.gameObject.SetActive(false);
            cardTemplate.gameObject.SetActive(false);
            confirm.SetActive(false);
            confirmButton.onClick.AddListener(ConfirmFire);
            cancelButton.onClick.AddListener(CloseConfirm);
            if (partButtons != null)
            {
                for (var i = 0; i < partButtons.Length; i++)
                {
                    var part = i + 1;
                    if (partButtons[i] != null) partButtons[i].onClick.AddListener(() => SelectPart(part));
                }
            }
        }

        void Start()
        {
            if (StaffService.Instance != null) StaffService.Instance.OnWorkersChanged.Subscribe(_ => Refresh()).AddTo(this);
        }

        void OnEnable()
        {
            var cur = Economy.PartService.Instance != null ? Economy.PartService.Instance.Part.CurrentValue : 1;
            selectedPart = cur >= 1 && cur <= 3 ? cur : 1;
            selectedWorker = null;
            Refresh();
        }

        void OnDisable()
        {
            selectedWorker = null;
            CloseConfirm();
        }

        void SelectPart(int part)
        {
            if (selectedPart == part) return;
            selectedPart = part;
            selectedWorker = null;
            Refresh();
        }

        internal void SelectCard(RosterCard card, bool forceSelect = false)
        {
            if (card == null || card.Worker == null) return;
            selectedWorker = !forceSelect && selectedWorker == card.Worker ? null : card.Worker;
            Refresh();
        }

        internal void SelectColumn(RosterColumn column)
        {
            if (column == null || selectedWorker == null) return;
            Assign(selectedWorker, column);
        }

        internal void DropCard(RosterCard card, RosterColumn column)
        {
            if (card == null || card.Worker == null || column == null) return;
            Assign(card.Worker, column);
        }

        internal void RefreshNow() => Refresh();

        void Assign(StaffWorker worker, RosterColumn column)
        {
            var staff = StaffService.Instance;
            if (staff == null) return;
            StaffRole? role = column.IsReserve ? null : column.Role;
            if (staff.AssignRole(worker, selectedPart, role))
            {
                selectedWorker = null;
            }
            else
            {
                Refresh();
            }
        }

        /// <summary>줄의 [해고]를 눌렀다.</summary>
        internal void AskFire(StaffWorker worker)
        {
            if (worker == null) return;
            pendingFire = worker;
            confirmLabel.text = $"{worker.DisplayName}을(를) 해고할까요?\n<size=75%>고용금은 돌려받지 않습니다</size>";
            confirm.SetActive(true);
        }

        void ConfirmFire()
        {
            if (pendingFire != null && StaffService.Instance != null) StaffService.Instance.Fire(pendingFire);
            CloseConfirm();
        }

        void CloseConfirm()
        {
            pendingFire = null;
            if (confirm != null) confirm.SetActive(false);
        }

        void Refresh()
        {
            var staff = StaffService.Instance;
            var gm = GameManager.Instance;
            if (staff == null || gm == null) return;

            if (partButtons != null)
            {
                for (var i = 0; i < partButtons.Length; i++)
                {
                    if (partButtons[i] == null) continue;
                    var active = selectedPart == i + 1;
                    partButtons[i].image.color = active ? partOnColor : partOffColor;
                    if (partButtons[i].GetComponentInChildren<TMP_Text>(true) is { } t)
                        t.color = active ? Color.white : new Color(0.33f, 0.22f, 0.11f);
                }
            }

            var workers = staff.Workers;
            while (cards.Count < workers.Count) cards.Add(Instantiate(cardTemplate, cardTemplate.transform.parent));

            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                var visible = i < workers.Count;
                card.gameObject.SetActive(visible);
                if (!visible) continue;
                var worker = workers[i];
                card.Bind(worker, gm.Database.Staff, selectedPart, selectedWorker == worker);
                card.transform.SetParent(ColumnFor(worker).Content, worldPositionStays: false);
                card.transform.SetAsLastSibling();
            }

            foreach (var column in columns)
            {
                if (column.IsReserve) column.SetCount(staff.CountReserveForPart(selectedPart), true);
                else column.SetCount(staff.CountRoleForPart(column.Role, selectedPart), staff.IsRoleOpen(column.Role));
            }
        }

        RosterColumn ColumnFor(StaffWorker worker)
        {
            var role = worker.GetRoleForPart(selectedPart);
            foreach (var column in columns)
            {
                if (role == null && column.IsReserve) return column;
                if (role != null && !column.IsReserve && column.Role == role.Value) return column;
            }
            return columns[0];
        }
    }
}
