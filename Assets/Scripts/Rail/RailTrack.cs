using System;
using System.Collections.Generic;
using APC.Site;
using UnityEngine;

namespace APC.Rail
{
    /// <summary>
    /// 깔린 레일 하나 (Full_설계 3.1): 고리를 따라 직선(1m) · 곡선(반지름 3m) 조각을 놓고 재질마다 메시 하나로 합친다. 길은 막지 않는다(충돌체 없음).
    /// 다른 오브젝트는 레일 위에 못 놓고(`ObjectPlacer.CanPlaceAt`), 오브젝트 · 사무실 위로는 레일을 못 깐다(`ObjectPlacer.RailBlock`).
    /// </summary>
    public sealed class RailTrack : MonoBehaviour
    {
        public static RailTrack Instance { get; private set; }

        readonly List<Mesh> made = new();
        List<Vector3> samples = new(); // 0.25m마다 — 배치 판정용
        GameObject view;

        /// <summary>깔린 고리. 아직 없으면 null.</summary>
        public RailLoop Loop { get; private set; }

        /// <summary>레일이 바뀌기 직전 (기차가 실린 상자를 역으로 돌려놓는다).</summary>
        public event Action Changing;
        public event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var mesh in made) Destroy(mesh);
        }

        /// <summary>레일을 새로 깐다. 못 깔면 false + why, 지금 레일은 그대로.</summary>
        public bool Set(IReadOnlyList<Vector2Int> corners, out string why)
        {
            if (!RailLoop.TryBuild(corners, out var loop, out why)) return false;
            why = UI.ObjectPlacer.RailBlock(loop);
            if (why == null && RailStation.NoneBeside(loop)) why = "역이 하나는 레일 옆에 있어야 해요";
            if (why != null) return false;
            Changing?.Invoke();
            Loop = loop;
            samples = Points(loop);
            BuildView();
            Changed?.Invoke();
            return true;
        }

        /// <summary>고리를 0.25m마다 찍은 점.</summary>
        internal static List<Vector3> Points(RailLoop loop)
        {
            var points = new List<Vector3>();
            for (var s = 0f; s < loop.Length; s += 0.25f)
            {
                loop.Sample(s, out var p, out _);
                points.Add(p);
            }
            return points;
        }

        /// <summary>그 자리(x = 월드 x, y = 월드 z)에서 reach(m) 안에 레일이 지나는가. 0 = 레일 위.</summary>
        public bool Covers(Rect body, float reach = 0f) => Covers(samples, body, reach);

        internal static bool Covers(List<Vector3> points, Rect body, float reach)
        {
            var r = RailLoop.HalfWidth + reach + (reach > 0f ? 0.01f : -0.01f); // 딱 맞닿는 것은 겹침이 아니고, 딱 reach는 안
            foreach (var p in points)
            {
                var dx = Mathf.Max(body.xMin - p.x, p.x - body.xMax, 0f);
                var dz = Mathf.Max(body.yMin - p.z, p.z - body.yMax, 0f);
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        void BuildView()
        {
            if (view != null) Destroy(view);
            foreach (var mesh in made) Destroy(mesh);
            made.Clear();
            view = new GameObject("RailView");
            view.transform.SetParent(transform, false);
            var config = FullMap.Instance.Config;
            foreach (var piece in Loop.Pieces)
            {
                var rotation = Quaternion.LookRotation(piece.Direction);
                if (piece.Turn != 0) // 곡선 모델은 오른쪽으로 돈다 — 왼쪽은 끝에서 거꾸로 놓는다
                {
                    Loop.Sample(piece.At + piece.Length - 0.0001f, out var end, out var endRotation);
                    if (piece.Turn > 0) Instantiate(config.RailCurve, piece.Start, rotation, view.transform);
                    else Instantiate(config.RailCurve, end, endRotation * Quaternion.Euler(0f, 180f, 0f), view.transform);
                    continue;
                }
                for (var i = 0; i < Mathf.RoundToInt(piece.Length); i++) Instantiate(config.RailStraight, piece.Start + piece.Direction * i, rotation, view.transform);
            }
            ModuleFloor.Combine(view.transform, "Rail", null, made);
        }
    }
}
