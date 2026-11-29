using System;
using APC.Interaction;

namespace APC.Site
{
    /// <summary>
    /// 모듈 해금 발판 (GDD 9.2 · 9.3). 다 내면 그 배치의 묶음 전체를 해금한다 (+ XP, PurchasePad). SiteUnlocker가 만들고 놓는다.
    /// 시작 순서(StartSequence, GDD 9.6)도 쓴다: XP 없음, 배치 id가 없으면(건물 발판) 해금 없이 Purchased만 보낸다.
    /// </summary>
    public sealed class ExpansionPad : PurchasePad
    {
        /// <summary>해금할 배치 (묶음의 대표 id). null이면 해금하지 않는다.</summary>
        public string PlacementId { get; private set; }

        /// <summary>다 냈을 때 (해금 뒤).</summary>
        public event Action Purchased;

        /// <summary>
        /// 다 낸 뒤 끝내도 되는가 (M28-1 장 확장: 누적 금액). null이면 늘 true. false면 돈은 미리 다 넣어 둘 수 있지만 끝나지 않고 기다린다.
        /// </summary>
        public Func<bool> FinishGate { get; set; }

        /// <summary>이름 글자 바꾸기 (누적 금액 진행 표시).</summary>
        public void Retitle(string title) => SetTitle(title);

        protected override bool CanProgress(Interactor who)
            => base.CanProgress(who) && (Remaining > 0 || FinishGate == null || FinishGate());

        // 마지막 돈이 들어간 그 프레임에 끝나지 않게 (조건이 안 됐으면 99.9%에서 멈춤)
        protected override float Advance(Interactor who, float current, float deltaTime)
        {
            var progress = base.Advance(who, current, deltaTime);
            return progress >= 1f && FinishGate != null && !FinishGate() ? 0.999f : progress;
        }

        public void Setup(string placementId, string title, int cost)
        {
            PlacementId = placementId;
            SetupPad(title, cost);
        }

        protected override void OnPurchased(Interactor who)
        {
            if (!string.IsNullOrEmpty(PlacementId)) SiteGrid.Instance.Unlock(PlacementId);
            Purchased?.Invoke();
        }
    }
}
