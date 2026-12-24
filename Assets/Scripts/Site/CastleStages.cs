using System.Collections.Generic;
using APC.Core;
using APC.Data;
using APC.Rail;
using APC.UI;
using DG.Tweening;
using UnityEngine;

namespace APC.Site
{
    /// <summary>보관 알바와 기차가 나눠 맡는 구역 (성 맵). 순서 = 사람이 모자랄 때 채우는 순서.</summary>
    public enum WorkZone { None, Sorter, Lower, Middle, Warm, Cold }

    /// <summary>
    /// 성이 키우는 전체 맵(NewGame)의 단계별 정해진 배치 (2026-12-23 사용자, 최종 형태 그림): 3 × 4 → 6 × 6 → 10 × 10.
    /// 하차 = 서쪽 벽, 상차 = 동쪽 벽(칸마다 하나), 성 = 땅 가운데, 사장실 = 오른쪽 아래 구석(1 → 2 → 3칸).
    /// 바닥 퍼즐(8m, 경계 = 6m + 8m × n)에 맞춘다: 성 · 적재함 = 퍼즐 가운데, 구역 테두리 = 퍼즐 경계나 반(4m). 게임 시작 · 성 업그레이드 · [최종 형태] 치트가 모두 이 표를 쓴다.
    /// </summary>
    public static class CastleStages
    {
        public readonly struct Spot
        {
            public readonly string Id;
            public readonly float X, Z, Yaw;
            public Spot(string id, float x, float z, float yaw = 0f) => (Id, X, Z, Yaw) = (id, x, z, yaw);
            public Vector3 At => new(X, 0f, Z);
        }

        public const int Count = 3;
        public const string Castle = "LandmarkCastle", Sorter = "LandmarkMain", Cold = "LandmarkCold", Warm = "LandmarkGreen", Train = "LandmarkTrain",
            Rest = "LandmarkRest", Training = "LandmarkTraining", Workshop = "LandmarkWorkshop";

        const float Cell = 12f, Piece = 8f; // 퍼즐 한 개
        static readonly string[] Loads = { "LoadBrown", "LoadBlue", "LoadGreen", "LoadPurple" };
        static readonly string[] BigLoads = { "LoadBrown", "LoadBlue", "LoadCold", "LoadCold", "LoadBrown", "LoadPurple", "LoadWarm", "LoadWarm", "LoadGreen" }; // 3단계: 들어오는 비율대로
        static readonly string[] Shelves = { "ShelfBrown", "ShelfBlue", "ShelfGreen", "ShelfPurple" };

        /// <summary>그 단계 땅 (x = 열, y = 행).</summary>
        public static RectInt Cells(int stage) => stage switch { 1 => new RectInt(4, 4, 3, 4), 2 => new RectInt(3, 3, 6, 6), _ => new RectInt(1, 1, 10, 10) };

        /// <summary>칸(1 ~ 10)이 열리는 단계.</summary>
        public static int StageOf(int row, int column)
        {
            for (var stage = 1; stage < Count; stage++) if (Cells(stage).Contains(new Vector2Int(column, row))) return stage;
            return Count;
        }

        /// <summary>사장실 · 사무실 · 인사 담당실 칸. 구석이 사장실, 왼쪽으로 하나씩 늘어난다.</summary>
        public static readonly string[] Rooms = { "BossRoom", "OfficeRoom", "HrRoom" };

        public static Vector2Int RoomCell(int stage, int room)
        {
            var cells = Cells(stage);
            return new Vector2Int(cells.xMax - 1 - room, cells.yMax - 1);
        }

        /// <summary>문이 안쪽(북쪽)을 보게.</summary>
        public const int RoomYaw = 180;

        /// <summary>기차 고리 모서리 (3단계).</summary>
        public static readonly Vector2Int[] Rail = { new(33, -9), new(87, -9), new(87, -60), new(99, -60), new(99, -99), new(57, -99), new(57, -78), new(33, -78) };

        /// <summary>역 6곳 (그림의 정차 지점): 분류 · 냉동 · 휴식 · 보관–보온 · 보관–교육 · 아래 보관.</summary>
        public static readonly Spot[] Stations =
        {
            new(ObjectPlacer.StationId, 35f, -56f, 270f), new(ObjectPlacer.StationId, 31f, -14f, 90f), new(ObjectPlacer.StationId, 85f, -15f, 90f),
            new(ObjectPlacer.StationId, 89f, -30f, 270f), new(ObjectPlacer.StationId, 97f, -80f, 90f), new(ObjectPlacer.StationId, 76f, -101f, 180f),
        };

        /// <summary>`Stations`와 같은 차례로, 역이 맡은 구역.</summary>
        public static readonly WorkZone[] StationZones = { WorkZone.Sorter, WorkZone.Cold, WorkZone.Middle, WorkZone.Warm, WorkZone.Lower, WorkZone.Lower };

        public static Vector3 PlayerStart => new(63f, 0.1f, -59f);

        /// <summary>그 단계에 놓이는 것 전부 (방 안 가구 · 역 제외).</summary>
        public static List<Spot> Spots(int stage)
        {
            var list = new List<Spot>();
            var cells = Cells(stage);
            float west = cells.xMin * Cell - 6f, east = (cells.xMax - 1) * Cell + 6f;
            var n = 0;
            for (var row = cells.yMin; row < cells.yMax; row++)
            {
                var z = -(row - 1) * Cell;
                if (stage > 1 || row is 5 or 6) list.Add(new Spot("Unload", west + 3f, z, 0f)); // 1단계는 두 곳만
                if (row < cells.yMax - 1 && (stage > 1 || row is 5 or 6)) list.Add(new Spot((stage == Count ? BigLoads : Loads)[n++ % (stage == Count ? BigLoads : Loads).Length], east - 2f, z, 180f)); // 맨 아래 줄은 사장실
            }
            switch (stage)
            {
                case 1:
                    list.Add(new Spot(Castle, 58f, -54f));
                    list.Add(new Spot(Sorter, 52f, -36f, 270f));
                    for (var i = 0; i < 4; i++) list.Add(new Spot(Shelves[i / 2], 66f + i % 2 * Piece, -36f - i / 2 * 4f));
                    break;
                case 2:
                    list.Add(new Spot(Castle, 66f, -54f));
                    list.Add(new Spot(Sorter, 48f, -56f, 270f));
                    list.Add(new Spot(Rest, 88f, -28f));
                    list.Add(new Spot(Training, 88f, -60f));
                    list.Add(new Spot(Workshop, 48f, -80f));
                    Storage(list, 66f, -28f, Shelves[0], Shelves[1], Shelves[2]);
                    Storage(list, 66f, -68f, Shelves[0], Shelves[1], Shelves[2]);
                    break;
                default:
                    list.Add(new Spot(Castle, 66f, -54f));
                    list.Add(new Spot(Sorter, 44f, -56f, 270f));
                    list.Add(new Spot(Cold, 24f, -12f));
                    list.Add(new Spot(Warm, 96f, -28f));
                    list.Add(new Spot(Rest, 96f, -8f));
                    list.Add(new Spot(Training, 108f, -76f));
                    list.Add(new Spot(Workshop, 28f, -88f));
                    list.Add(new Spot(Train, 24f, -68f));
                    Storage(list, 66f, -30f, "ShelfBrown", "ShelfBrown", "ShelfBlue", "ShelfPurple", "ShelfCold", "ShelfCold");
                    Storage(list, 82f, -78f, "ShelfBrown", "ShelfBlue", "ShelfPurple", "ShelfGreen", "ShelfWarm", "ShelfWarm");
                    break;
            }
            return list;
        }

        /// <summary>보관 구역: 3열, 북쪽 줄부터 줄마다 한 가지. 퍼즐 하나에 두 줄.</summary>
        static void Storage(List<Spot> list, float x, float z, params string[] rows)
        {
            for (var row = 0; row < rows.Length; row++)
                for (var column = -1; column <= 1; column++)
                    list.Add(new Spot(rows[row], x + column * Piece, z + ((rows.Length - 1) * 0.5f - row) * 4f));
        }

        // ── 놓기 ──────────────────────────────────────────────

        /// <summary>
        /// 그 단계 배치로 맞춘다: 방을 구석으로 → 있던 것은 표의 자리로 옮기고 모자란 것은 새로 → 표에 없는 것은 보관함으로. 칸을 연 뒤 부른다.
        /// </summary>
        public static void Arrange(int stage)
        {
            var grid = SiteGrid.Instance;
            foreach (var entry in grid.Entries) if (entry.instance != null) entry.instance.transform.DOKill(true); // 커지는 연출 중에 놓으면 자리가 틀어진다
            MoveRooms(grid, stage);

            var left = new List<PlacedObject>();
            foreach (var placed in PlacedObject.All) if (placed.gameObject.activeInHierarchy && !InRoom(placed.transform)) left.Add(placed);
            foreach (var spot in Spots(stage))
            {
                var i = left.FindIndex(p => p.Id == spot.Id);
                if (i < 0)
                {
                    var made = Object.Instantiate(GameManager.Instance.Database.Objects.Get(spot.Id).prefab, spot.At, Quaternion.Euler(0f, spot.Yaw, 0f));
                    ObjectPlacer.DebugMoveTo(made.transform, spot.At);
                    if (stage > 1) FacilityPop.Play(made.transform);
                    continue;
                }
                var t = left[i].transform;
                left.RemoveAt(i);
                ObjectPlacer.DebugMoveTo(t, spot.At);
                t.rotation = Quaternion.Euler(0f, spot.Yaw, 0f);
            }
            foreach (var placed in left)
            {
                GameManager.Instance.Objects?.Add(placed.Id, placed.Stage);
                Remove(placed.gameObject);
            }
            CastleDecor.Frames(stage);
            if (CannonShow.Instance != null) CannonShow.Instance.Follow();
            WallDoor.MarkDirty();
            grid.NotifyMoved(); // 벽 · 배경 · 길찾기 다시
        }

        static bool InRoom(Transform t) => t.GetComponentInParent<SiteModule>() is { } module && module.Kind != SiteModule.ModuleKind.Empty;

        static void MoveRooms(SiteGrid grid, int stage)
        {
            for (var room = 0; room < stage; room++)
            {
                if (!grid.IsUnlocked(Rooms[room])) grid.Unlock(Rooms[room]);
                SiteModule module = null;
                foreach (var entry in grid.Entries) if (entry.id == Rooms[room]) module = entry.instance;
                module.transform.DOKill(true);
                var to = RoomCell(stage, room);
                var other = grid.ModuleAt(to);
                var from = grid.WorldToCell(module.transform.position);
                var swap = new Dictionary<SiteModule, (Vector2Int, int)> { [module] = (to, RoomYaw) };
                if (other != null && other != module) swap[other] = (from, SiteGrid.YawOf(other));
                grid.ApplyArrangement(swap);
                module.transform.DOKill(true);
                if (room > 0) continue;
                // 방이 늘면 그 방으로 책상이 옮겨 간다 — 사장실 것은 치운다
                foreach (var placed in module.GetComponentsInChildren<PlacedObject>())
                    if (stage >= 2 && placed.Id == "OfficeComputer" || stage >= 3 && placed.Id == "HrDesk") Remove(placed.gameObject);
            }
        }

        static void Remove(GameObject go)
        {
            go.SetActive(false); // Destroy는 프레임 끝 — 바로 목록에서 빠지게
            Object.Destroy(go);
        }

        /// <summary>기차를 열 때 고리 · 역을 놓는다.</summary>
        public static bool LayRail()
        {
            foreach (var spot in Stations)
            {
                var go = Object.Instantiate(GameManager.Instance.Database.Objects.Get(spot.Id).prefab, spot.At, Quaternion.Euler(0f, spot.Yaw, 0f));
                ObjectPlacer.DebugMoveTo(go.transform, spot.At);
            }
            var laid = RailTrack.Instance.Set(Rail, out var why);
            if (!laid) Debug.LogError($"[성 단계] 레일을 못 깔음: {why}");
            return laid;
        }
    }
}
