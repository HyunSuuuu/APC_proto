using System.Collections.Generic;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 바닥 타일 메시에서 위를 보는 삼각형만 남긴 사본 (최적화 3차 V1, 2026-12-12) — 줌아웃 바닥용.
    /// 타일이 두께 있는 상자라 이어 깔면 옆면 · 밑면은 안 보이는데 정점의 약 80%다 (`Floor_store` 20 중 윗면 4, `floor_road1` 82 중 4).
    /// 윗면은 칸을 빈틈 없이 덮어(모서리 경사 없음) 틈이 안 생긴다. 높이가 다른 윗면(연석 등)도 남긴다. UV · 정점 색은 그대로, 노멀은 위.
    /// 쓰는 곳: SiteBackground(배경 묶음, 차선 타일) · ModuleFloor(사이트 모듈) · RoomFloor(방 바닥).
    /// </summary>
    public static class FloorTops
    {
        static readonly Dictionary<(Mesh, int), Mesh> Cache = new(); // (원본, 위 축) → 사본 (없으면 null)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Cache.Clear(); // Play를 나가면 런타임 메시가 지워진다 (도메인 리로드를 끈 Play)

        /// <summary>up = 메시 좌표의 위 방향. 못 읽거나 위를 보는 삼각형이 없으면 null. 사본은 메시마다 한 번 만들어 같이 쓴다 (지우지 말 것).</summary>
        public static Mesh Of(Mesh mesh, Vector3 up)
        {
            if (mesh == null || !mesh.isReadable) return null;
            var axis = Mathf.Abs(up.x) > 0.99f ? 0 : Mathf.Abs(up.y) > 0.99f ? 1 : Mathf.Abs(up.z) > 0.99f ? 2 : -1;
            if (axis < 0) return null; // 기운 타일
            var sign = up[axis] > 0f ? 1f : -1f;
            var key = (mesh, axis * 2 + (sign > 0f ? 1 : 0));
            if (Cache.TryGetValue(key, out var cached)) return cached;

            var vertices = mesh.vertices;
            var uvs = mesh.uv;
            var colors = mesh.colors32;
            var triangles = mesh.triangles;
            var map = new Dictionary<int, int>();
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var color = new List<Color32>();
            var tri = new List<int>();
            for (var t = 0; t < triangles.Length; t += 3)
            {
                var a = vertices[triangles[t]];
                var normal = Vector3.Cross(vertices[triangles[t + 1]] - a, vertices[triangles[t + 2]] - a);
                if (normal.sqrMagnitude < 1e-12f || normal.normalized[axis] * sign < 0.99f) continue; // 옆면 · 밑면 · 경사
                for (var k = 0; k < 3; k++)
                {
                    var i = triangles[t + k];
                    if (!map.TryGetValue(i, out var j))
                    {
                        map[i] = j = v.Count;
                        v.Add(vertices[i]);
                        if (uvs.Length == vertices.Length) uv.Add(uvs[i]);
                        if (colors.Length == vertices.Length) color.Add(colors[i]);
                    }
                    tri.Add(j);
                }
            }
            Mesh top = null;
            if (tri.Count > 0)
            {
                var n = Vector3.zero;
                n[axis] = sign;
                var normals = new Vector3[v.Count];
                for (var i = 0; i < normals.Length; i++) normals[i] = n;
                top = new Mesh { name = mesh.name + "_Top" };
                top.SetVertices(v);
                top.SetNormals(normals);
                if (uv.Count == v.Count) top.SetUVs(0, uv);
                if (color.Count == v.Count) top.SetColors(color);
                top.SetTriangles(tri, 0);
                top.RecalculateBounds(); // 읽기 가능으로 둔다 — SiteBackground가 정점을 읽어 묶음을 만든다
            }
            Cache[key] = top;
            return top;
        }
    }
}
