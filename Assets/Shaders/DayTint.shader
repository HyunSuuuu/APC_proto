// 시간대 색 후처리 (2026-11-30, B1). 화면 픽셀을 깊이로 월드 위치로 되돌려 건물(열린 칸) 안이면 실내 색, 밖이면 실외 색을 곱한다.
// 칸 마스크는 칸 1개 = 텍셀 1개, 점 샘플링 — 벽 경계에서 안팎 색이 섞이지 않는다. 값은 Visuals/DayLighting.cs가 전역으로 넣는다.
// URP Full Screen Pass Renderer Feature(요구: Depth)로 그린다.
Shader "Hidden/APC/DayTint"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "DayTint"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_DayInteriorMask);
            float4 _DayInteriorMaskST;  // u = x * ST.x + ST.y, v = z * ST.z + ST.w
            half4 _DayExteriorShade;    // 1 - 실외 색. 전역이 안 들어온 씬(0)에선 아무것도 안 바뀐다
            half4 _DayInteriorShade;    // 1 - 실내 색

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                bool sky = depth <= 0.0;
                #else
                bool sky = depth >= 1.0;
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif
                half inside = 0;
                if (!sky)
                {
                    float3 positionWS = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                    float2 maskUV = float2(positionWS.x * _DayInteriorMaskST.x + _DayInteriorMaskST.y, positionWS.z * _DayInteriorMaskST.z + _DayInteriorMaskST.w);
                    inside = SAMPLE_TEXTURE2D_LOD(_DayInteriorMask, sampler_PointClamp, maskUV, 0).r;
                }
                color.rgb *= 1.0h - lerp(_DayExteriorShade.rgb, _DayInteriorShade.rgb, inside);
                return color;
            }
            ENDHLSL
        }
    }
}
