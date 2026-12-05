using System.Collections.Generic;
using APC.Core;
using APC.Site;
using APC.Staff;
using DG.Tweening;
using R3;
using UnityEngine;

namespace APC.UI
{
    /// <summary>
    /// 벽에 박힌 오브젝트 밀어내기 (2026-12-03 사용자): 오브젝트 모델이 벽(부지 바깥 벽 · 사무실 방 벽)과 겹치면
    /// 벽 안쪽의 가장 바깥 1m 격자로 옮긴다 — 몸체 바깥 끝 = 벽 안쪽 면을 넘는 첫 격자선, 다른 축은 지금 격자 그대로.
    /// 모듈 이동 · 회전 · 해금(세이브 불러오기 끝의 NotifyMoved 포함)과 배치 화면을 나간 뒤, 팝 연출이 끝나면 한 번.
    /// 배치 판정(CanPlaceAt)은 벽을 안 보고, 사무실 방 벽은 변이 바깥을 보는지에 따라 켜지고 꺼져 회전하면 겹칠 수 있다.
    /// </summary>
    public sealed partial class ObjectPlacer
    {
        const int MaxWallPushSteps = 3; // 한 오브젝트를 여러 벽에서 연달아 밀 때 (모서리)
        const float WallOverlapEpsilon = 0.02f;

        Tween wallPush;

        void Start()
        {
            var grid = SiteGrid.Instance;
            if (grid == null) return;
            grid.OnMoved.Subscribe(_ => ScheduleWallPush()).AddTo(this);
            grid.OnUnlocked.Subscribe(_ => ScheduleWallPush()).AddTo(this);
        }

        /// <summary>팝 연출(크기 0 → 1)이 끝난 뒤 한 번 벽 겹침을 본다 — 연출 중엔 렌더러 범위가 작아 판정이 틀린다.</summary>
        void ScheduleWallPush()
        {
            wallPush?.Kill();
            var delay = GameManager.Instance.Database.Logistics.FacilityPopDuration + 0.1f;
            wallPush = DOVirtual.DelayedCall(delay, PushOutOfWalls, true).SetLink(gameObject); // 배치 화면(timeScale 0)에서도
        }

        void PushOutOfWalls()
        {
            wallPush = null;
            if (IsActive) return; // 배치 화면 중엔 손대지 않는다 — 나갈 때(End) 다시 부른다
            var walls = WallBounds();
            if (walls.Count == 0) return;

            var points = new List<Vector3>();
            foreach (var placed in new List<PlacedObject>(PlacedObject.All))
            {
                if (placed == null || !placed.gameObject.activeInHierarchy) continue;
                var before = placed.transform.position;
                if (!PushOut(placed, walls)) continue;
                points.Add(before);
                points.Add(placed.transform.position);
                Visuals.PaletteShade.Refresh(placed);
                Debug.Log($"[ObjectPlacer] 벽에 박힌 {placed.Id}를 안쪽으로 옮김: {before} → {placed.transform.position}");
            }
            if (points.Count == 0) return;
            StaffNav.NotifyObstacleChanged(points, 3f);
            foreach (var worker in StaffWorker.All) worker.Replan();
            Reshadow();
        }

        /// <summary>벽과 겹치면 안쪽 격자로 옮긴다. 옮겼으면 true. 모듈 밖으로 나가게 되면 그 자리에서 멈춘다.</summary>
        static bool PushOut(PlacedObject placed, List<Bounds> walls)
        {
            var definition = Catalog.Get(placed.Id);
            var module = placed.GetComponentInParent<SiteModule>();
            if (definition == null || module == null) return false;
            var moduleRect = ModuleRect(module);
            var moved = false;
            for (var step = 0; step < MaxWallPushSteps; step++)
            {
                if (!TryVisualBounds(placed, out var visual) || !TryFindOverlap(visual, walls, out var wall)) break;

                // 벽 두께 쪽 축으로 모듈 가운데를 향해 민다 (기둥처럼 정사각형이면 모듈 가운데와 더 먼 축)
                var center = module.transform.position;
                var alongX = Mathf.Abs(wall.size.x - wall.size.z) > 0.01f
                    ? wall.size.x < wall.size.z
                    : Mathf.Abs(center.x - wall.center.x) >= Mathf.Abs(center.z - wall.center.z);
                var direction = alongX ? Mathf.Sign(center.x - wall.center.x) : Mathf.Sign(center.z - wall.center.z);
                // 모델이 벽 안쪽 면을 넘는 데 필요한 거리
                var needed = alongX
                    ? (direction > 0f ? wall.max.x - visual.min.x : visual.max.x - wall.min.x)
                    : (direction > 0f ? wall.max.z - visual.min.z : visual.max.z - wall.min.z);

                var position = placed.transform.position;
                var yaw = placed.transform.eulerAngles.y;
                var body = Body(definition, position, yaw);
                var size = RotatedSize(definition, yaw);
                if (alongX)
                {
                    // 몸체 바깥 끝을 그만큼 옮긴 뒤 다음 격자선으로
                    var edge = direction > 0f ? Mathf.Ceil(body.xMin + needed - 0.001f) : Mathf.Floor(body.xMax - needed + 0.001f);
                    position.x = direction > 0f ? edge + size.x * 0.5f : edge - size.x * 0.5f;
                    position.z = Snap(position, size).z;
                }
                else
                {
                    var edge = direction > 0f ? Mathf.Ceil(body.yMin + needed - 0.001f) : Mathf.Floor(body.yMax - needed + 0.001f);
                    position.z = direction > 0f ? edge + size.y * 0.5f : edge - size.y * 0.5f;
                    position.x = Snap(position, size).x;
                }

                var next = Body(definition, position, yaw);
                if (next.xMin < moduleRect.xMin - 0.01f || next.xMax > moduleRect.xMax + 0.01f || next.yMin < moduleRect.yMin - 0.01f || next.yMax > moduleRect.yMax + 0.01f) break;
                if ((position - placed.transform.position).sqrMagnitude < 0.0001f) break;
                placed.transform.position = position;
                moved = true;
            }
            return moved;
        }

        /// <summary>모델(렌더러) 범위. 바닥에 붙은 납작한 표시(작업 자리 등)는 뺀다.</summary>
        static bool TryVisualBounds(PlacedObject placed, out Bounds bounds)
        {
            bounds = default;
            var has = false;
            foreach (var r in placed.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.bounds.size.y < 0.05f) continue;
                if (!has) { bounds = r.bounds; has = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return has;
        }

        static bool TryFindOverlap(Bounds visual, List<Bounds> walls, out Bounds hit)
        {
            var best = 0f;
            hit = default;
            foreach (var wall in walls)
            {
                var x = Mathf.Min(visual.max.x, wall.max.x) - Mathf.Max(visual.min.x, wall.min.x);
                var z = Mathf.Min(visual.max.z, wall.max.z) - Mathf.Max(visual.min.z, wall.min.z);
                if (x <= WallOverlapEpsilon || z <= WallOverlapEpsilon) continue;
                var area = x * z;
                if (area <= best) continue;
                best = area;
                hit = wall;
            }
            return best > 0f;
        }

        /// <summary>지금 서 있는 벽: 부지 바깥 벽(SiteWalls.Root) + 열린 모듈의 사무실 방 벽(`Walls`, 켜진 것만).</summary>
        static List<Bounds> WallBounds()
        {
            var result = new List<Bounds>();
            var siteWalls = FindFirstObjectByType<SiteWalls>();
            if (siteWalls != null) result.AddRange(siteWalls.PieceBounds); // 조각은 합쳐져 없을 수 있어 세울 때 잰 상자로 (D1)
            var grid = SiteGrid.Instance;
            if (grid == null) return result;
            foreach (var entry in grid.Entries)
            {
                if (entry.instance == null || !entry.instance.gameObject.activeInHierarchy) continue;
                var room = entry.instance.transform.Find("Walls");
                if (room != null) AddWalls(room, result);
            }
            return result;
        }

        static void AddWalls(Transform root, List<Bounds> result)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is not MeshRenderer) continue; // 방 이름표(글자) 등은 뺌
                var b = r.bounds;
                if (b.size.y < 0.5f) continue; // 바닥 표시
                result.Add(b);
            }
        }
    }
}
