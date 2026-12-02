using System.Collections.Generic;
using APC.Core;
using APC.Staff;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 인사 담당실 컴퓨터 `명부` 탭 = 알바 대기실 + 직무 배치칸 (GDD 11.3, M35-1 2026-12-02).
    /// 맨 위 `대기실` 칸(새로 고용한 알바) + 하차 · 스캔 · 운반 · 검수 · 상차 · 지게차 칸(둥근 상자, 제목에 인원 수)에 알바 줄(스탯 게이지 · 시급 · [해고]). 세로 스크롤.
    /// **배치**: 알바 줄을 누르면 고름(크게 · 테두리) → 옮길 칸(제목 · 빈 곳)을 누르면 그 직무로 (StaffService.Assign). 같은 줄을 다시 누르면 취소. 칸 수 제한 없음.
    /// 지게차 칸은 지게차를 산 뒤에 열리고, 빈 지게차가 있어야 옮겨진다. 옛 끌어서 배치(StaffDragger, M24-5)는 삭제.
    /// [해고] → 확인 창 → [해고] (고용금은 돌려받지 않음). 명단 규칙은 StaffService가 정한다.
    /// </summary>
    public sealed class RosterPanel : MonoBehaviour
    {
        [SerializeField, Tooltip("직군 칸 (하차 · 보관 · 상차 · 반품 · 지게차)")] RosterColumn[] columns;
        [SerializeField, Tooltip("카드 템플릿 (가로 · 세로 화면이 각자 다른 모양으로 씬에 둔다)")] RosterCard cardTemplate;
        [SerializeField, Tooltip("알바 n/최대")] TMP_Text headerLabel;

        [Header("해고 확인")]
        [SerializeField] GameObject confirm;
        [SerializeField] TMP_Text confirmLabel;
        [SerializeField] Button confirmButton;
        [SerializeField] Button cancelButton;

        readonly List<RosterCard> cards = new();
        StaffWorker pendingFire;
        StaffWorker selected; // 배치할 알바 (M35-1)

        void Awake()
        {
            cardTemplate.gameObject.SetActive(false);
            confirm.SetActive(false);
            confirmButton.onClick.AddListener(ConfirmFire);
            cancelButton.onClick.AddListener(CloseConfirm);
            foreach (var column in columns)
            {
                var c = column;
                c.Clicked += () => MoveSelectedTo(c.Role);
            }
        }

        /// <summary>알바 줄을 눌렀다: 고르기 · 같은 줄이면 취소.</summary>
        internal void Select(StaffWorker worker)
        {
            selected = selected == worker ? null : worker;
            Refresh();
        }

        /// <summary>칸을 눌렀다: 고른 알바를 그 직무로 (실패하면 그대로, 고른 상태는 풂).</summary>
        void MoveSelectedTo(Data.StaffRole role)
        {
            if (selected == null || StaffService.Instance == null) return;
            StaffService.Instance.Assign(selected, role);
            selected = null;
            Refresh();
        }

        void Start()
        {
            if (StaffService.Instance != null) StaffService.Instance.OnWorkersChanged.Subscribe(_ => Refresh()).AddTo(this);
        }

        void OnEnable() => Refresh();

        void OnDisable()
        {
            CloseConfirm();
            selected = null;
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

            var workers = staff.Workers;
            if (selected != null && (selected.Fired || !selected)) selected = null; // 해고 · 퇴사
            headerLabel.text = selected != null
                ? $"<color=#D9662B>{selected.DisplayName}</color> — 옮길 칸을 누르세요"
                : $"알바 {workers.Count}/{staff.MaxStaff}  <size=70%>알바를 누르고 칸을 누르면 배치</size>";
            while (cards.Count < workers.Count) cards.Add(Instantiate(cardTemplate, cardTemplate.transform.parent));

            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                var visible = i < workers.Count;
                card.gameObject.SetActive(visible);
                if (!visible) continue;
                var worker = workers[i];
                card.Bind(worker, gm.Database.Staff);
                card.SetSelected(worker == selected);
                card.transform.SetParent(ColumnFor(worker).Content, worldPositionStays: false);
                card.transform.SetAsLastSibling();
            }

            foreach (var column in columns) column.SetCount(staff.CountRole(column.Role), staff.IsRoleOpen(column.Role), selected != null && selected.Role != column.Role);
        }

        RosterColumn ColumnFor(StaffWorker worker)
        {
            foreach (var column in columns)
            {
                if (column.Role == worker.Role) return column;
            }
            return columns[0];
        }
    }
}
