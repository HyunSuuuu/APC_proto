using System.Collections.Generic;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 성 맵의 모습만 있는 것 (2026-12-23, 최종 형태 그림): 구역 테두리 띠.
    /// </summary>
    public static class CastleDecor
    {
        static GameObject frames;
        static Mesh frameMesh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => (frames, frameMesh) = (null, null);

        // ── 구역 테두리: 건물 · 보관 묶음마다 바닥에 색 띠 하나 (메시 하나 · 재질 하나) ──

        /// <summary>구역 (가운데 x · z, 크기, 성 팔레트 색 번호).</summary>
        static IEnumerable<(Rect rect, int color)> Zones(int stage)
        {
            Rect? shelves = null;
            foreach (var spot in CastleStages.Spots(stage))
            {
                if (spot.Id.StartsWith("Shelf")) // 붙어 있는 적재함은 한 구역
                {
                    var one = new Rect(spot.X - 4f, spot.Z - 2f, 8f, 4f);
                    if (shelves is { } s && Mathf.Abs(s.center.x - spot.X) <= s.width && spot.Z > s.yMin - 6f) shelves = Rect.MinMaxRect(Mathf.Min(s.xMin, one.xMin), Mathf.Min(s.yMin, one.yMin), Mathf.Max(s.xMax, one.xMax), Mathf.Max(s.yMax, one.yMax));
                    else
                    {
                        if (shelves is { } done) yield return (done, 8);
                        shelves = one;
                    }
                    continue;
                }
                var color = spot.Id switch
                {
                    CastleStages.Sorter => 6, CastleStages.Cold => 4, CastleStages.Warm => 11, CastleStages.Rest => 13, CastleStages.Training => 7, CastleStages.Workshop => 3, _ => -1,
                };
                if (color >= 0) yield return (new Rect(spot.X - 6f, spot.Z - 6f, 12f, 12f), color);
            }
            if (shelves is { } last) yield return (last, 8);
        }

        public static void Frames(int stage)
        {
            if (frames != null) Object.Destroy(frames);
            if (frameMesh != null) Object.Destroy(frameMesh);
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            void Strip(float x0, float z0, float x1, float z1, int color)
            {
                var i = v.Count;
                v.Add(new Vector3(x0, 0f, z0)); v.Add(new Vector3(x0, 0f, z1)); v.Add(new Vector3(x1, 0f, z1)); v.Add(new Vector3(x1, 0f, z0));
                for (var k = 0; k < 4; k++) uv.Add(new Vector2((color % 4 + 0.5f) / 4f, (color / 4 + 0.5f) / 4f));
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            foreach (var (r, color) in Zones(stage))
            {
                const float w = 0.25f, corner = 2f; // 변은 가는 띠, 모서리는 굵게
                Strip(r.xMin, r.yMin, r.xMax, r.yMin + w, color);
                Strip(r.xMin, r.yMax - w, r.xMax, r.yMax, color);
                Strip(r.xMin, r.yMin, r.xMin + w, r.yMax, color);
                Strip(r.xMax - w, r.yMin, r.xMax, r.yMax, color);
                foreach (var x in new[] { r.xMin, r.xMax - corner })
                {
                    Strip(x, r.yMin, x + corner, r.yMin + w * 2f, color);
                    Strip(x, r.yMax - w * 2f, x + corner, r.yMax, color);
                }
                foreach (var z in new[] { r.yMin, r.yMax - corner })
                {
                    Strip(r.xMin, z, r.xMin + w * 2f, z + corner, color);
                    Strip(r.xMax - w * 2f, z, r.xMax, z + corner, color);
                }
            }
            frameMesh = new Mesh { name = "ZoneFrames" };
            frameMesh.SetVertices(v);
            frameMesh.SetUVs(0, uv);
            var up = new Vector3[v.Count];
            System.Array.Fill(up, Vector3.up);
            frameMesh.SetNormals(up);
            frameMesh.SetTriangles(t, 0);
            frames = new GameObject("ZoneFrames", typeof(MeshFilter), typeof(MeshRenderer));
            frames.transform.SetParent(SiteGrid.Instance.transform, false);
            frames.transform.position = new Vector3(0f, 0.015f, 0f);
            frames.GetComponent<MeshFilter>().sharedMesh = frameMesh;
            frames.GetComponent<MeshRenderer>().sharedMaterial = FullMap.Instance.Config.PaletteMaterial;
        }
    }
}
