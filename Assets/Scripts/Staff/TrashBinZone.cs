using APC.Interaction;
using DG.Tweening;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 쓰레기통 (M27-3 → 2026-12-10 사용자 개편): 용량 무제한, 플레이어만 쓴다.
    /// 휴게실 바닥에서 주운 쓰레기(`RestTrash.Carried`)를 든 채 둘레 존에 멈춰 서면 머리 위 게이지(HeadGaugeBar)가
    /// 1개당 `secondsPerTrash`(0.3초 `임시`)씩 차고, 다 차면 든 쓰레기를 모두 버린다.
    /// 쓰레기 수 글자(`쓰레기 n/50`)는 삭제 (2026-12-11 사용자). 상태 아이콘(M49-4)은 문 옆 입간판 `UI.RestStatusStand`.
    /// </summary>
    public sealed class TrashBinZone : GaugeZone
    {
        [SerializeField, Min(0.05f), Tooltip("쓰레기 1개 버리는 시간 (초) `임시`")] float secondsPerTrash = 0.3f;
        [SerializeField, Tooltip("버릴 때 튀는 모델")] Transform model;
        [SerializeField, Tooltip("휴게실 쓰레기 최대 = 강화 단계 1 · 2 · 3 (M50-9 `임시`). 강화 비용은 휴게 물건과 같음(EconomyConfig.restStageCosts)")] int[] capacities = { 12, 20, 30 };

        /// <summary>강화 단계 (M50-9, 사무실 PC [설비]). 1 = 처음.</summary>
        public int Stage { get; set; } = 1;

        /// <summary>그 단계에서 이 휴게실 쓰레기 최대.</summary>
        public int CapacityAt(int stage) => capacities[Mathf.Clamp(stage - 1, 0, capacities.Length - 1)];

        /// <summary>강화할 수 있는 마지막 단계.</summary>
        public int MaxStage => capacities.Length;

        protected override bool CanProgress(Interactor who) => !who.RestrictToTarget && RestTrash.Carried > 0; // 플레이어만

        protected override float Advance(Interactor who, float current, float deltaTime) => current + deltaTime / (secondsPerTrash * RestTrash.Carried);

        protected override void OnCompleted(Interactor who)
        {
            RestTrash.ClearCarried(model != null ? model.position : transform.position);
            ResetGauge();
            if (model != null)
            {
                model.DOKill(true);
                model.DOPunchScale(Vector3.one * 0.25f, 0.3f, 6, 0.5f);
            }
        }
    }
}
