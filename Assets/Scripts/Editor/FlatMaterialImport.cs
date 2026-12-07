using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 소품 fbx는 내장 재질을 만들지 않고(Material Creation Mode = None) 모든 렌더러 슬롯에 폴더의 팔레트 재질 하나를 입힌다:
    /// `Art/Model/Prop` → `M_Prop`, `Art/Model/Prop_old` → `M_Prop_Old`. 팔레트 텍스처가 폴더마다 하나라 재질 하나여야 GPU 인스턴싱 · SRP Batcher로 묶인다
    /// (M41-5, 2026-12-07 — 옛: Prop 내장 재질을 `APC/Flat` + `_LAMBERT`로 바꿈, 최적화 2차 4.1). 실행 중 `PropPalette`는 `M_Prop_Old`를 보고 옛 모델을 가린다.
    /// </summary>
    sealed class FlatMaterialImport : AssetPostprocessor
    {
        static readonly (string folder, string material)[] Folders =
        {
            ("Assets/Art/Model/Prop/", "Assets/Art/Materials/M_Prop.mat"),
            ("Assets/Art/Model/Prop_old/", "Assets/Art/Materials/M_Prop_Old.mat"),
        };

        public override uint GetVersion() => 4;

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
            var palette = path != null ? AssetDatabase.LoadAssetAtPath<Material>(path) : null;
            if (palette == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = r is SkinnedMeshRenderer skinned ? skinned.sharedMesh : r.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                var materials = new Material[mesh != null ? mesh.subMeshCount : r.sharedMaterials.Length]; // 재질을 안 만들면 슬롯이 비어 올 수 있다
                for (var i = 0; i < materials.Length; i++) materials[i] = palette;
                r.sharedMaterials = materials;
            }
        }
    }
}
