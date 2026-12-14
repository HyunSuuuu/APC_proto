using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 털 층 메시 (M50-10, 2026-12-14): 고른 모델(fbx)에서 정점 색 G를 칠한 면만 골라 층 수만큼 겹친 메시 하나를 모델 옆에 `{이름}_Fur.asset`으로 만든다 (재질 = `APC/MatCapToon` + Fur Shells 켬, `M_SofaFur`).
    /// 모델을 다시 가져오면 다시 만든다. 같은 에셋을 덮어써 프리팹 연결은 그대로.
    /// </summary>
    static class FurShellBuilder
    {
        const int Shells = 8; // 층 수 `임시` — 털 5cm면 16겹과 구분이 안 된다 (2026-12-15). 털을 10cm 넘게 늘리면 층이 보이니 16으로

        [MenuItem("APC/Art/Build Fur Shells (고른 모델)", true)]
        static bool CanBuild() => Selection.activeObject is GameObject go && AssetDatabase.Contains(go) && go.GetComponentInChildren<MeshFilter>() != null;

        [MenuItem("APC/Art/Build Fur Shells (고른 모델)")]
        static void BuildSelected() => Selection.activeObject = Build(AssetDatabase.GetAssetPath(Selection.activeObject));

        public static Mesh Build(string modelPath)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath).GetComponentInChildren<MeshFilter>().sharedMesh;
            var positions = source.vertices;
            var normals = source.normals;
            var colors = source.colors32;
            var uvs = source.uv;
            var triangles = source.triangles;
            var smooth = new List<Vector3>();
            source.GetUVs(3, smooth); // FlatMaterialImport가 구운 것
            if (colors.Length == 0 || smooth.Count == 0)
            {
                Debug.LogError($"[FurShellBuilder] {modelPath}: 정점 색이나 uv3(부드러운 노멀)가 없습니다 — Prop_1 · Prop_2 폴더에 두고 G 채널에 털 자리를 칠하세요.");
                return null;
            }

            // 털 면만 (세 꼭짓점 G 중 하나라도 칠함). 팔레트 UV는 한 점이라 무늬 UV를 따로: 면이 보는 축으로 눌러 m 단위.
            var map = new Dictionary<(int vertex, int axis), int>();
            var picked = new List<(int vertex, int axis)>();
            var layer = new List<int>();
            for (var t = 0; t < triangles.Length; t += 3)
            {
                if (colors[triangles[t]].g + colors[triangles[t + 1]].g + colors[triangles[t + 2]].g == 0) continue;
                var n = normals[triangles[t]] + normals[triangles[t + 1]] + normals[triangles[t + 2]];
                n = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                var axis = n.x >= n.y && n.x >= n.z ? 0 : n.y >= n.z ? 1 : 2;
                for (var k = 0; k < 3; k++)
                {
                    var key = (triangles[t + k], axis);
                    if (!map.TryGetValue(key, out var index))
                    {
                        map.Add(key, index = picked.Count);
                        picked.Add(key);
                    }
                    layer.Add(index);
                }
            }

            var outPositions = new List<Vector3>();
            var outNormals = new List<Vector3>();
            var outSmooth = new List<Vector3>();
            var outUv = new List<Vector2>();
            var outFurUv = new List<Vector2>();
            var outColors = new List<Color32>();
            var outTriangles = new List<int>();
            for (var s = Shells - 1; s >= 0; s--) // 바깥 층부터 — 앞에 그린 털이 안쪽 층을 가려 덜 칠한다
            {
                var offset = outPositions.Count;
                foreach (var (vertex, axis) in picked)
                {
                    var p = positions[vertex];
                    outPositions.Add(p);
                    outNormals.Add(normals[vertex]);
                    outSmooth.Add(smooth[vertex]);
                    outUv.Add(uvs[vertex]);
                    outFurUv.Add(axis == 0 ? new Vector2(p.y, p.z) : axis == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
                    outColors.Add(new Color32(0, colors[vertex].g, 0, (byte)(255 * s / (Shells - 1))));
                }
                foreach (var index in layer) outTriangles.Add(index + offset);
            }

            var path = $"{System.IO.Path.GetDirectoryName(modelPath)}/{System.IO.Path.GetFileNameWithoutExtension(modelPath)}_Fur.asset".Replace('\\', '/');
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            mesh.Clear();
            mesh.SetVertices(outPositions);
            mesh.SetNormals(outNormals);
            mesh.SetUVs(0, outUv);
            mesh.SetUVs(1, outFurUv);
            mesh.SetUVs(3, outSmooth);
            mesh.SetColors(outColors);
            mesh.SetTriangles(outTriangles, 0);
            var bounds = mesh.bounds;
            bounds.Expand(0.3f); // 셰이더가 털 길이만큼 밀어낸다
            mesh.bounds = bounds;
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
            Debug.Log($"[FurShellBuilder] {path}: 털 면 {layer.Count / 3}개 × {Shells}층 = 정점 {outPositions.Count} · 삼각형 {outTriangles.Count / 3}");
            return mesh;
        }
    }
}
