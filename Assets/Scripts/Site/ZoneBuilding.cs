using APC.Core;
using APC.Staff;
using DG.Tweening;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 한 가지 일만 하는 구역 건물 (성 맵, 2026-12-23): 앞 발판에 돈을 내면 강화된다.
    /// 휴식 공간 = 알바 이동 속도, 알바 교육장 = 한 번에 드는 수, 설비 수리소 = 분류기 부품(`MachinePart`)을 팔고 플레이어가 끼우면 분류 속도. 값은 `FullMapConfig` `임시`.
    /// </summary>
    public sealed class ZoneBuilding : MonoBehaviour
    {
        public enum Kind { Rest, Training, Workshop }

        [SerializeField] Kind kind;
        [SerializeField, Tooltip("강화할 때 튀는 모습")] Transform art;
        [SerializeField, Tooltip("발판 자리 (로컬)")] Vector3 padSpot = new(0f, 0f, -4.5f);

        static readonly int[] levels = new int[3];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => System.Array.Clear(levels, 0, levels.Length);

        public static int Level(Kind kind) => levels[(int)kind];
        public static float WalkScale => 1f + (FullMap.Instance != null ? Level(Kind.Rest) * FullMap.Instance.Config.RestSpeed : 0f);

        /// <summary>분류기에 끼운 부품 수 (0 ~ 3).</summary>
        public static int SorterLevel => Level(Kind.Workshop);
        public static float SorterScale => FullMap.Instance == null ? 1f
            : FullMap.Instance.Config.Castle ? FullMap.Instance.Config.SorterSteps[SorterLevel] : 1f + SorterLevel * FullMap.Instance.Config.WorkshopSpeed;

        static MachinePart waiting; // 나왔는데 아직 안 끼운 분류기 부품

        /// <summary>다음 분류기 부품을 내놓는다. 첫 톱니바퀴는 새 게임에서 공짜 (`FullMapStart`).</summary>
        public static void DropSorterPart(Vector3 at) => waiting = MachinePart.Spawn(at, SorterLevel + 1,
            () => Logistics.LandmarkSorter.Of(Logistics.CargoBranch.Main) is { } sorter ? sorter.transform : null, () => levels[(int)Kind.Workshop]++);

        static int[] Prices => FullMap.Instance.Config.ZonePrices;

        Transform player;

        void Start()
        {
            player = FindFirstObjectByType<Characters.PlayerMover>().transform;
            StartCoroutine(SpawnPad());
        }

        string Title => kind switch
        {
            Kind.Rest => "알바 이동 속도 +",
            Kind.Training => $"알바 드는 수 {FullMap.Instance.Config.StaffCarry} → {FullMap.Instance.Config.StaffCarry + 1}",
            _ => SorterLevel == 1 ? "엔진" : "로켓",
        };

        /// <summary>플레이어가 비켜야 다음 발판이 나온다 (`LockedLandmark`와 같은 까닭).</summary>
        System.Collections.IEnumerator SpawnPad()
        {
            var parts = kind == Kind.Workshop;
            if (parts) yield return new WaitUntil(() => waiting == null && SorterLevel > 0); // 끼운 뒤 다음 것
            if (Level(kind) >= Prices.Length) yield break;
            yield return new WaitUntil(() => (player.position - transform.TransformPoint(padSpot)).sqrMagnitude > 2.5f * 2.5f);
            var pad = Instantiate(SiteGrid.Instance.GetComponent<SiteUnlocker>().PadPrefab, transform);
            pad.transform.localPosition = padSpot;
            pad.transform.rotation = Quaternion.identity;
            pad.Setup(null, Title, Prices[Level(kind)]);
            pad.Purchased += Upgrade;
            if (parts)
            {
                var sample = MachinePart.Build(SorterLevel + 1, pad.transform); // 무엇을 사는지 그림으로
                sample.localPosition = new Vector3(0f, 2.2f, 0f);
                sample.localScale *= 0.6f;
            }
            FacilityPop.Play(pad.transform);
        }

        void Upgrade()
        {
            if (kind == Kind.Workshop) DropSorterPart(transform.TransformPoint(padSpot + Vector3.back * 2.5f));
            else levels[(int)kind]++;
            art.DOKill(true);
            art.DOPunchScale(Vector3.one * 0.15f, 0.5f, 6, 0.5f).SetLink(gameObject);
            foreach (var worker in StaffWorker.All) worker.ApplyZoneBoost();
            StartCoroutine(SpawnPad());
        }

        /// <summary>디버그 [최종 형태]: 돈 없이 끝까지.</summary>
        internal void DebugMax()
        {
            StopAllCoroutines();
            foreach (var pad in GetComponentsInChildren<Interaction.PurchasePad>()) Destroy(pad.gameObject);
            levels[(int)kind] = Prices.Length;
            if (kind == Kind.Workshop) MachinePart.Clear();
            foreach (var worker in StaffWorker.All) worker.ApplyZoneBoost();
        }
    }
}
