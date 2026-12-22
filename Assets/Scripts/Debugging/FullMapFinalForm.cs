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
    /// 하차 · 메인 · 온실 · 상차 · 냉동을 도는 큰 고리와 역 → 적재함 → 알바를 직무별 최대로. 처음 자리의 랜드마크 · 사무실 기준이라, 옮겨 놓았으면 겹치는 것은 빼고 놓는다.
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

        // 기본 레일과 분류기 역 (73, −54)을 함께 쓴다 — 역이 하나는 레일 옆에 있어야 다시 깔 수 있다
        static readonly Vector2Int[] Rail = { new(27, -8), new(75, -8), new(75, -66), new(105, -66), new(105, -94), new(27, -94) };
        static readonly (float x, float z, float yaw)[] Stations =
        {
            (36f, -5.5f, 180f), (58f, -5.5f, 180f), (73f, -54f, 270f), (103f, -84f, 270f), (84f, -96f, 0f), (60f, -96f, 0f), (40f, -96f, 0f), (29f, -84f, 90f),
        };

        static readonly string[] ShelfIds = { "ShelfBrown", "ShelfBlue", "ShelfPurple", "ShelfGreen" };
        // 적재함 구역: 첫 자리 x · z, 칸 수 (6m마다), 줄 수 · 줄 간격 — 남쪽 상차 앞 · 두 창고 사이(시작 적재함 4개 줄의 양옆과 그 아래) · 서쪽 · 동쪽
        static readonly (float x, float z, int columns, int rows, float step)[] ShelfBlocks =
        {
            (15f, -102f, 18, 2, 4f), (44f, -72f, 2, 1, 5f), (82f, -72f, 2, 1, 5f), (47f, -78f, 7, 3, 5f), (12f, -70f, 2, 5, 5f), (111f, -70f, 2, 5, 5f),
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
                foreach (var station in new List<RailStation>(RailStation.All)) // 기본 고리의 역은 새 고리에서 떨어져 있다
                {
                    if (station.Beside(RailTrack.Instance)) continue;
                    station.HandOver();
                    station.gameObject.SetActive(false); // Destroy는 프레임 끝 — 바로 목록에서 빠지게
                    Object.Destroy(station.gameObject);
                }
                foreach (var (x, z, yaw) in Stations) Place(ObjectPlacer.StationId, x, z, yaw, Stations.Length, missed);
            }
            else missed.Add($"레일({why})");

            foreach (var block in ShelfBlocks)
                for (var row = 0; row < block.rows; row++)
                    for (var column = 0; column < block.columns; column++)
                        Place(ShelfIds[(column + row) % ShelfIds.Length], block.x + column * 6f, block.z - row * block.step, 0f, 25, missed);
            grid.NotifyMoved(); // 벽 · 길찾기 다시

            var staff = StaffService.Instance;
            foreach (var worker in new List<StaffWorker>(staff.Workers)) staff.Fire(worker);
            foreach (var role in new[] { StaffRole.Unload, StaffRole.Sort, StaffRole.Pick })
                for (var i = StaffService.SlotCount(role); i > 0; i--) staff.Spawn(role);

            yield return null; // 새 선반은 Start에서 1단계 용량으로 잡힌다
            Debug.Log($"[전체 맵] 최종 형태: {SiteExpansion.Instance.Stage.CurrentValue}단계 · 하차 {PlacedObject.CountPlaced("Unload")} · 상차 {Logistics.OutboundBay.All.Count} · 적재함 {Object.FindObjectsByType<Logistics.Shelf>(FindObjectsSortMode.None).Length} · 역 {RailStation.All.Count} · 기차 {TrainService.Instance.Running}대 · 알바 {staff.Workers.Count}명 · 못 놓음 {missed.Count}: {string.Join(", ", missed)}");
        }

        /// <summary>이미 max개 있거나 그 자리에 같은 것이 있으면 그대로 두고, 자리가 막혔으면 missed에 남긴다.</summary>
        static void Place(string id, float x, float z, float yaw, int max, List<string> missed)
        {
            if (PlacedObject.CountPlaced(id) >= max) return;
            foreach (var placed in PlacedObject.All) if (placed.Id == id && (placed.transform.position - new Vector3(x, 0f, z)).sqrMagnitude < 0.3f) return; // 시작 세트
            if (ObjectPlacer.DebugPlaceAt(id, new Vector3(x, 0f, z), yaw) == null) missed.Add($"{id}({x}, {z})");
        }
    }
}
