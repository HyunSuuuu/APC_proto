using System.Collections;
using System.Collections.Generic;
using APC.Core;
using APC.Data;
using APC.Rail;
using APC.Site;
using APC.Staff;
using APC.UI;
using DG.Tweening;
using UnityEngine;

namespace APC.Debugging
{
    /// <summary>
    /// 전체 맵(NewGame) [최종 형태] — `DebugMenu`가 10 × 10까지 넓힌 뒤 부른다: 기차 · 냉동 · 온실 열고 최대 강화 → 하차 6 · 상차 8 →
    /// 하차 · 메인 · 온실 · 상차 · 냉동을 도는 큰 고리와 역 → 적재함 → 사장실을 가운데로, 메인 분류기는 북쪽으로(2026-12-23 회의) → 알바를 직무별 최대로 → 알바 발사대(`CannonShow`). 처음 자리의 랜드마크 · 사무실 기준이라, 옮겨 놓았으면 겹치는 것은 빼고 놓는다.
    /// </summary>
    static class FullMapFinalForm
    {
        // 부지 = x 6 ~ 126 · z 6 ~ −114. 가운데 하차 · 상차 2곳은 시작 세트가 이미 그 줄에 있다
        static readonly float[] UnloadX = { 66f, 56f, 46f, 36f, 26f, 76f };
        static readonly (string id, float x)[] Loads =
        {
            ("LoadBrown", 60f), ("LoadBlue", 72f), ("LoadGreen", 24f), ("LoadPurple", 36f), ("LoadBlue", 48f), ("LoadBrown", 84f), ("LoadPurple", 96f), ("LoadGreen", 108f),
        };
        const float UnloadZ = 3f, LoadZ = -112f;

        // 분류기 역 (73, −54)이 새 레일 옆에도 있어야 다시 깔 수 있다 — 깐 뒤에 (73, −28)로 바꾼다
        static readonly Vector2Int[] Rail = { new(27, -8), new(75, -8), new(75, -66), new(105, -66), new(105, -94), new(27, -94) };
        static readonly (float x, float z, float yaw)[] Stations =
        {
            (36f, -5.5f, 180f), (58f, -5.5f, 180f), (73f, -28f, 270f), (103f, -84f, 270f), (84f, -96f, 0f), (60f, -96f, 0f), (40f, -96f, 0f), (29f, -84f, 90f),
        };

        static readonly string[] ShelfIds = { "ShelfBrown", "ShelfBlue", "ShelfPurple", "ShelfGreen" };
        // 적재함 구역: 첫 자리 x · z, 칸 수 (6m마다), 줄 수 · 줄 간격 — 남쪽 상차 앞 · 두 창고 사이(시작 적재함 4개 줄 아래) · 서쪽 · 동쪽
        static readonly (float x, float z, int columns, int rows, float step)[] ShelfBlocks =
        {
            (15f, -102f, 18, 2, 4f), (47f, -78f, 7, 3, 5f), (12f, -70f, 2, 5, 5f), (111f, -70f, 2, 5, 5f),
        };

        public static IEnumerator Build()
        {
            var grid = SiteGrid.Instance;
            foreach (var entry in grid.Entries) if (entry.instance != null) entry.instance.transform.DOKill(true); // 커지는 연출 중에 놓으면 자리가 틀어진다
            yield return null; // 벽을 따라간 상하차가 자리 잡은 뒤

            foreach (var landmark in Object.FindObjectsByType<TrainLandmark>(FindObjectsSortMode.None)) landmark.DebugMax();
            foreach (var landmark in Object.FindObjectsByType<AnnexLandmark>(FindObjectsSortMode.None)) landmark.DebugMax();

            var missed = new List<string>();
            foreach (var x in UnloadX) Place("Unload", x, UnloadZ, 90f, UnloadX.Length, missed);
            foreach (var (id, x) in Loads) Place(id, x, LoadZ, 270f, 2, missed);

            if (RailTrack.Instance.Set(Rail, out var why))
            {
                var old = new List<RailStation>(RailStation.All);
                foreach (var (x, z, yaw) in Stations) Place(ObjectPlacer.StationId, x, z, yaw, 99, missed); // 새 역 먼저 — 옛 역의 상자를 넘겨받는다
                foreach (var station in old)
                {
                    if (System.Array.Exists(Stations, s => Near(station.transform.position, new Vector3(s.x, 0f, s.z)))) continue;
                    station.HandOver();
                    station.gameObject.SetActive(false); // Destroy는 프레임 끝 — 바로 목록에서 빠지게
                    Object.Destroy(station.gameObject);
                }
            }
            else missed.Add($"레일({why})");

            foreach (var block in ShelfBlocks)
                for (var row = 0; row < block.rows; row++)
                    for (var column = 0; column < block.columns; column++)
                        Place(ShelfIds[(column + row) % ShelfIds.Length], block.x + column * 6f, block.z - row * block.step, 0f, 25, missed);
            CenterOffice(grid);
            foreach (var (id, x, z, yaw) in Props) Place(id, x, z, yaw, 99, missed);
            if (CannonShow.Instance != null) CannonShow.Instance.Begin();
            if (TeamShow.Instance != null) TeamShow.Instance.Begin(); // `NewGame_Teams` 씬
            grid.NotifyMoved(); // 벽 · 길찾기 다시

            var staff = StaffService.Instance;
            foreach (var worker in new List<StaffWorker>(staff.Workers)) staff.Fire(worker);
            foreach (var role in new[] { StaffRole.Unload, StaffRole.Sort, StaffRole.Pick })
                for (var i = StaffService.SlotCount(role); i > 0; i--) staff.Spawn(role);

            yield return null; // 새 선반은 Start에서 1단계 용량으로 잡힌다
            Debug.Log($"[전체 맵] 최종 형태: {SiteExpansion.Instance.Stage.CurrentValue}단계 · 하차 {PlacedObject.CountPlaced("Unload")} · 상차 {Logistics.OutboundBay.All.Count} · 적재함 {Object.FindObjectsByType<Logistics.Shelf>(FindObjectsSortMode.None).Length} · 역 {RailStation.All.Count} · 기차 {TrainService.Instance.Running}대 · 알바 {staff.Workers.Count}명 · 못 놓음 {missed.Count}: {string.Join(", ", missed)}");
        }

        static readonly Vector3 OfficeAt = new(60f, 0f, -48f), SorterAt = new(64f, 0f, -28f), PiggyAt = new(48.5f, 0f, -43f);

        // 새 구역 소품: 교육 (36, −24) · 설비 (36, −54) · 휴식 (100, −50) 둘레
        static readonly (string id, float x, float z, float yaw)[] Props =
        {
            ("DecorOfficeShelfBox", 30f, -29f, 0f), ("DecorOfficeShelfDocs", 42f, -19f, 0f), ("DecorPlantPot", 30f, -19f, 0f),
            ("DecorWagon", 30f, -59f, 0f), ("DecorHandPallet", 42f, -59f, 0f), ("DecorRolltainer", 30f, -49f, 0f),
            ("DecorPalmTree", 94f, -44f, 0f), ("DecorPalmTree", 107f, -44f, 0f), ("DecorSofa", 95f, -56f, 0f), ("DecorVending", 107f, -56f, 0f), ("DecorTreeSmall", 91f, -50f, 0f),
        };

        /// <summary>사장실을 맵 가운데 구역으로, 거기 있던 메인 분류기는 하차장 쪽으로, 저금통은 사장실 옆으로.</summary>
        static void CenterOffice(SiteGrid grid)
        {
            ObjectPlacer.DebugMoveTo(Logistics.LandmarkSorter.Of(Logistics.CargoBranch.Main).transform, SorterAt);
            SiteModule office = null;
            foreach (var entry in grid.Entries)
                if (entry.instance != null && entry.instance.gameObject.activeSelf && entry.instance.Kind != SiteModule.ModuleKind.Empty) office = entry.instance;
            var to = grid.WorldToCell(OfficeAt);
            var other = grid.ModuleAt(to);
            if (other != office)
            {
                var from = grid.WorldToCell(office.transform.position);
                grid.ApplyArrangement(new Dictionary<SiteModule, (Vector2Int, int)> { [office] = (to, SiteGrid.YawOf(office)), [other] = (from, SiteGrid.YawOf(other)) });
                office.transform.DOKill(true); // 커지는 연출 중에 대포 자리를 잡으면 틀어진다
            }
            foreach (var placed in PlacedObject.All) if (placed.Id == "LandmarkPiggy") { ObjectPlacer.DebugMoveTo(placed.transform, PiggyAt); break; }

            var player = Object.FindFirstObjectByType<Characters.PlayerMover>();
            if (Mathf.Abs(player.transform.position.x - OfficeAt.x) > 7f || Mathf.Abs(player.transform.position.z - OfficeAt.z) > 7f) return;
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false; // 켜 두면 위치를 직접 못 바꾼다
            player.transform.position = new Vector3(66f, 0.1f, -58f); // 옮겨 온 사장실 벽에 끼지 않게
            controller.enabled = true;
        }

        static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 0.3f;

        /// <summary>이미 max개 있거나 그 자리에 같은 것이 있으면 그대로 두고, 자리가 막혔으면 missed에 남긴다.</summary>
        static void Place(string id, float x, float z, float yaw, int max, List<string> missed)
        {
            if (PlacedObject.CountPlaced(id) >= max) return;
            foreach (var placed in PlacedObject.All) if (placed.Id == id && (placed.transform.position - new Vector3(x, 0f, z)).sqrMagnitude < 0.3f) return; // 시작 세트
            if (ObjectPlacer.DebugPlaceAt(id, new Vector3(x, 0f, z), yaw) == null) missed.Add($"{id}({x}, {z})");
        }
    }
}
