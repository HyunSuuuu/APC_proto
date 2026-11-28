using System.Collections.Generic;
using UnityEngine;

namespace APC.Data
{
    /// <summary>알바 직무 5개 (GDD 11.3). 하차 = 트럭 → 하차 칸 공간, 보관(Sort) = 공간 → 선반, 상차(Pick) = 선반 → 상차 트럭, 반품 = 반품 구역 (M13-12), 지게차 = D 가구만 (M11-8). 숫자 고정 — 끝에만 더한다.</summary>
    public enum StaffRole { Unload, Sort, Pick, Forklift = 4 } // 3 = 옛 반품 (M23-1 삭제, 2026-11-28) — 저장된 숫자를 지키려고 비워 둠

    /// <summary>알바 스탯 2종 (GDD 11.2). 각각 최소 1, 최대 5. 고용할 때 정해지고 바뀌지 않는다.</summary>
    [System.Serializable]
    public struct StaffStats
    {
        public int moveSpeed;
        public int carry;

        public StaffStats(int moveSpeed, int carry)
        {
            this.moveSpeed = moveSpeed;
            this.carry = carry;
        }

        public int Total => moveSpeed + carry;
    }

    /// <summary>알바 스탯 생성 · 효과 · 비용 · 외형 (GDD 11.1, 11.2, 11.7, 9.4).</summary>
    [CreateAssetMenu(menuName = "APC/Data/Staff Rules", fileName = "StaffRules")]
    public sealed class StaffRules : ScriptableObject
    {
        [Header("스탯 생성 (GDD 11.2)")]
        [SerializeField, Tooltip("스탯 총합과 확률 가중치 (가운데 값일수록 높게)")]
        List<WeightedInt> statTotalWeights = new()
        {
            new WeightedInt(2, 5), new WeightedInt(3, 10), new WeightedInt(4, 20), new WeightedInt(5, 25),
            new WeightedInt(6, 20), new WeightedInt(7, 12), new WeightedInt(8, 8),
        };
        [SerializeField, Min(1)] int statMin = 1;
        [SerializeField, Min(1)] int statMax = 5;

        [Header("스탯 효과")]
        [SerializeField, Min(1)] int baseCarry = 2;
        [SerializeField, Min(0), Tooltip("적재량 1포인트당 최대 적재 수 증가")] int carryPerPoint = 1;
        [SerializeField, Min(0.1f)] float baseMoveSpeed = 2.5f;
        [SerializeField, Min(0f), Tooltip("이동 속도 1포인트당 이동 속도 증가율")] float moveSpeedPerPoint = 0.2f;
        [SerializeField, Min(0.01f), Tooltip("집기/내려놓기 간격 (초)")] float pickInterval = 0.25f;
        [SerializeField, Min(1), Tooltip("지게차 알바 적재 수 (스탯 무관 고정, GDD 11.3 임시)")] int forkliftCarry = 4;

        [Header("작업")]
        [SerializeField, Min(0f), Tooltip("작업 지점(슬롯)에서 멈춘 뒤 상호작용을 시작하기까지 (초). 플레이어는 PlayerConfig")] float interactionDelay = 0.5f;
        [SerializeField, Min(0.05f), Tooltip("옮길 것이 이만큼(초) 없으면 그 작업을 끝낸다")] float workIdleTimeout = 0.5f;
        [SerializeField, Min(0.1f), Tooltip("작업 판단 간격 (초)")] float thinkInterval = 0.25f;
        [SerializeField, Min(1), Tooltip("한 프레임에 판단하는 알바 최대 수. 넘으면 다음 프레임으로 미룬다 — 느린 프레임에 판단이 몰려 더 느려지는 악순환 끊기 (2026-11-26 임시)")] int maxThinksPerFrame = 15;
        [SerializeField, Min(1f), Tooltip("할 일이 없어 기다릴 때(대기 위치 · 배달할 곳 없음) 판단 간격 배수 (2026-11-26 임시)")] float idleThinkMultiplier = 4f;

        [Header("서는 위치 · 대기 (2026-11-19 알바 상호작용 개편)")]
        [SerializeField, Min(0f), Tooltip("존 고르기 몰림 벌점 (m). 점수 = 거리 + 그 존에 가고 있거나 일하는 같은 직무 수 × 이 값 (임시)")] float crowdPenalty = 4f;
        [SerializeField, Min(0.1f), Tooltip("같은 존에서 일하는 알바끼리 떨어져 서는 거리 (m). 후보 자리가 이 거리 안에 다른 알바가 있으면 '차 있음' (임시)")] float standSpacing = 0.5f;
        [SerializeField, Min(0f), Tooltip("서는 위치는 존 가장자리에서 이만큼(m) 안쪽으로 (경계에 걸쳐 들락날락하지 않게)")] float zoneEdgeMargin = 0.3f;
        [SerializeField, Min(0.1f), Tooltip("할 일 없을 때 마지막 일한 존 가장자리에서 바깥으로 비켜 서는 거리 (m) (임시)")] float waitOffset = 0.6f;
        [SerializeField, Min(0.1f), Tooltip("대기하는 알바끼리 옆으로 벌려 서는 간격 (m) (임시)")] float waitSpacing = 0.6f;

        [Header("고용 (계약 PC 고용 탭)")]
        [SerializeField, Min(1), Tooltip("고용 탭 후보 수. 자동 교체 · [새로고침]으로 다시 뽑는다")] int candidateCount = 3;
        [SerializeField, Min(1f), Tooltip("후보 자동 교체 간격 (초). 엑셀 = 실제 30분 (M23-3). 파트와 따로 흐르고 팝업이 열려 있어도 멈추지 않는다 (일시정지에서만 멈춤)")] float candidateRefreshSeconds = 1800f;
        [SerializeField, Min(0), Tooltip("수동 [새로고침] 첫 가격 (M23-3, 엑셀 예시 ₩20 임시)")] int manualRefreshCost = 20;
        [SerializeField, Min(0), Tooltip("수동 [새로고침]을 누를 때마다 오르는 가격 (엑셀 예시 +₩10 임시). 자동 교체 때 처음 가격으로")] int manualRefreshCostStep = 10;

        [Header("비용")]
        [SerializeField, Min(0)] int hireCostPerStat = 15;
        [SerializeField, Min(0), Tooltip("파트 정산마다")] int wagePerStat = 4;
        [SerializeField, Min(0), Tooltip("지게차 알바 고용금 추가 (월급은 그대로, GDD 9.4 임시)")] int forkliftHireBonus = 300;

        [Header("외형 (GDD 11.1)")]
        [SerializeField, Range(0f, 1f), Tooltip("코스튬 알바가 나올 확률 (나머지는 물류 유니폼)")] float costumeChance = 0.1f;

        [Header("직무 색 (발밑 원판)")]
        [SerializeField] Color unloadColor = new(0.95f, 0.55f, 0.15f);
        [SerializeField] Color sortColor = new(0.15f, 0.75f, 0.75f);
        [SerializeField] Color pickColor = new(0.55f, 0.35f, 0.8f);
        [SerializeField] Color forkliftColor = new(0.95f, 0.8f, 0.15f);

        public int CandidateCount => candidateCount;
        public float CandidateRefreshSeconds => candidateRefreshSeconds;

        /// <summary>이번 자동 교체 주기에 수동 새로고침을 count번 했을 때 다음 가격.</summary>
        public int GetManualRefreshCost(int count) => manualRefreshCost + manualRefreshCostStep * count;
        public int StatMin => statMin;
        public int StatMax => statMax;
        public float PickInterval => pickInterval;
        public float InteractionDelay => interactionDelay;
        public float WorkIdleTimeout => workIdleTimeout;
        public float ThinkInterval => thinkInterval;
        public int MaxThinksPerFrame => maxThinksPerFrame;
        public float IdleThinkMultiplier => idleThinkMultiplier;
        public float CrowdPenalty => crowdPenalty;
        public float StandSpacing => standSpacing;
        public float ZoneEdgeMargin => zoneEdgeMargin;
        public float WaitOffset => waitOffset;
        public float WaitSpacing => waitSpacing;

        /// <summary>디버그 메뉴 [Costume 100%] (DebugMenu가 Play 시작마다 끈다).</summary>
        public static bool ForceCostume;

        public bool RollCostume() => ForceCostume || Random.value < costumeChance;

        /// <summary>최대 적재 수 = 기본 + 증가 × (적재량 − 1)</summary>
        public int GetCarryCapacity(int carry) => baseCarry + carryPerPoint * (carry - statMin);

        /// <summary>이동 속도 = 기본 × (1 + 증가율 × (이동 속도 − 1))</summary>
        public float GetMoveSpeed(int moveSpeed) => baseMoveSpeed * (1f + moveSpeedPerPoint * (moveSpeed - statMin));

        /// <summary>그 직무의 최대 적재 수: 지게차는 고정, 나머지는 적재량 스탯 (GDD 11.2 · 11.3).</summary>
        public int GetCarry(StaffRole role, int carry) => role == StaffRole.Forklift ? forkliftCarry : GetCarryCapacity(carry);

        /// <summary>고용금 = 스탯 총합 × 계수 (+ 지게차 추가금, GDD 9.4).</summary>
        public int GetHireCost(StaffRole role, int statTotal) => statTotal * hireCostPerStat + (role == StaffRole.Forklift ? forkliftHireBonus : 0);
        public int GetWage(int statTotal) => statTotal * wagePerStat;

        public Color GetRoleColor(StaffRole role) => role switch
        {
            StaffRole.Unload => unloadColor,
            StaffRole.Sort => sortColor,
            StaffRole.Pick => pickColor,
            _ => forkliftColor,
        };

        /// <summary>스탯 생성 (GDD 11.2): 총합을 가중치로 뽑고, 두 스탯을 최소값에서 시작해 남은 포인트를 무작위로 나눈다 (스탯당 최대값까지).</summary>
        public StaffStats RollStats()
        {
            var total = Mathf.Clamp(RollTotal(), statMin * 2, statMax * 2);
            var stats = new StaffStats(statMin, statMin);
            for (var left = total - statMin * 2; left > 0; left--)
            {
                var toSpeed = stats.carry >= statMax || (stats.moveSpeed < statMax && Random.value < 0.5f);
                if (toSpeed) stats.moveSpeed++;
                else stats.carry++;
            }
            Debug.Assert(stats.Total == total && stats.moveSpeed <= statMax && stats.carry <= statMax, "[StaffRules] 스탯 생성 오류");
            return stats;
        }

        int RollTotal()
        {
            var sum = 0;
            foreach (var w in statTotalWeights) sum += Mathf.Max(0, w.weight);
            if (sum <= 0) return statMin * 2;

            var roll = Random.Range(0, sum);
            foreach (var w in statTotalWeights)
            {
                roll -= Mathf.Max(0, w.weight);
                if (roll < 0) return w.value;
            }
            return statTotalWeights[^1].value;
        }
    }
}
