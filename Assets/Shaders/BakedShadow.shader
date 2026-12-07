// 구운 그림자 덮개 (2026-11-27). BakedShadows가 부지가 바뀔 때 빛 방향 직교 카메라로 정적 물체 실루엣을 한 번 찍어(_BakedShadowMask)
// 그 행렬(_BakedShadowVP)을 넘긴다. 바닥 높이의 큰 판이 자기 위치를 빛 쪽으로 투영해 마스크가 덮인 곳을 곱하기로 어둡게 한다.
// 마스크 (2026-12-02): R = 벽(SiteWalls), A = 그 밖의 물체. 공장 안(DayLighting 칸 마스크)에는 벽 그림자를 안 깐다(바깥은 둠),
// 파산(공장 불 꺼짐)이면 공장 안 그림자는 전부 안 깐다.
// 섞기 (2026-12-07, M41-4): 시점 회전 동안 옛 마스크(_BakedShadowMaskPrev · _BakedShadowVPPrev)를 _BakedShadowFade 몫만큼 섞는다 — 0이면 옛 마스크는 읽지 않음.
Shader "APC/BakedShadow"
{
    Properties
    {
        _Color ("Shadow", Color) = (0.62, 0.62, 0.7, 1)
        _CasterColor ("Caster Channel", Color) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-20" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        Offset -1, -1
        Blend DstColor Zero

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            TEXTURE2D(_BakedShadowMask);
            SAMPLER(sampler_BakedShadowMask);
            float4x4 _BakedShadowVP;
            float4 _BakedShadowMask_TexelSize;
            TEXTURE2D(_BakedShadowMaskPrev);
            float4x4 _BakedShadowVPPrev;
            float4 _BakedShadowMaskPrev_TexelSize;
            half _BakedShadowFade;
            TEXTURE2D(_DayInteriorMask);       // DayLighting: 건물 안 칸 = 1
            SAMPLER(sampler_InteriorPointClamp);
            float4 _DayInteriorMaskST;         // u = x * ST.x + ST.y, v = z * ST.z + ST.w
            half4 _DayInteriorShade;           // 1 - 실내 밝기. 평소 0, 파산(불 꺼짐)이면 > 0

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _CasterColor;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            // 마스크를 빛 공간으로 투영해 5점 평균 (가장자리를 살짝 부드럽게). 마스크 밖이면 그림자 없음
            half4 Soft(TEXTURE2D_PARAM(mask, maskSampler), float4 texelSize, float4x4 vp, float3 positionWS)
            {
                float4 clip = mul(vp, float4(positionWS, 1));
                float2 uv = clip.xy / clip.w * 0.5 + 0.5;
                if (any(uv < 0) || any(uv > 1)) return 0;
                float2 t = texelSize.xy * 1.5;
                return (SAMPLE_TEXTURE2D(mask, maskSampler, uv) * 2
                    + SAMPLE_TEXTURE2D(mask, maskSampler, uv + float2(t.x, 0)) + SAMPLE_TEXTURE2D(mask, maskSampler, uv - float2(t.x, 0))
                    + SAMPLE_TEXTURE2D(mask, maskSampler, uv + float2(0, t.y)) + SAMPLE_TEXTURE2D(mask, maskSampler, uv - float2(0, t.y))) / 6;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 both = Soft(TEXTURE2D_ARGS(_BakedShadowMask, sampler_BakedShadowMask), _BakedShadowMask_TexelSize, _BakedShadowVP, input.positionWS);
                UNITY_BRANCH
                if (_BakedShadowFade > 0.001h)
                    both = lerp(both, Soft(TEXTURE2D_ARGS(_BakedShadowMaskPrev, sampler_BakedShadowMask), _BakedShadowMaskPrev_TexelSize, _BakedShadowVPPrev, input.positionWS), _BakedShadowFade);
                float2 cell = float2(input.positionWS.x * _DayInteriorMaskST.x + _DayInteriorMaskST.y, input.positionWS.z * _DayInteriorMaskST.z + _DayInteriorMaskST.w);
                half inside = SAMPLE_TEXTURE2D(_DayInteriorMask, sampler_InteriorPointClamp, cell).r;
                half lightsOff = _DayInteriorShade.r > 0.001h ? 1.0h : 0.0h;
                half m = max(both.r * (1 - inside), both.a * (1 - inside * lightsOff));
                return half4(lerp(half3(1, 1, 1), _Color.rgb, m), 1);
            }
            ENDHLSL
        }

        // 실루엣 (2026-11-30): BakedShadows가 CommandBuffer.DrawRenderer(패스 1)로 그림자 후보만 마스크에 그린다.
        // LightMode를 URP가 모르는 이름으로 둬서 덮개 판을 그릴 때는 이 패스가 안 그려진다.
        Pass
        {
            Name "Caster"
            Tags { "LightMode" = "BakedShadowCaster" }
            Cull Off
            ZTest Always
            ZWrite Off
            Offset 0, 0
            Blend One One // 벽(R) · 물체(A)가 겹쳐도 둘 다 남게

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _CasterColor;
            CBUFFER_END

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 frag() : SV_Target
            {
                return _CasterColor; // 벽 = (1, 0, 0, 0), 그 밖 = (0, 0, 0, 1)
            }
            ENDHLSL
        }
    }
}
