using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 소품 fbx는 내장 재질을 만들지 않고(Material Creation Mode = None) 모든 렌더러 슬롯에 폴더의 팔레트 재질 하나를 입힌다:
    /// `Art/Model/Prop_1` → `M_Prop`, `Art/Model/Prop_2` → `M_Prop2`, `Art/Model/Prop_old` → `M_Prop_Old`. 팔레트 텍스처가 폴더마다 하나라 재질 하나여야 GPU 인스턴싱 · SRP Batcher로 묶인다
    /// (M41-5, 2026-12-07 — 옛: Prop 내장 재질을 `APC/Flat` + `_LAMBERT`로 바꿈, 최적화 2차 4.1). 실행 중 `PropPalette`는 `M_Prop_Old`를 보고 옛 모델을 가린다.
    /// 정점 색은 `APC/MatCap` 마스크(R 메탈 · G 털)라, 3ds Max가 딸려 보낸 (0,0,0,0) · 흰색뿐인 정점 색은 지운다 → Unity가 흰색(마스크 없음)을 넣는다 (2026-12-09).
    /// </summary>
    sealed class FlatMaterialImport : AssetPostprocessor
    {
        static readonly (string folder, string material)[] Folders =
        {
            ("Assets/Art/Model/Prop_1/", "Assets/Art/Materials/M_Prop.mat"),
            ("Assets/Art/Model/Prop_old/", "Assets/Art/Materials/M_Prop_Old.mat"),
            ("Assets/Art/Model/Prop_2/", "Assets/Art/Materials/M_Prop2.mat"), // M47-1: 수정본 모델, 팔레트 `Color_P.png`
        };

        public override uint GetVersion() => 5;

        string MaterialPath()
        {
            foreach (var (folder, material) in Folders)
                if (assetPath.StartsWith(folder)) return material;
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
                if (filter.sharedMesh != null && IsLeftoverColor(filter.sharedMesh)) filter.sharedMesh.colors32 = null;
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

        // shortcut: 마스크가 정말 (0,0,0,0) · 흰색뿐이면 같이 지워짐, 그런 마스크가 필요해지면 알파 255로 내보내게 하거나 파일 이름으로 가린다
        static bool IsLeftoverColor(Mesh mesh)
        {
            var colors = mesh.colors32;
            if (colors.Length == 0) return false;
            foreach (var c in colors)
                if (!(c.r == 0 && c.g == 0 && c.b == 0 && c.a == 0) && !(c.r == 255 && c.g == 255 && c.b == 255 && c.a == 255)) return false;
            return true;
        }
    }
}
