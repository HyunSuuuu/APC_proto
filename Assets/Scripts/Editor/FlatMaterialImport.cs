using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 소품 fbx는 내장 재질을 만들지 않고(Material Creation Mode = None) 모든 렌더러 슬롯에 폴더의 팔레트 재질 하나를 입힌다:
    /// `Art/Model/Prop` → `M_Prop`, `Art/Model/Prop_old` → `M_Prop_Old`. 팔레트 텍스처가 폴더마다 하나라 재질 하나여야 GPU 인스턴싱 · SRP Batcher로 묶인다
    /// (M41-5, 2026-12-07 — 옛: Prop 내장 재질을 `APC/Flat` + `_LAMBERT`로 바꿈, 최적화 2차 4.1). 실행 중 `PropPalette`는 `M_Prop_Old`를 보고 옛 모델을 가린다.
    /// 정점 색 = `APC/MatCapToon` · `APC/MatCap` 마스크(R 광택 · G 털). 3ds Max가 딸려 보낸 (0,0,0,0) · 흰색뿐인 정점 색은 버리고
    /// **바뀜** (2026-12-11 사용자): 기본 R1 G0(광택 = MatCap 그대로, 털 없음)으로 칠한 뒤 `MaskRules`(메시 이름 + 팔레트 칸)를 덮는다.
    /// 옛: 흰색(R1 G1)이라 림 색을 켜면 모든 소품에 털 림이 떴다. 의미 있는 정점 색(Max에서 칠함)은 그대로 둔다.
    /// 외곽선 헐용 부드러운 노멀을 uv3에 굽는다 (`Outline/APC_Outline.hlsl`) — 각진 모서리에서 헐이 벌어지지 않게.
    /// </summary>
    sealed class FlatMaterialImport : AssetPostprocessor
    {
        static readonly (string folder, string material)[] Folders =
        {
            ("Assets/Art/Model/Prop/", "Assets/Art/Materials/M_Prop.mat"),
            ("Assets/Art/Model/Prop_old/", "Assets/Art/Materials/M_Prop_Old.mat"),
        };

        // 바닥 · 벽 계열 소품은 외곽선 패스를 끈 M_PropFloor (2026-12-11 사용자: 풀밭 타일 이음매 · 벽에 선이 보임). 파일 이름 앞부분, 대소문자 무시.
        // shortcut: M_PropFloor는 M_Prop 사본이라 M_Prop 값(툰 · MatCap)을 바꾸면 같이 맞춰야 함, 자주 바뀌면 가져오기 때 값을 복사한다
        const string NoOutlineMaterial = "Assets/Art/Materials/M_PropFloor.mat";
        static readonly string[] NoOutlinePrefixes = { "floor", "wall", "window", "pillar", "blind", "exit_seal", "truck_parking" };

        const int PaletteCells = 32; // Color_Pallet.png 1024px = 32 × 32칸, 칸 좌표는 왼쪽 위가 (0, 0)

        /// <summary>메시 이름이 같고 UV0가 칸 안이면 그 채널을 덮는다 (null = 기본값 그대로). 규칙을 바꾸면 GetVersion을 올린다.</summary>
        static readonly (string mesh, Vector2Int[] cells, byte? r, byte? g)[] MaskRules =
        {
            ("Sofa", new[] { new Vector2Int(9, 5), new Vector2Int(13, 5) }, null, 255), // 소파 천(보라 · 분홍 칸) → 털 림. 다리(17,19 · 13,20)는 그대로 (2026-12-11)
        };

        public override uint GetVersion() => 7;

        string MaterialPath()
        {
            foreach (var (folder, material) in Folders)
                if (assetPath.StartsWith(folder))
                    return folder == Folders[0].folder && Array.Exists(NoOutlinePrefixes, p => System.IO.Path.GetFileName(assetPath).StartsWith(p, StringComparison.OrdinalIgnoreCase))
                        ? NoOutlineMaterial : material;
            return null;
        }

        void OnPreprocessModel()
        {
            if (MaterialPath() != null) ((ModelImporter)assetImporter).materialImportMode = ModelImporterMaterialImportMode.None;
        }

        // shortcut: 재질에 가져오기 의존을 걸지 않음(걸면 재질을 고칠 때마다 fbx 184개 재가져오기), 새 프로젝트에서 재질이 늦게 가져와지면 기본 재질로 남음 — 그때 그 폴더 Reimport
        void OnPostprocessModel(GameObject root)
        {
            var path = MaterialPath();
            if (path == null) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                if (mesh.colors32.Length == 0 || IsLeftoverColor(mesh)) PaintMask(mesh);
                BakeSmoothNormals(mesh);
            }
            var palette = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (palette == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                var materials = new Material[mesh != null ? mesh.subMeshCount : r.sharedMaterials.Length]; // 재질을 안 만들면 슬롯이 비어 올 수 있다
                for (var i = 0; i < materials.Length; i++) materials[i] = palette;
                r.sharedMaterials = materials;
            }
        }

        // shortcut: 마스크가 정말 (0,0,0,0) · 흰색뿐이면 같이 버려짐, 그런 마스크가 필요해지면 알파 255로 내보내게 하거나 파일 이름으로 가린다
        static bool IsLeftoverColor(Mesh mesh)
        {
            var colors = mesh.colors32;
            if (colors.Length == 0) return false;
            foreach (var c in colors)
                if (!(c.r == 0 && c.g == 0 && c.b == 0 && c.a == 0) && !(c.r == 255 && c.g == 255 && c.b == 255 && c.a == 255)) return false;
            return true;
        }

        static void PaintMask(Mesh mesh)
        {
            var uvs = new List<Vector2>();
            mesh.GetUVs(0, uvs);
            var colors = new Color32[mesh.vertexCount];
            for (var i = 0; i < colors.Length; i++)
            {
                byte r = 255, g = 0;
                if (i < uvs.Count)
                {
                    var cell = PaletteCell(uvs[i]);
                    foreach (var rule in MaskRules)
                        if (rule.mesh == mesh.name && Array.IndexOf(rule.cells, cell) >= 0)
                        {
                            r = rule.r ?? r;
                            g = rule.g ?? g;
                        }
                }
                colors[i] = new Color32(r, g, 0, 255);
            }
            mesh.colors32 = colors;
        }

        static Vector2Int PaletteCell(Vector2 uv)
            => new(Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * PaletteCells), Mathf.FloorToInt((1f - Mathf.Repeat(uv.y, 1f)) * PaletteCells));

        /// <summary>
        /// 같은 위치(0.1mm로 반올림) 정점들이 가진 서로 다른 노멀의 평균을 uv3에 넣는다. 한 면이 UV 이음매로 정점이 여럿이어도 한 번만 센다.
        /// 맞선 노멀(얇은 판 앞뒤)처럼 합이 거의 0이면 원래 노멀.
        /// </summary>
        // shortcut: uv3를 float3(12바이트/정점)로 둔다, 소품 정점이 많아 메모리가 걸리면 SetVertexBufferParams로 Float16 x4로 줄인다
        static void BakeSmoothNormals(Mesh mesh)
        {
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            if (normals.Length != vertices.Length) return;
            var unique = new Dictionary<Vector3Int, List<Vector3>>();
            var keys = new Vector3Int[vertices.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i] * 10000f;
                keys[i] = new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
                if (!unique.TryGetValue(keys[i], out var list)) unique[keys[i]] = list = new List<Vector3>();
                if (!list.Exists(n => Vector3.Dot(n, normals[i]) > 0.999f)) list.Add(normals[i]);
            }
            var smooth = new List<Vector3>(vertices.Length);
            for (var i = 0; i < vertices.Length; i++)
            {
                var sum = Vector3.zero;
                foreach (var n in unique[keys[i]]) sum += n;
                smooth.Add(sum.sqrMagnitude > 0.01f ? sum.normalized : normals[i]);
            }
            mesh.SetUVs(3, smooth);
        }
    }
}
