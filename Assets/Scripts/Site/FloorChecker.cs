using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 사무실 밖 모듈 바닥 타일에 칸 구분 선을 긋는다. 타일 면은 모두 `Floor_store` 하나 — 체크무늬(`Floor_store2`)는 뺌 (2026-12-21 사용자).
    /// 방(FloorArt 꺼짐)과 `Floor_store`가 아닌 타일(연석 · 반칸)은 그대로. ModuleFloor.Awake가 타일을 합치기 직전에 만든다 — 실행 중에만 보인다.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // 씬에 있는 모듈 Awake보다 먼저 훅을 건다
    public sealed class FloorChecker : MonoBehaviour
    {
        [SerializeField, Tooltip("선을 그을 타일 메시 (P4 Floor_store)")] Mesh store;
        [SerializeField, Tooltip("선 색의 바탕 재질 (M_P4_Bright)")] Material store2Material;
        [SerializeField, Tooltip("넣으면 타일을 이 재질로 바꾸고 선은 안 긋는다 (전체 맵 스펀지 바닥 — 이음매가 셰이더에 있음)")] Material floor;

        void Awake() => ModuleFloor.BeforeCombine = Apply;

        void OnDestroy()
        {
            if (ModuleFloor.BeforeCombine == (System.Action<Transform>)Apply) ModuleFloor.BeforeCombine = null;
        }

        const float LineWidth = 0.05f;    // 타일 경계 선 굵기 m `임시`
        const float LineDarken = 0.72f;   // 선 색 = store2Material 색 × 이만큼 `임시`
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        Material lineMaterial;

        void Apply(Transform art)
        {
            if (!art.gameObject.activeSelf) return; // 방은 RoomFloor를 쓴다
            var lines = new System.Collections.Generic.List<Vector3>();
            foreach (var filter in art.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh != store || !filter.TryGetComponent<MeshRenderer>(out var renderer)) continue;
                if (floor != null)
                {
                    renderer.sharedMaterial = floor;
                    continue;
                }
                AddTileEdges(renderer.bounds, lines);
            }
            if (lines.Count > 0) BuildLines(art, lines);
        }

        /// <summary>타일 안쪽 네 변에 반 굵기 띠 — 이웃 타일 것과 붙어 경계마다 한 줄 (2026-12-16 사용자: 짙은 선으로 칸 구분).</summary>
        static void AddTileEdges(Bounds b, System.Collections.Generic.List<Vector3> quads)
        {
            var y = b.max.y + 0.004f;
            float x0 = b.min.x, x1 = b.max.x, z0 = b.min.z, z1 = b.max.z, h = LineWidth * 0.5f;
            void Quad(float ax, float az, float bx, float bz)
            {
                quads.Add(new Vector3(ax, y, az));
                quads.Add(new Vector3(ax, y, bz));
                quads.Add(new Vector3(bx, y, bz));
                quads.Add(new Vector3(bx, y, az));
            }
            Quad(x0, z0, x0 + h, z1);
            Quad(x1 - h, z0, x1, z1);
            Quad(x0, z0, x1, z0 + h);
            Quad(x0, z1 - h, x1, z1);
        }

        void BuildLines(Transform art, System.Collections.Generic.List<Vector3> quads)
        {
            if (lineMaterial == null)
            {
                lineMaterial = new Material(store2Material) { name = "FloorLines" };
                var c = store2Material.HasProperty(BaseColorId) ? store2Material.GetColor(BaseColorId) : Color.white;
                lineMaterial.SetColor(BaseColorId, new Color(c.r * LineDarken, c.g * LineDarken, c.b * LineDarken, 1f));
                foreach (var pass in new[] { "OutlineMask", "OutlineHull", "OutlineOuter" }) lineMaterial.SetShaderPassEnabled(pass, false);
            }
            var go = new GameObject("FloorLines", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(art.parent, false); // art 밖 — ModuleFloor가 art 아래 타일만 합친다
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            var tris = new int[quads.Count / 4 * 6];
            for (int q = 0, t = 0; q < quads.Count; q += 4, t += 6)
            {
                tris[t] = q; tris[t + 1] = q + 1; tris[t + 2] = q + 2;
                tris[t + 3] = q; tris[t + 4] = q + 2; tris[t + 5] = q + 3;
            }
            var normals = new Vector3[quads.Count];
            for (var i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            var mesh = new Mesh { name = "FloorLines", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(quads);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = lineMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
