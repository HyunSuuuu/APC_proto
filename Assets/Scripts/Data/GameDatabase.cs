using System.Collections.Generic;
using UnityEngine;

namespace APC.Data
{
    /// <summary>모든 데이터 테이블의 진입점. GameManager가 이 에셋 하나만 참조한다.</summary>
    [CreateAssetMenu(menuName = "APC/Data/Game Database", fileName = "GameDatabase")]
    public sealed class GameDatabase : ScriptableObject
    {
        [SerializeField] List<CompanyDefinition> companies = new();
        [SerializeField] LevelTable levels;
        [SerializeField] EconomyConfig economy;
        [SerializeField] OrderRules orders;
        [SerializeField] SiteLayout site;
        [SerializeField] StaffRules staff;
        [SerializeField] PlayerConfig player;
        [SerializeField] ControlsConfig controls;
        [SerializeField] CarryConfig carry;
        [SerializeField] LogisticsConfig logistics;
        [SerializeField, Tooltip("황금 트럭 확률 · 값 · 연출. 비면 기본값")] GoldenTruckConfig goldenTruck;
        [SerializeField, Tooltip("벽 반투명 (플레이어를 가린 벽 · 주차장). 비면 안 함")] WallFadeConfig wallFade;
        [SerializeField, Tooltip("알바 A* 길찾기 격자 (DEBUG `Path A*`일 때). 비면 기본값")] NavGridConfig navGrid;
        [SerializeField, Tooltip("오브젝트 목록 (M31-1 — 기능 · 꾸미기)")] ObjectCatalog objects;
        [SerializeField, Tooltip("배치 화면 카메라 (M31-1). 비면 기본값")] PlacementCameraConfig placementCamera;

        public List<CompanyDefinition> Companies => companies; // 읽기만 한다 — 구체 타입은 foreach 박싱 방지 (스캔 색 찾기, 2026-11-26)

        /// <summary>색에 뜻이 없는 트럭(상차 · 일반 하차)의 모델: 회사 트럭 색(갈 · 초 · 파 · 보) 중 무작위, 그 단계 크기 (M36-2, 사용자 2026-12-02). 회사가 없으면 일반(갈색).</summary>
        public UnityEngine.GameObject GetRandomTruckModel(int truckStep)
        {
            var n = 0;
            foreach (var c in companies) if (c != null && c.GetTruckModel(truckStep) != null) n++;
            var pick = UnityEngine.Random.Range(0, n);
            foreach (var c in companies)
            {
                if (c == null || c.GetTruckModel(truckStep) == null) continue;
                if (pick-- == 0) return c.GetTruckModel(truckStep);
            }
            return logistics.GetNormalTruckModel(truckStep);
        }
        public LogisticsConfig Logistics => logistics;
        public GoldenTruckConfig GoldenTruck => GoldenTruckConfig.OrDefault(goldenTruck);
        public PlayerConfig Player => player;
        public ControlsConfig Controls => controls;
        public CarryConfig Carry => carry;
        public WallFadeConfig WallFade => wallFade;
        public NavGridConfig NavGrid => NavGridConfig.OrDefault(navGrid);
        public ObjectCatalog Objects => objects;
        public PlacementCameraConfig PlacementCamera => PlacementCameraConfig.OrDefault(placementCamera);

        /// <summary>품목이 속한 회사. 없으면 null.</summary>
        public CompanyDefinition GetCompanyOf(ItemDefinition item)
        {
            foreach (var company in companies)
            {
                if (company == null) continue;
                foreach (var candidate in company.Items)
                {
                    if (candidate == item) return company;
                }
            }
            return null;
        }
        public LevelTable Levels => levels;
        public EconomyConfig Economy => economy;
        public OrderRules Orders => orders;
        public SiteLayout Site => site;
        public StaffRules Staff => staff;

        /// <summary>비어 있는 참조를 찾는다. 문제가 없으면 true.</summary>
        public bool Validate(out string error)
        {
            error = levels == null ? nameof(levels)
                : economy == null ? nameof(economy)
                : orders == null ? nameof(orders)
                : site == null ? nameof(site)
                : staff == null ? nameof(staff)
                : player == null ? nameof(player)
                : controls == null ? nameof(controls)
                : carry == null ? nameof(carry)
                : logistics == null ? nameof(logistics)
                : companies.Count == 0 || companies.Contains(null) ? nameof(companies)
                : null;
            return error == null;
        }
    }
}
