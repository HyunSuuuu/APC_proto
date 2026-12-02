using APC.Data;
using APC.Staff;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 배치 탭(알바 명부)의 알바 한 줄 (GDD 11.3): 직무 색 · 이름(퇴근 중) · 이동 속도 · 적재 게이지 · 시급 · 근무 파트 [오전][오후][새벽] · [해고].
    /// 모양은 UI 샘플 ClipboardScene 직원 명부 (2026-11-19). 줄을 누르면 배치할 알바로 고름 (M35-1, RosterPanel.Select) — 고르면 조금 커지고 주황 테두리.
    /// </summary>
    public sealed class RosterCard : MonoBehaviour
    {
        [SerializeField] Image colorBar;
        [SerializeField] TMP_Text nameLabel;
        [SerializeField, Tooltip("시급")] TMP_Text statsLabel;
        [SerializeField] TMP_Text speedLabel;
        [SerializeField, Tooltip("게이지 채움 (가로 늘림, anchorMax.x = 비율)")] Image speedBar;
        [SerializeField] TMP_Text carryLabel;
        [SerializeField] Image carryBar;
        [SerializeField] Button fireButton;
        [SerializeField, Tooltip("근무 파트 토글 [오전][오후][새벽] 순서 (M26-2)")] Button[] shiftButtons;
        [SerializeField] Color shiftOnColor = new(0.25f, 0.7f, 0.4f);
        [SerializeField] Color shiftOffColor = new(0.75f, 0.75f, 0.75f);

        [Header("선택 (세로 템플릿 등, 비워도 됨)")]
        [SerializeField, Tooltip("캐릭터 이미지 자리: 직무 색 사각형")] Image avatar;
        [SerializeField, Tooltip("캐릭터 이미지 자리: 직무 첫 글자 (하 · 보 · 상 · 반 · 지)")] TMP_Text avatarLabel;
        [SerializeField, Tooltip("켜면 이동 속도 · 적재 글자에 수치만 (아이콘 옆)")] bool valuesOnly;

        public StaffWorker Worker { get; private set; }

        Outline selectOutline;

        /// <summary>배치할 알바로 골랐는가 표시 (M35-1).</summary>
        public void SetSelected(bool on)
        {
            transform.localScale = Vector3.one * (on ? 1.04f : 1f);
            if (on && selectOutline == null && TryGetComponent<Graphic>(out _))
            {
                selectOutline = gameObject.AddComponent<Outline>();
                selectOutline.effectColor = new Color(0.85f, 0.4f, 0.17f);
                selectOutline.effectDistance = new Vector2(5f, -5f);
            }
            if (selectOutline != null) selectOutline.enabled = on;
        }

        void Awake()
        {
            // 줄 바탕을 버튼으로 (안의 [해고] · 근무 파트 버튼이 먼저 받는다)
            var select = GetComponent<Button>();
            if (select == null)
            {
                select = gameObject.AddComponent<Button>();
                select.transition = Selectable.Transition.None;
            }
            select.onClick.AddListener(() => { if (Worker != null) GetComponentInParent<RosterPanel>()?.Select(Worker); });
            fireButton.onClick.AddListener(() => GetComponentInParent<RosterPanel>()?.AskFire(Worker));
            if (shiftButtons == null) return;
            for (var i = 0; i < shiftButtons.Length; i++)
            {
                var part = i + 1;
                shiftButtons[i].onClick.AddListener(() =>
                {
                    if (Worker != null) StaffService.Instance?.SetShift(Worker, part, !Worker.WorksPart(part)); // 명단이 바뀌어 Bind가 다시 칠한다
                });
            }
        }

        public void Bind(StaffWorker worker, StaffRules rules)
        {
            Worker = worker;
            var roleColor = rules.GetRoleColor(worker.Role);
            if (colorBar != null) colorBar.color = roleColor;
            if (avatar != null) avatar.color = roleColor;
            if (avatarLabel != null) avatarLabel.text = HireCard.RoleName(worker.Role).Substring(0, 1);
            nameLabel.text = worker.OffDuty ? $"{worker.DisplayName}  <size=75%><color=#888888>퇴근</color></size>" : worker.DisplayName;
            if (shiftButtons != null)
            {
                for (var i = 0; i < shiftButtons.Length; i++)
                    shiftButtons[i].image.color = (worker.Shifts & (1 << i)) != 0 ? shiftOnColor : shiftOffColor;
            }
            var stats = worker.Stats;
            var fixedCarry = worker.Role == StaffRole.Forklift; // 지게차는 스탯 무관
            if (valuesOnly)
            {
                speedLabel.text = $"{stats.moveSpeed}/{rules.StatMax}";
                carryLabel.text = fixedCarry ? $"{rules.GetCarry(worker.Role, stats.carry)}개 고정" : $"{stats.carry}/{rules.StatMax}";
            }
            else
            {
                speedLabel.text = $"이동 속도  {stats.moveSpeed}/{rules.StatMax}";
                carryLabel.text = fixedCarry ? $"적재  {rules.GetCarry(worker.Role, stats.carry)}개 고정" : $"힘  {stats.carry}/{rules.StatMax}";
            }
            if (speedBar != null) speedBar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)stats.moveSpeed / rules.StatMax), 1f);
            if (carryBar != null) carryBar.rectTransform.anchorMax = new Vector2(fixedCarry ? 1f : Mathf.Clamp01((float)stats.carry / rules.StatMax), 1f);
            statsLabel.text = $"<size=70%>시급</size>\n{rules.GetWage(stats.Total):N0}";
        }
    }
}
