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
    /// 해금 · 이동 · 장 확장은 `RequestRebuild`로 표시만 하고 LateUpdate에서 프레임당 한 번 다시 깐다 (2026-12-03 — 세이브 불러오기 한 프레임에 약 40번 다시 깔아 11초 · 메시 +1.3GB).
    /// 실행 순서 −10: 같은 프레임 WallCutout.LateUpdate 스캔보다 먼저 깔아야 새 나무 · 가로등이 컷아웃 재질로 바뀐다.
    /// </summary>
    [DefaultExecutionOrder(-10)]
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
        bool dirty;

        void Start()
        {
            Rebuild();
            // 하차 · 상차 구역을 옮기면 주차장 바닥도 따라간다
            if (GameManager.Instance.Database.Site.Stages.Count > 0 && SiteGrid.Instance != null)
                SiteGrid.Instance.OnMoved.Subscribe(_ => RequestRebuild()).AddTo(this);
            if (GameManager.Instance.Database.Site.Stages.Count > 0 && SiteGrid.Instance != null)
                SiteGrid.Instance.OnUnlocked.Subscribe(_ => RequestRebuild()).AddTo(this); // 구역을 지으면 (M28-2 배치)
        }

        /// <summary>이번 프레임 끝(LateUpdate)에 한 번 다시 깐다. 한 프레임에 여러 번 불러도 한 번.</summary>
        public void RequestRebuild() => dirty = true;

        void LateUpdate()
        {
            if (!dirty) return;
            Rebuild();
        }

        /// <summary>배경을 지우고 다시 깐다 (장 확장 · 시작).</summary>
        public void Rebuild()
        {
            dirty = false;
            var layout = GameManager.Instance.Database.Site;
            if (root != null) Destroy(root.gameObject);
            foreach (var mesh in merged) Destroy(mesh);
            merged.Clear();
            root = new GameObject("Background").transform;
            root.SetParent(transform, false);

            var expansion = SiteExpansion.Instance;
            if (layout.Stages.Count == 0 || expansion == null || parking == null || road == null || grass == null)
            {
                foreach (var placement in layout.Background)
                {
                    if (placement.prefab == null) continue;
                    Place(placement.prefab, placement.row, placement.column, placement.rotation);
                }
                MergeChunks();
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
                Place(prefab, row, column, yaw);
            }
            MergeChunks();
        }

        const int ChunkCells = 3; // 묶음 한 변 (칸). 둘레 두께(ringDepth 3)와 같게
        readonly System.Collections.Generic.List<Mesh> merged = new();
        readonly System.Collections.Generic.Dictionary<Vector2Int, Transform> chunks = new();

        void Place(GameObject prefab, int row, int column, int yaw)
        {
            var key = new Vector2Int(Mathf.FloorToInt(row / (float)ChunkCells), Mathf.FloorToInt(column / (float)ChunkCells));
            if (!chunks.TryGetValue(key, out var chunk))
            {
                chunk = new GameObject($"Chunk_{key.x}_{key.y}").transform;
                chunk.SetParent(root, false);
                chunks[key] = chunk;
            }
            Instantiate(prefab, GameManager.Instance.Database.Site.CellCenter(row, column), Quaternion.Euler(0f, yaw, 0f), chunk);
        }

        readonly System.Collections.Generic.List<Renderer> mergedRenderers = new();
        readonly System.Collections.Generic.List<Renderer> sourceRenderers = new();
        bool zoomSubscribed;

        /// <summary>
        /// 배경을 3×3칸 묶음마다 머티리얼별로 합친다 (2026-12-01): 줌 아웃 때 배치 699 중 약 300이 배경 장식(데이지 · 튤립 · 나무 · 가로등 · 바닥) 렌더러였다 → 303.
        /// 모듈 하나씩 합치면 화면에 모듈 35개 × 재질 3~4 = 약 150이 남아 묶음으로 합친다.
        /// 합친 메시는 **줌 아웃(CameraRig.ZoomedOut)일 때만** 켠다: 가까이선 묶음이 화면에 조금만 걸려도 통째로 그려져 배치 174 → 194 · 삼각형 14만 → 34만이라 원본(렌더러별 컬링)이 낫다.
        /// 나무 · 가로등(컷아웃 대상)은 그것끼리 합쳐 이름을 지킨다 — WallCutout.Scan보다 먼저(같은 프레임) 불려야 원래 재질로 합쳐진다.
        /// </summary>
        void MergeChunks()
        {
            mergedRenderers.Clear();
            sourceRenderers.Clear();
            var cutout = Visuals.WallCutout.Active;
            foreach (var chunk in chunks.Values) ModuleFloor.Combine(chunk, "BgMerged", cutout != null ? cutout.IsWall : null, merged, mergedRenderers, sourceRenderers);
            chunks.Clear();

            var rig = Cameras.CameraRig.Instance;
            if (rig == null) return; // 카메라가 없으면 합친 채로 둔다
            if (!zoomSubscribed)
            {
                zoomSubscribed = true;
                rig.ZoomedOut.Subscribe(UseMerged).AddTo(this);
            }
            else UseMerged(rig.ZoomedOut.CurrentValue);
        }

        void UseMerged(bool far)
        {
            foreach (var r in mergedRenderers) if (r != null) r.enabled = far;
            foreach (var r in sourceRenderers) if (r != null) r.enabled = !far;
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
