using System.Collections;
using System.Collections.Generic;
using APC.Core;
using APC.Data;
using APC.Orders;
using DG.Tweening;
using R3;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 상차 베이 1곳 (GDD 7.6, 8.3). 상차 주차장 모듈 안에 있다.
    /// 칸이 비면 **새 주문을 바로 만들어**(OrderService.CreateForTruck) 그 트럭이 주차 칸 바깥쪽에 나타나 **후진으로 곧장** 주차하고,
    /// 주문을 다 실으면 앞으로 나가 사라지며 옆 현금 존에 보상이 쌓인다 (GDD 7.6 · 8.2). InboundBay와 같은 방식이라 모듈이 어디에 붙든 혼자 동작한다.
    /// 파트 · 하루가 바뀌어도 정차한 트럭은 주문을 다 실을 때까지 남는다 (M26-1 — 옛: 하루 끝에 덜 실은 채 떠남).
    /// </summary>
    public sealed class OutboundBay : MonoBehaviour
    {
        const float AppearDuration = 0.25f;

        [SerializeField] OutboundTruck truckPrefab;
        [SerializeField, Tooltip("주차 위치 · 방향. 앞(+z) = 바깥쪽, 뒷문은 물류센터 쪽")] Transform parkPoint;
        [SerializeField, Tooltip("트럭이 나타나고 사라지는 위치 (주차 위치에서 바깥쪽)")] Transform spawnPoint;
        [SerializeField, Tooltip("주문 보상 현금이 쌓이는 곳 (상차 존 옆)")] CashZone cashZone;

        /// <summary>정차해서 상차를 받는 중인 트럭. 없으면 null.</summary>
        public OutboundTruck DockedTruck { get; private set; }

        static readonly List<OutboundBay> Registered = new();

        /// <summary>켜진 상차 칸 전부 (남은 시간 보너스 판단, M17-3).</summary>
        public static IReadOnlyList<OutboundBay> All => Registered;

        /// <summary>주차 위치 · 방향 (앞 = 바깥쪽). 밤 문 빛(DayLighting)이 문 자리를 잰다.</summary>
        public Transform ParkPoint => parkPoint;

        /// <summary>
        /// 이 상차 칸의 색 (2026-12-11 사용자, 레벨디자인 `상차는 지역마다 1개`): 모듈 `Out{n}` = 회사 목록 n번째(갈색 · 초록 · 파랑 · 보라).
        /// null = 배치 id가 `Out{n}`이 아닌 테스트 모듈 — 아무 색이나 (옛 동작).
        /// </summary>
        public CompanyDefinition Company { get; private set; }

        /// <summary>그 색 트럭이 올 상차 칸이 있나 (새 지역 상자가 섞여 오는 조건).</summary>
        public static bool HasBayFor(CompanyDefinition company)
        {
            foreach (var bay in Registered)
            {
                if (bay.Company == null || bay.Company == company) return true;
            }
            return false;
        }

        static CompanyDefinition ColorOf(Transform t)
        {
            var module = t.GetComponentInParent<Site.SiteModule>();
            const string prefix = "Module_Out";
            if (module == null || !module.name.StartsWith(prefix) || !int.TryParse(module.name.Substring(prefix.Length), out var n)) return null;
            var companies = GameManager.Instance.Database.Companies;
            return n >= 1 && n <= companies.Count ? companies[n - 1] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Registered.Clear();

        void OnEnable() => Registered.Add(this);
        void OnDisable() => Registered.Remove(this);

        Order current; // 파트 · 하루가 바뀌어도 정차한 트럭은 다 실을 때까지 남는다 (M26-1)

        IEnumerator Start()
        {
            var gm = GameManager.Instance;
            var config = gm.Database.Logistics;
            Company = ColorOf(transform); // 모듈 이름(Module_{id})은 Instantiate 뒤에 붙으므로 OnEnable이 아니라 여기서
            if (truckPrefab != null) TruckPool.Prewarm(truckPrefab, 2); // 임시: 트럭 TMP Awake 비용을 시작 때

            while (true)
            {
                Order order = null;
                current = null;
                // 파트 진행 중이면 언제나 새 트럭 (M26-1 — 모든 파트에 상차, 튜토리얼만 상차 파트에서)
                yield return new WaitUntil(() => Economy.PartService.OutboundOpen && OrderService.Instance != null && (order = OrderService.Instance.CreateForTruck(Company)) != null);
                var orders = OrderService.Instance;

                // 로컬 좌표로 움직인다 (확장 모듈이 커지는 중에 나와도 제자리로, InboundBay와 같음)
                var truck = TruckPool.Get(truckPrefab, transform);
                truck.Assign(order);
                current = order;

                var t = truck.transform;
                t.SetLocalPositionAndRotation(spawnPoint.localPosition, parkPoint.localRotation);
                t.localScale = Vector3.zero;
                yield return DOTween.Sequence()
                    .Append(t.DOScale(1f, AppearDuration).SetEase(Ease.OutBack))
                    .Append(t.DOLocalMove(parkPoint.localPosition, config.OutboundReverseDuration).SetEase(Ease.OutCubic))
                    .SetLink(truck.gameObject)
                    .WaitForCompletion();
                // 주차 → 뒷문이 다 열린 뒤에 싣기 시작 (M36-2)
                truck.TryGetComponent<TruckRig>(out var rig);
                if (rig != null)
                {
                    rig.SetDoorsOpen(true);
                    yield return new WaitUntil(() => rig.DoorsOpen);
                }
                DockedTruck = truck;
                orders.MarkDocked(order);

                yield return new WaitUntil(() => order.IsFulfilled);
                DockedTruck = null;

                // 마지막 상자가 뒷문에 들어갈 때까지 기다렸다가 출발한다. 출발하는 순간 출고 현금 (GDD 7.6).
                yield return new WaitForSeconds(gm.Database.Carry.FlyDuration);
                var reward = orders.Complete(order);
                Economy.PartService.Instance?.CountShipment(order.LoadedCount, reward); // 영수증 집계
                if (cashZone != null) cashZone.AddCash(reward);
                if (rig != null) // 문을 닫고 나서 출발
                {
                    rig.SetDoorsOpen(false);
                    yield return new WaitUntil(() => rig.DoorsClosed);
                }
                DOTween.Sequence()
                    .Append(t.DOLocalMove(spawnPoint.localPosition, config.OutboundLeaveDuration).SetEase(Ease.InCubic))
                    .Append(t.DOScale(0f, AppearDuration).SetEase(Ease.InBack))
                    .SetLink(truck.gameObject)
                    .OnComplete(() => TruckPool.Release(truck));
                yield return new WaitForSeconds(order.Lines[0].Company.GetOutboundReturn(gm.Upgrades.TruckStep.CurrentValue)); // 돌아오는 시간 (M46-5, 옛 OutboundRespawnDelay)
            }
        }

        void OnDrawGizmos()
        {
            if (parkPoint == null || spawnPoint == null) return;
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.9f);
            Gizmos.DrawLine(spawnPoint.position + Vector3.up * 0.5f, parkPoint.position + Vector3.up * 0.5f);
            Gizmos.DrawWireSphere(spawnPoint.position + Vector3.up * 0.5f, 0.4f);
        }
    }
}
