// 바닥용 경량 툰 (2026-12-11). APC/Toon의 색 식(가상 빛 N·L 2톤 + 채도 · 명도 · 웜/쿨 그늘 + SSAO + 시간대 색)만 남기고
// 외곽선 · MatCap · 림 · 컷아웃 · 그림자 패스를 뺐다. 패스 = Forward · DepthOnly · DepthNormals(SSAO가 바닥에 맺히도록).
// 셰이더를 나눈 까닭: 외곽선 패스는 키워드로 뺄 수 없고(패스 끄기는 재질마다 따로 관리), 한 셰이더에 두면 바닥 CBUFFER에 외곽선 · MatCap 값과
//   프래그먼트 계산이 남는다. 바닥은 원래 소품과 다른 재질이라 같은 셰이더여도 배치가 합쳐지지 않아 나눠서 잃는 배칭이 없다.
// 평평한 바닥은 노멀이 모두 위라 N·L이 한 값 → 2톤은 굴곡 조각(Floor_half_curve 등)에서만 갈린다.
// 속성 이름 _BaseMap · _BaseColor · _Cull이 APC/MatCap과 같다 (타일링 _BaseMap_ST도 MatCap처럼 쓴다). 지금 M_P4(P4 바닥)만 (2026-12-11 사용자: 비교 뒤 확대).
Shader "APC/ToonFloor"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _ShadowSoftness("ShadowSoftness", Float) = 0.142
        _ShadowSaturation("ShadowSaturation", Float) = 2.5
        _ShadowBrightness("ShadowBrightness", Float) = 0.8
        _ShadowWarmColor("ShadowWarmColor (텍스처 알파 0)", Color) = (0.9137255, 0.772549, 0.7843137, 1)
        _ShadowCoolColor("ShadowCoolColor (텍스처 알파 1)", Color) = (0.9137255, 0.772549, 0.7843137, 1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _ShadowSoftness;
            float _ShadowSaturation;
            float _ShadowBrightness;
            half4 _ShadowWarmColor;
            half4 _ShadowCoolColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            half3 normalWS : TEXCOORD2;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardToonFloor"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../APC_DayTint.hlsl"

            float4 _APC_ShadeDir; // APC/Toon과 같음

            half4 Frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                float3 lightDir = any(_APC_ShadeDir.xyz) ? _APC_ShadeDir.xyz : normalize(float3(0.3, 0.8, -0.5));
                half lit = smoothstep(0.5 - _ShadowSoftness, 0.5 + _ShadowSoftness, saturate(dot(normalize(input.normalWS), lightDir)));
                half luma = dot(albedo, half3(0.2126729h, 0.7151522h, 0.0721750h));
                half3 shade = (luma + _ShadowSaturation * (albedo - luma)) * _ShadowBrightness
                    * lerp(_ShadowWarmColor.rgb, _ShadowCoolColor.rgb, tex.a);
                half3 color = lerp(shade, albedo, lit);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                color *= GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS)).directAmbientOcclusion;
                #endif
                return half4(ApplyDayTint(color, input.positionWS), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            half DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            half4 DepthNormalsFrag(Varyings input) : SV_Target { return half4(NormalizeNormalPerPixel(input.normalWS), 0); }
            ENDHLSL
        }
    }
}
