using System.Collections.Generic;
using APC.Core;
using APC.Interaction;
using APC.Logistics;
using APC.Site;
using APC.Staff;
using UnityEngine;

namespace APC.UI
{
    /// <summary>
    /// 오브젝트 배치 화면 — [적용] · [되돌리기] · 동선 검사 (M31-5 3단계, GDD 19b 2026-11-30).
    /// [적용] = 필수 오브젝트가 모두 놓였고 동선이 안 막혔으면 반영: 뺀 것은 지우고(남은 상자 삭제), A* 격자를 다시 굽고, 알바는 다시 판단, 장 확장 발판은 저금통 앞으로.
    /// [되돌리기] = 새로 꺼낸 것은 보관함으로, 옮긴 것은 원래 자리로, 뺀 것은 다시 켜고 보관함에서 뺀다.
    /// 동선 = 0.5m 격자에서 사람이 설 수 있는 가장 큰 덩어리(열린 모듈 − 오브젝트 몸체(작업 줄 빼고) − 벨트, 사람 반지름만큼 키움)에 작업 존이 닿는가.
    /// 시작할 때 닿던 존과 오브젝트의 존이 하나라도 안 닿게 되면 막힘 (벨트 설치 BeltPlacer.ReachableTargets와 같은 방식).
    /// </summary>
    public sealed partial class ObjectPlacer
    {
        const float WalkStep = 0.5f;

        HashSet<InteractionZone> reachableBefore = new();

        bool HasChanges => edits.Count > 0;

        void Apply()
        {
            if (!HasChanges)
            {
                Hint("바뀐 것이 없어요");
                return;
            }
            foreach (var definition in Catalog.Objects)
            {
                if (!definition.required || PlacedObject.CountPlaced(definition.id) > 0) continue;
                Hint($"필수 오브젝트 {definition.displayName}이(가) 빠져 있어요");
                return;
            }
            if (RouteBlocked(out var blocked))
            {
                Hint("동선을 막을 수 없어요 — 알바가 갈 수 없는 작업 자리가 생겨요");
                if (blocked != null) rig.PanTopDown(Camera.main.WorldToScreenPoint(blocked.transform.position), new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
                return;
            }

            // A* 격자: 옮긴 오브젝트의 전 · 후 자리 둘레를 다시 굽는다
            var points = new List<Vector3>();
            foreach (var edit in edits)
            {
                points.Add(edit.position);
                if (edit.obj != null) points.Add(edit.obj.transform.position);
            }
            foreach (var edit in edits)
            {
                if (!edit.removed || edit.obj == null) continue;
                if (edit.obj.TryGetComponent<Shelf>(out var shelf)) shelf.ClearCargo(); // 남은 상자는 삭제 (GDD 19b)
                if (edit.obj.TryGetComponent<SharedStorage>(out var storage)) storage.ClearCargo();
                Destroy(edit.obj.gameObject);
            }
            edits.Clear();
            Select(null);
            StaffNav.NotifyObstacleChanged(points, 3f);
            foreach (var worker in StaffWorker.All) worker.Replan();
            if (SiteExpansion.Instance != null) SiteExpansion.Instance.MovePadToPiggy();
            reachableBefore = ReachableZones();
            Hint("적용했어요");
        }

        void Revert()
        {
            var inventory = GameManager.Instance.Objects;
            for (var i = edits.Count - 1; i >= 0; i--)
            {
                var edit = edits[i];
                if (edit.obj == null) continue;
                if (edit.isNew)
                {
                    inventory?.Add(edit.obj.Id, edit.obj.Stage);
                    Destroy(edit.obj.gameObject);
                    continue;
                }
                if (edit.removed)
                {
                    inventory?.Take(edit.obj.Id, edit.obj.Stage);
                    edit.obj.gameObject.SetActive(true);
                }
                edit.obj.transform.SetParent(edit.parent, true);
                edit.obj.transform.SetPositionAndRotation(edit.position, edit.rotation);
            }
            edits.Clear();
            Select(null);
            Hint("되돌렸어요");
        }

        /// <summary>시작할 때 닿던 존 · 오브젝트의 존 중 지금 못 가는 것이 있나. blocked = 그 존 하나.</summary>
        bool RouteBlocked(out InteractionZone blocked)
        {
            var after = ReachableZones();
            foreach (var zone in InteractionZone.Active)
            {
                if (!Counts(zone)) continue;
                var needed = reachableBefore.Contains(zone) || zone.GetComponentInParent<PlacedObject>() != null;
                if (!needed || after.Contains(zone)) continue;
                blocked = zone;
                return true;
            }
            blocked = null;
            return false;
        }

        static bool Counts(InteractionZone zone) => zone != null && zone.isActiveAndEnabled && !(zone is PurchasePad);

        /// <summary>사람이 설 수 있는 가장 큰 덩어리에 닿는 작업 존.</summary>
        HashSet<InteractionZone> ReachableZones()
        {
            var reached = new HashSet<InteractionZone>();
            var grid = SiteGrid.Instance;
            if (grid == null) return reached;
            var open = new List<Rect>();
            foreach (var entry in grid.Entries)
            {
                if (entry.instance != null && entry.instance.gameObject.activeInHierarchy) open.Add(ModuleRect(entry.instance));
            }
            if (open.Count == 0) return reached;
            var area = open[0];
            foreach (var r in open) area = Rect.MinMaxRect(Mathf.Min(area.xMin, r.xMin), Mathf.Min(area.yMin, r.yMin), Mathf.Max(area.xMax, r.xMax), Mathf.Max(area.yMax, r.yMax));

            var radius = GameManager.Instance.Database.Logistics.BeltWalkerRadius;
            var blockers = new List<Rect>();
            foreach (var placed in PlacedObject.All)
            {
                var body = BodyRect(placed);
                if (body.width > 0f && body.height > 0f) blockers.Add(Rect.MinMaxRect(body.xMin - radius, body.yMin - radius, body.xMax + radius, body.yMax + radius));
            }
            foreach (var belt in ConveyorBelt.All) ConveyorBelt.BlockRects(belt.Points, radius, blockers);

            var nx = Mathf.CeilToInt(area.width / WalkStep);
            var nz = Mathf.CeilToInt(area.height / WalkStep);
            var free = new bool[nx * nz];
            for (var z = 0; z < nz; z++)
            {
                for (var x = 0; x < nx; x++)
                {
                    var p = new Vector2(area.xMin + (x + 0.5f) * WalkStep, area.yMin + (z + 0.5f) * WalkStep);
                    var ok = false;
                    foreach (var r in open) ok |= r.Contains(p);
                    if (ok)
                    {
                        foreach (var b in blockers)
                        {
                            if (!b.Contains(p)) continue;
                            ok = false;
                            break;
                        }
                    }
                    free[z * nx + x] = ok;
                }
            }

            // 가장 큰 덩어리 (4방향)
            var labels = new int[free.Length];
            System.Array.Fill(labels, -1);
            var queue = new Queue<int>();
            int best = -1, bestSize = 0, label = 0;
            for (var i = 0; i < free.Length; i++)
            {
                if (!free[i] || labels[i] >= 0) continue;
                var size = 0;
                labels[i] = label;
                queue.Enqueue(i);
                while (queue.Count > 0)
                {
                    var c = queue.Dequeue();
                    size++;
                    var cx = c % nx;
                    var cz = c / nx;
                    void Visit(int n)
                    {
                        if (!free[n] || labels[n] >= 0) return;
                        labels[n] = label;
                        queue.Enqueue(n);
                    }
                    if (cx > 0) Visit(c - 1);
                    if (cx < nx - 1) Visit(c + 1);
                    if (cz > 0) Visit(c - nx);
                    if (cz < nz - 1) Visit(c + nx);
                }
                if (size > bestSize)
                {
                    bestSize = size;
                    best = label;
                }
                label++;
            }

            foreach (var zone in InteractionZone.Active)
            {
                if (!Counts(zone)) continue;
                var rect = zone.WorldRect;
                var x0 = Mathf.Max(0, Mathf.FloorToInt((rect.xMin - area.xMin) / WalkStep));
                var x1 = Mathf.Min(nx - 1, Mathf.FloorToInt((rect.xMax - area.xMin) / WalkStep));
                var z0 = Mathf.Max(0, Mathf.FloorToInt((rect.yMin - area.yMin) / WalkStep));
                var z1 = Mathf.Min(nz - 1, Mathf.FloorToInt((rect.yMax - area.yMin) / WalkStep));
                var touches = false;
                for (var z = z0; z <= z1 && !touches; z++)
                {
                    for (var x = x0; x <= x1 && !touches; x++) touches = labels[z * nx + x] == best;
                }
                if (touches) reached.Add(zone);
            }
            return reached;
        }

        /// <summary>오브젝트 몸체 (차지 칸에서 앞 작업 줄을 뺀 것, 월드 사각형).</summary>
        static Rect BodyRect(PlacedObject placed)
        {
            var definition = Catalog.Get(placed.Id);
            if (definition == null) return default;
            var hx = definition.size.x * 0.5f;
            var hz = definition.size.y * 0.5f;
            var front = -hz + definition.workRows; // 로컬 −z가 앞
            if (front >= hz) return default;
            var t = placed.transform;
            var a = t.position + t.rotation * new Vector3(-hx, 0f, front);
            var b = t.position + t.rotation * new Vector3(hx, 0f, hz);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));
        }
    }
}
