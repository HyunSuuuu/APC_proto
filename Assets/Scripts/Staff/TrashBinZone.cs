using APC.Interaction;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 쓰레기통 (M27-3 → 2026-12-10 사용자 개편): 용량 무제한, 플레이어만 쓴다.
    /// 휴게실 바닥에서 주운 쓰레기(`RestTrash.Carried`)를 든 채 둘레 존에 멈춰 서면 머리 위 게이지(HeadGaugeBar)가
    /// 1개당 `secondsPerTrash`(0.3초 `임시`)씩 차고, 다 차면 든 쓰레기를 모두 버린다.
    /// 수량 글자 = 같은 모듈 휴게실의 쓰레기 `쓰레기 2/4` (최대 = 의자 자리 수, 가득이면 빨강 = 휴게실 못 씀, M44-5).
    /// </summary>
    public sealed class TrashBinZone : GaugeZone
    {
        [SerializeField, Min(0.05f), Tooltip("쓰레기 1개 버리는 시간 (초) `임시`")] float secondsPerTrash = 0.3f;
        [SerializeField] TMP_Text countLabel;
        [SerializeField, Tooltip("버릴 때 튀는 모델")] Transform model;

        RestArea area;
        int shownCount = -1;
        int shownCapacity = -1;

        protected override bool CanProgress(Interactor who) => !who.RestrictToTarget && RestTrash.Carried > 0; // 플레이어만

        protected override float Advance(Interactor who, float current, float deltaTime) => current + deltaTime / (secondsPerTrash * RestTrash.Carried);

        protected override void OnCompleted(Interactor who)
        {
            RestTrash.ClearCarried();
            ResetGauge();
            if (model != null)
            {
                model.DOKill(true);
                model.DOPunchScale(Vector3.one * 0.25f, 0.3f, 6, 0.5f);
            }
        }

        protected override void Update()
        {
            base.Update();
            if (countLabel == null) return;
            if (area == null)
            {
                var module = GetComponentInParent<Site.SiteModule>();
                area = module != null ? module.GetComponentInChildren<RestArea>() : null;
                if (area == null) return;
            }
            var capacity = area.TrashCapacity; // 의자를 놓고 빼면 바뀜
            if (area.TrashCount == shownCount && capacity == shownCapacity) return;
            shownCount = area.TrashCount;
            shownCapacity = capacity;
            countLabel.text = $"쓰레기 {shownCount}/{capacity}";
            countLabel.color = area.Usable ? Color.white : new Color(0.9f, 0.15f, 0.15f);
        }
    }
}
