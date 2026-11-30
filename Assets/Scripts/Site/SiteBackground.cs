using APC.Core;
using R3;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 배경 모듈 (M14-7): 부지 밖 칸에 장식 프리팹을 놓는다.
    /// - 장 확장(SiteLayout.Stages, M28-1)이 있으면 **지금 장 크기에 맞춰 둘레를 다시 깐다**(`Rebuild`, 장이 넓어질 때마다):
    ///   하차 · 상차 구역이 바깥을 보는 칸 = 주차장 바닥(`parking`, 그 구역과 같은 회전), 위 · 아래 두 번째 줄 = 도로(`road`), 나머지 = 잔디.
    /// - 장이 없으면 옛 방식: `SiteLayout.Background` 표 그대로 처음 한 번.
    /// 걸을 수 없고 충돌체 · 해금 없음.
    /// </summary>
    public sealed class SiteBackground : MonoBehaviour
    {
        [Header("장 확장 둘레 (M28-1)")]
        [SerializeField, Tooltip("주차장 바닥 (Module_BgParking_1)")] GameObject parking;
        [SerializeField, Tooltip("가로 직선 도로 (Module_BgRoad_1)")] GameObject road;
        [SerializeField, Tooltip("위쪽 도로 회전")] int roadTopYaw = 270;
        [SerializeField, Tooltip("아래쪽 도로 회전")] int roadBottomYaw = 90;
        [SerializeField, Tooltip("잔디 (Module_BgGrass)")] GameObject grass;
        [SerializeField] int grassYaw = 90;
        [SerializeField, Min(2), Tooltip("부지 밖 몇 칸까지 깔까")] int ringDepth = 3;

        Transform root;

        void Start()
        {
            Rebuild();
            // 하차 · 상차 구역을 옮기면 주차장 바닥도 따라간다
            if (GameManager.Instance.Database.Site.Stages.Count > 0 && SiteGrid.Instance != null)
                SiteGrid.Instance.OnMoved.Subscribe(_ => Rebuild()).AddTo(this);
            if (GameManager.Instance.Database.Site.Stages.Count > 0 && SiteGrid.Instance != null)
                SiteGrid.Instance.OnUnlocked.Subscribe(_ => Rebuild()).AddTo(this); // 구역을 지으면 (M28-2 배치)
        }

        /// <summary>배경을 지우고 다시 깐다 (장 확장 · 시작).</summary>
        public void Rebuild()
        {
            var layout = GameManager.Instance.Database.Site;
            if (root != null) Destroy(root.gameObject);
            root = new GameObject("Background").transform;
            root.SetParent(transform, false);

            var expansion = SiteExpansion.Instance;
            if (layout.Stages.Count == 0 || expansion == null || parking == null || road == null || grass == null)
            {
                foreach (var placement in layout.Background)
                {
                    if (placement.prefab == null) continue;
                    Instantiate(placement.prefab, layout.CellCenter(placement.row, placement.column), Quaternion.Euler(0f, placement.rotation, 0f), root);
                }
                return;
            }

            var size = layout.Stages[expansion.Stage.CurrentValue - 1].size;
            var lots = new System.Collections.Generic.Dictionary<Vector2Int, int>(); // 주차장 칸 → 회전
            var grid = SiteGrid.Instance;
            foreach (var entry in grid.Entries)
            {
                var module = entry.instance;
                if (module == null || !module.gameObject.activeSelf) continue;
                if (module.GetComponentInChildren<Logistics.InboundBay>(true) == null && module.GetComponentInChildren<Logistics.OutboundBay>(true) == null) continue;
                var yaw = SiteGrid.YawOf(module);
                lots[grid.WorldToCell(module.transform.position) + Outward(yaw)] = yaw;
            }

            for (var row = 1 - ringDepth; row <= size.y + ringDepth; row++)
            for (var column = 1 - ringDepth; column <= size.x + ringDepth; column++)
            {
                if (row >= 1 && row <= size.y && column >= 1 && column <= size.x) continue; // 부지 안
                var cell = new Vector2Int(column, row);
                GameObject prefab;
                int yaw;
                if (lots.TryGetValue(cell, out var lotYaw)) (prefab, yaw) = (parking, lotYaw);
                else if (row == -1) (prefab, yaw) = (road, roadTopYaw);
                else if (row == size.y + 2) (prefab, yaw) = (road, roadBottomYaw);
                else (prefab, yaw) = (grass, grassYaw);
                Instantiate(prefab, layout.CellCenter(row, column), Quaternion.Euler(0f, yaw, 0f), root);
            }
        }

        /// <summary>회전 → 주차장(로컬 −x)이 있는 칸 방향 (x = 열, y = 행). 0 = 서, 90 = 북, 180 = 동, 270 = 남.</summary>
        static Vector2Int Outward(int yaw) => yaw switch
        {
            90 => new Vector2Int(0, -1),
            180 => new Vector2Int(1, 0),
            270 => new Vector2Int(0, 1),
            _ => new Vector2Int(-1, 0),
        };
    }
}
