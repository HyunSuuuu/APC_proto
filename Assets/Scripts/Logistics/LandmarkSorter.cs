using System.Collections.Generic;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 메인 랜드마크 자동 분류기 (전체 맵, Full_설계 4장): 입구(`intake`, Scan 더미)에 쌓인 갈색 상자를 사람 없이 초당 `PerSecond`개씩 색별 자리로 보낸다.
    /// 막힌 색은 건너뛴다 (`SharedStorage.SortOne`). 상자는 이 오브젝트 아래에 있어 랜드마크를 옮기면 함께 간다.
    /// </summary>
    public sealed class LandmarkSorter : MonoBehaviour
    {
        [SerializeField, Tooltip("상자를 받는 입구 더미 (Scan)")] SharedStorage intake;
        [SerializeField, Tooltip("초당 분류 수 — 하차 트럭 강화 단계마다 (넘으면 마지막 값) `임시`")] float[] perSecond = { 3f, 5f, 8f };

        static readonly List<LandmarkSorter> Registered = new();

        public static List<LandmarkSorter> All => Registered; // 읽기만 한다 — 구체 타입은 foreach 박싱 방지

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Registered.Clear();

        /// <summary>몸체 한 변의 절반 (m).</summary>
        public const float HalfSize = 6f;

        public SharedStorage Intake => intake;

        [SerializeField, Tooltip("이 분류기가 맡는 상자 (메인 · 냉동 창고 · 온실 창고)")] CargoBranch branch;

        public CargoBranch Branch => branch;

        /// <summary>그 분류기 (창고는 연 뒤에만). 없으면 null.</summary>
        public static LandmarkSorter Of(CargoBranch branch)
        {
            foreach (var sorter in Registered) if (sorter.branch == branch) return sorter;
            return null;
        }

        /// <summary>그 분류기 입구가 받는 상자 출처.</summary>
        public static CargoOrigin OriginOf(CargoBranch branch) => branch switch
        {
            CargoBranch.Cold => CargoOrigin.Cold,
            CargoBranch.Green => CargoOrigin.Green,
            _ => CargoOrigin.Unscanned,
        };

        /// <summary>트럭에서 꺼낸 상자가 갈 분류기. 열린 창고만, 메인 옆 창고행 자리가 가득이면 메인으로 (메인 입구가 창고 상자로 막히지 않게).</summary>
        public static CargoBranch PickBranch()
            => Site.FullMap.Instance == null ? CargoBranch.Main
                : Site.FullMap.Instance.Config.BranchFor(Random.value, SharedStorage.TransferOf(CargoBranch.Cold) is { HasTransferRoom: true }, SharedStorage.TransferOf(CargoBranch.Green) is { HasTransferRoom: true });

        SharedStorage[] lines;

        /// <summary>색별 자리 · 창고행 자리 (역이 자동으로 싣는다). 창고행 자리는 창고가 열릴 때 켜진다.</summary>
        public SharedStorage[] Lines => lines ??= System.Array.FindAll(GetComponentsInChildren<SharedStorage>(true), s => s.Kind is StorageKind.Sorted or StorageKind.Transfer);
        public float PerSecond => perSecond[Mathf.Min(Core.GameManager.Instance.Upgrades.UnloadStage, perSecond.Length) - 1] * Site.ZoneBuilding.SorterScale;

        float timer;

        void Start()
        {
            if (Site.FullMap.Instance == null || !Site.FullMap.Instance.Config.Castle) return;
            var main = branch == CargoBranch.Main; // 뽑기 기계 유리통 · 앞문 / 창고 지붕 · 앞벽
            intake.FeedMachine(new Vector3(0f, main ? 7.6f : 3.2f, 0f), main ? Slide : _ => (new Vector3(0f, 0.2f, -2.1f), null));
            gameObject.AddComponent<SorterMotion>();
            if (Site.FullMap.Instance.Config.AnnexItem(branch) is not { } made) return;
            for (var i = 1; i < Lines.Length; i++) lines[i].transform.parent.gameObject.SetActive(false); // 한 가지만 나온다 (프리팹은 NewGame_Teams와 같이 씀)
            lines = new[] { lines[0] };
            lines[0].Repurpose(made, 4);
        }

        /// <summary>모델 앞면의 색 미끄럼틀: 왼쪽부터 빨강 · 노랑 · 파랑 · 보라 (보라에는 남은 초록).</summary>
        static (Vector3 from, Vector3? to) Slide(Data.ItemDefinition item)
        {
            var x = item.Id switch { "A" => -1.05f, "D" => -0.35f, "C" => 0.35f, _ => 1.05f };
            return (new Vector3(x, 1.5f, -1.4f), new Vector3(x, 0.2f, -1.9f));
        }

        void OnEnable() => Registered.Add(this);

        void OnDisable() => Registered.Remove(this);

        void Update()
        {
            var interval = 1f / PerSecond;
            timer = Mathf.Min(timer + Time.deltaTime, interval * 2f); // 쉬는 동안 밀린 만큼 한꺼번에 나오지 않게
            if (timer < interval) return;
            timer -= interval;
            intake.SortOne(); // 한 프레임에 1개
        }
    }
}
