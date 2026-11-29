using UnityEngine;

namespace APC.UI
{
    /// <summary>
    /// 책상 팝업 가로 · 세로 화면 바꾸기 (세로 UI 분리 2026-11-27).
    /// 가로 = <c>landscapeView</c>(`Body`), 세로 = <c>portraitView</c>(`BodyPortrait`) — 모양과 탭 배치는 씬에서 각각 잡고, 화면 방향 플래그에 맞는 한 벌만 켠다.
    /// 세로 탭은 `BodyPortrait/.../TabsBehind`의 `HorizontalLayoutGroup`이 1/N 등분으로 자동 배치하며, 아직 코드로 놓는 것은 모듈 탭(ModulePanel.Layout)뿐이다.
    /// </summary>
    public sealed partial class ContractPopup
    {
        // 모듈 탭 세로 배치(ModulePanel.Layout)에 넘기는 값 — BodyPortrait 씬 탭 상단 여백(28) + 도장 받침 간격 기준
        const float PaperInset = 34f;       // 종이 더미 ↔ 판 가장자리 (BodyPortrait)
        const float PageEdge = 56f + 22f;   // 페이지 가장자리 ↔ 내용
        const float PortraitTabTuck = 28f;  // 탭 상단이 PaperFront 아래로 들어간 길이
        const float TrayTabClearance = 18f; // 도장 받침 아래 ↔ 탭 윗변
        const float TrayBottom = PaperInset + PortraitTabTuck + 7f + TrayTabClearance;

        Stamp stamp;
        bool portrait; // 지금 켠 화면 (세로 = true)

        static bool IsPortrait() => ScreenLayout.Portrait; // 화면 방향 플래그 (M21-1)

        /// <summary>방향에 맞는 화면 한 벌을 고른다 (켜는 것은 ShowView). 세로 화면이 비어 있으면 가로 화면을 그대로 쓴다.</summary>
        void SetView(bool toPortrait)
        {
            portrait = toPortrait && portraitView != null;
            view = portrait ? portraitView : landscapeView;
            SetViewArrays();
            stamp = stampArea.GetComponentInChildren<Stamp>(true);
            if (stamp != null) stamp.SetHome(Rect(stamp).anchoredPosition); // 켜기 전에 — 이 화면 도장의 제자리
        }

        /// <summary>
        /// 모듈 탭 배치 (시안 module_placement_ui_mobile, 가로 · 세로 공통 부품) — 판정은 지금 화면 방향 portrait.
        /// 페이지 안, 종이 머리 구분선 아래부터. 좌우 = PageEdge, 아래 = 세로는 종이 밑으로 들어간 탭을 피해(도장 받침과 같은 선).
        /// </summary>
        void LayoutModules()
        {
            var bottom = portrait ? TrayBottom - (PaperInset - 22f) : 22f + 30f;
            modulePage.Layout(portrait, paperFront.Find("HeaderLine") as RectTransform, bottom, PageEdge);
        }
    }
}
