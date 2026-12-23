using APC.Data;
using APC.Logistics;
using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>전체 맵(NewGame) 계산 자가 점검: 칸이 열리는 단계 · 상하차 상한. 성공은 `통과`, 실패는 줄마다 에러.</summary>
    static class FullMapSelfTest
    {
        static int failed;

        [MenuItem("APC/Test/전체 맵 자가 점검")]
        static void Run()
        {
            failed = 0;
            var config = ScriptableObject.CreateInstance<FullMapConfig>(); // 기본값 = 설계 값
            Check(FullMapConfig.StageOfCell(3, 3) == 1 && FullMapConfig.StageOfCell(8, 8) == 1, "6 × 6 = 1단계");
            Check(FullMapConfig.StageOfCell(2, 5) == 2 && FullMapConfig.StageOfCell(9, 9) == 2, "8 × 8 = 2단계");
            Check(FullMapConfig.StageOfCell(1, 1) == 3 && FullMapConfig.StageOfCell(10, 6) == 3, "10 × 10 = 3단계");
            Check(config.DockCap(WallMount.North, 1) == 2 && config.DockCap(WallMount.North, 3) == 6, "하차 2 → 6");
            Check(config.DockCap(WallMount.South, 1) == 4 && config.DockCap(WallMount.South, 2) == 6 && config.DockCap(WallMount.South, 3) == 8, "상차 4 → 6 → 8");
            Check(config.StaffCap(StaffRole.Unload, false, false) == 10, "하차 알바 10");
            Check(config.StaffCap(StaffRole.Sort, false, false) == 10 && config.StaffCap(StaffRole.Pick, false, false) == 10, "보관 · 상차 알바 10");
            Check(config.StaffCap(StaffRole.Scan, true, true) == 0, "분류 알바 0");
            Check(config.StaffCap(StaffRole.Sort, true, true) == 30 && config.StaffCap(StaffRole.Pick, true, true) == 30, "메인 10 + 냉동 10 + 온실 10");
            Check(config.BranchFor(0.1f, true, true) == CargoBranch.Cold && config.BranchFor(0.3f, true, true) == CargoBranch.Green && config.BranchFor(0.5f, true, true) == CargoBranch.Main, "냉동 20% · 온실 20%");
            Check(config.BranchFor(0.1f, false, false) == CargoBranch.Main && config.BranchFor(0.3f, true, false) == CargoBranch.Main && config.BranchFor(0.1f, false, true) == CargoBranch.Main, "안 열린 창고 상자는 안 나옴");
            Check(config.StaffBranch(StaffRole.Sort, 9) == CargoBranch.Main && config.StaffBranch(StaffRole.Sort, 10) == CargoBranch.Cold && config.StaffBranch(StaffRole.Pick, 20) == CargoBranch.Green, "메인 → 냉동 → 온실 차례로 채움");
            Check(config.StaffBranch(StaffRole.Unload, 15) == CargoBranch.Main, "하차는 늘 메인");
            Check(Orders.Order.Bonus(10, 0.5f) == 5 && Orders.Order.Bonus(10, 0f) == 0, "창고 상자 값 1.5배");
            for (var i = 1; i < config.SorterSteps.Length; i++) Check(config.SorterSteps[i] >= config.SorterSteps[i - 1] * 1.6f, $"분류기 부품 {i}개: 눈에 띄게(1.6배 이상) 빨라짐");
            var zone = new Rect(60f, -66f, 12f, 12f);
            Check(FullMapConfig.StraddlesZone(new Rect(66f, -60f, 12f, 12f), zone), "구역에 걸친 랜드마크는 사무실을 막음");
            Check(!FullMapConfig.StraddlesZone(new Rect(62f, -64f, 2f, 2f), zone), "구역 안 오브젝트는 함께 옮겨짐");
            Check(!FullMapConfig.StraddlesZone(new Rect(72f, -60f, 4f, 4f), zone), "맞닿기만 한 것은 안 막음");
            Object.DestroyImmediate(config);
            CheckFan();
            CheckCastle();
            if (failed == 0) Debug.Log("[전체 맵] 자가 점검 통과");
        }

        /// <summary>부채꼴 구역 (`FanSectors`): 구역마다 건물과 고른 자리가 제 구역 · 부지 안에 있다.</summary>
        static void CheckFan()
        {
            var at = new[] { new Vector3(48f, 0f, -48f), new Vector3(72f, 0f, -48f), new Vector3(72f, 0f, -39f), new Vector3(72f, 0f, -60f), new Vector3(48f, 0f, -60f), new Vector3(60f, 0f, -57f), new Vector3(48f, 0f, -39f) };
            var fan = new Site.FanSectors(new Vector3(60f, 0f, -48f), at);
            var sum = 0f;
            for (var i = 0; i < at.Length; i++)
            {
                sum += fan.Angle(i, 1f) - fan.Angle(i, 0f);
                Check(fan.ZoneAt(at[i]) == i, $"구역 {i}의 건물이 제 부채꼴 안");
                for (var u = 0f; u <= 1f; u += 0.25f)
                    for (var v = 0f; v <= 1f; v += 0.5f)
                    {
                        var spot = fan.Spot(i, u, v, 8.5f, 3f);
                        Check(fan.ZoneAt(spot) == i && Site.FanSectors.Site.Contains(new Vector2(spot.x, spot.z)), $"구역 {i}의 자리 {spot}가 제 부채꼴 · 부지 안");
                    }
            }
            Check(Mathf.Abs(sum - Mathf.PI * 2f) < 0.001f, "부채꼴을 모두 더하면 한 바퀴");
        }

        /// <summary>성 단계 배치표(`CastleStages`): 카탈로그에 있고, 땅 안이고, 서로 · 사장실 · 레일과 안 겹친다.</summary>
        static void CheckCastle()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalog>("Assets/Data/Castle/ObjectCatalog_Castle.asset");
            for (var stage = 1; stage <= Site.CastleStages.Count; stage++)
            {
                var cells = Site.CastleStages.Cells(stage);
                var land = Rect.MinMaxRect(cells.xMin * 12f - 6f, -(cells.yMax - 2) * 12f - 6f, (cells.xMax - 1) * 12f + 6f, -(cells.yMin - 1) * 12f + 6f);
                var taken = new System.Collections.Generic.List<(string name, Rect rect)>();
                for (var room = 0; room < stage; room++)
                {
                    var cell = Site.CastleStages.RoomCell(stage, room);
                    taken.Add((Site.CastleStages.Rooms[room], new Rect(cell.x * 12f - 6f, -(cell.y - 1) * 12f - 6f, 12f, 12f)));
                }
                var spots = Site.CastleStages.Spots(stage);
                var castle = spots.Find(s => s.Id == Site.CastleStages.Castle).At;
                taken.Add(("대포", new Rect(castle.x - 4.2f - 1.5f, castle.z + 4.2f - 1.5f, 3f, 3f))); // `CannonShow.cannonOffset` 기본값. 성과는 여유 자리(14m) 안에서 일부러 붙인다 — 성 몸통은 지름 6.2m까지
                var outside = Site.CannonShow.OutsideOf(land, castle + new Vector3(-4.2f, 0f, 4.2f));
                Check(!land.Contains(new Vector2(outside.x, outside.z)), $"{stage}단계 퇴근이 담장 밖에 떨어짐");
                if (stage == Site.CastleStages.Count)
                {
                    spots.AddRange(Site.CastleStages.Stations);
                    var rail = Site.CastleStages.Rail;
                    for (var i = 0; i < rail.Length; i++)
                    {
                        Vector2 from = rail[i], to = rail[(i + 1) % rail.Length];
                        taken.Add(($"레일 {i}", Rect.MinMaxRect(Mathf.Min(from.x, to.x) - 0.5f, Mathf.Min(from.y, to.y) - 0.5f, Mathf.Max(from.x, to.x) + 0.5f, Mathf.Max(from.y, to.y) + 0.5f)));
                    }
                }
                foreach (var spot in spots)
                {
                    var def = catalog.Get(spot.Id);
                    Check(def != null, $"{stage}단계 {spot.Id}가 카탈로그에 있음");
                    if (def == null) continue;
                    var size = new Vector2(def.size.x, def.size.y) * ObjectDefinition.Cell;
                    if (Mathf.Abs(Mathf.Sin(spot.Yaw * Mathf.Deg2Rad)) > 0.5f) size = new Vector2(size.y, size.x);
                    var rect = new Rect(new Vector2(spot.X, spot.Z) - size * 0.5f, size);
                    var inner = new Rect(rect.min + Vector2.one * 0.05f, rect.size - Vector2.one * 0.1f); // 맞닿는 것은 괜찮다
                    Check(land.Contains(inner.min) && land.Contains(inner.max), $"{stage}단계 {spot.Id} ({spot.X}, {spot.Z})가 땅 안");
                    foreach (var other in taken)
                        Check(!other.rect.Overlaps(inner) || other.name == "대포" && spot.Id == Site.CastleStages.Castle || other.name.StartsWith("레일") && System.Array.IndexOf(Site.CastleStages.Stations, spot) >= 0, $"{stage}단계 {spot.Id} ({spot.X}, {spot.Z})와 {other.name}이 안 겹침");
                    taken.Add(($"{spot.Id} ({spot.X}, {spot.Z})", rect));
                }
            }
        }

        static void Check(bool ok, string what)
        {
            if (ok) return;
            failed++;
            Debug.LogError($"[전체 맵] 자가 점검 실패 — {what}");
        }
    }
}
