// 손그림 외곽선 (2026-12-21, 브랜치 TA): 깊이가 갑자기 멀어지는 곳(윤곽)과 바닥에 닿는 곳에 얇은 선을 곱한다. 화면 전체 1드로.
// 선의 끊김 · 진하기는 월드 좌표 노이즈 — 화면을 움직여도 끊긴 자리가 물체에 붙어 있다.
// 넣는 곳: Mobile · PC_Renderer의 Full Screen Pass 피처(투명 그리기 전, Depth 요구). 정사영 카메라에서만 그린다.
Shader "APC/SketchOutline"
{
    Properties
    {
        _LineColor("선 색 (곱함)", Color) = (0.55, 0.42, 0.55, 1)
        _LineWidth("선 폭 (세로 화면 폭 1080 기준 픽셀)", Range(0.5, 4)) = 1.5
        _MinDepth("윤곽으로 볼 깊이 차 (m)", Range(0.02, 1)) = 0.12
        _BreakScale("끊김 간격 (클수록 자주)", Range(0.1, 6)) = 1.6
        _BreakAmount("끊김 정도 (0 = 안 끊김)", Range(0, 0.6)) = 0.3
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "SketchOutline"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend DstColor Zero, Zero One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _LineColor;
                float _LineWidth;
                float _MinDepth;
                float _BreakScale;
                float _BreakAmount;
            CBUFFER_END

            float EyeDepth(int2 p)
            {
                p = clamp(p, 0, int2(_CameraDepthTexture_TexelSize.zw) - 1);
                return LinearDepthToEyeDepth(LoadSceneDepth(p)); // 정사영
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float4 a = float4(Hash(i), Hash(i + float3(1, 0, 0)), Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)));
                float4 b = float4(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)));
                float4 z = lerp(a, b, f.z);
                float2 y = float2(lerp(z.x, z.y, f.x), lerp(z.z, z.w, f.x));
                return lerp(y.x, y.y, f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (unity_OrthoParams.w < 0.5) return 1;
                float2 size = _CameraDepthTexture_TexelSize.zw;
                int2 p = int2(input.texcoord * size);
                int w = max(1, (int)round(_LineWidth * min(size.x, size.y) / 1080.0));

                float d = EyeDepth(p);
                float4 n = float4(EyeDepth(p + int2(w, 0)), EyeDepth(p - int2(w, 0)), EyeDepth(p + int2(0, w)), EyeDepth(p - int2(0, w)));
                float4 far = n - d;
                float2 bend = far.xz + far.yw; // 평평한 면은 기울어도 0

                float meters = w * 2.0 * unity_OrthoParams.y / size.y;
                float edge = max(_MinDepth, meters * 5.0);
                // 윤곽: 한쪽만 멀다. 양쪽 다 멀면 컷아웃 디더 점 · 아주 가는 물체라 뺀다
                bool2 outline = bend > edge && min(far.xz, far.yw) < edge * 0.5;
                if (any(outline))
                {
                    // 한 픽셀 더 바깥이 다시 가까우면 컷아웃 디더 구멍 — 윤곽이 아니다
                    int o = w + 1;
                    float4 far2 = min(far, float4(EyeDepth(p + int2(o, 0)), EyeDepth(p - int2(o, 0)), EyeDepth(p + int2(0, o)), EyeDepth(p - int2(0, o))) - d);
                    outline = outline && max(far2.xz, far2.yw) > edge * 0.5;
                }
                // 바닥 · 벽에 닿는 안쪽 모서리
                bool2 contact = -bend > meters * 0.9 && -bend < edge * 0.9 && max(abs(far.xz), abs(far.yw)) < edge;
                if (!any(outline) && !any(contact)) return 1;

                float3 ws = ComputeWorldSpacePosition((p + 0.5) / size, LoadSceneDepth(p), UNITY_MATRIX_I_VP);
                float gap = smoothstep(_BreakAmount - 0.04, _BreakAmount + 0.06, Noise(ws * _BreakScale));
                float press = lerp(0.6, 1.0, Noise(ws * _BreakScale * 2.7 + 17.0)); // 필압
                return half4(lerp(half3(1, 1, 1), _LineColor.rgb, gap * press * _LineColor.a), 1);
            }
            ENDHLSL
        }
    }
}
