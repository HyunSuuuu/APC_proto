using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 최적화 2차 4.1 (2026-12-05): `Art/Model/Prop` fbx 내장 재질(3ds Max 물리 재질 셰이더 그래프, 빛을 받음)을 가져올 때 `APC/Flat`(+ `_LAMBERT`)로 바꾼다.
    /// 재질 하위 에셋 ID는 그대로라 프리팹 참조가 안 깨진다. 팔레트 텍스처 · 색은 `_BASE_COLOR_MAP` · `_BASE_COLOR` → `_BaseMap` · `_BaseColor`.
    /// `Prop_old`는 빼 둔다 — PropPalette가 내장 재질의 `_BASE_COLOR_MAP`으로 옛 모델을 가린다 (실행 중엔 M_Prop_Old로 바뀜).
    /// </summary>
    sealed class FlatMaterialImport : AssetPostprocessor
    {
        const string Folder = "Assets/Art/Model/Prop/";
        const string ShaderPath = "Assets/Shaders/APC_Flat.shader";

        public override uint GetVersion() => 1;
        public override int GetPostprocessOrder() => 1000; // URP 3ds Max 재질 전처리(셰이더 그래프 지정)보다 뒤에

        // OnPostprocessMaterial은 MaterialDescription 가져오기에선 불리지 않는다 (2026-12-05 확인) → 재질을 만드는 전처리 끝에서 바꾼다
        void OnPreprocessMaterialDescription(UnityEditor.AssetImporters.MaterialDescription description, Material material, AnimationClip[] animations)
        {
            if (!assetPath.StartsWith(Folder) || !material.HasProperty("_BASE_COLOR_MAP")) return;
            context.DependsOnArtifact(ShaderPath); // 새로 받은 프로젝트(라이브러리 없음)에서도 셰이더가 먼저 가져와지게
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null) return;
            var map = material.GetTexture("_BASE_COLOR_MAP");
            var color = material.HasProperty("_BASE_COLOR") ? material.GetColor("_BASE_COLOR") : Color.white;
            material.shader = shader;
            material.shaderKeywords = new[] { "_LAMBERT" };
            material.SetFloat("_Lambert", 1f);
            material.SetTexture("_BaseMap", map);
            material.SetColor("_BaseColor", color);
        }
    }
}
