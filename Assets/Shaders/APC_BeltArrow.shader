// 벨트 위 흐르는 삼각형 (2026-12-12). ConveyorBelt.BuildArrows가 경로를 따라 깐 띠에 텍스처 없이 삼각형을 계산해 그린다 — 확대해도 선명하고 밉맵이 필요 없다.
// uv (모두 m): x = 가운데 줄에서 옆으로, y = 경로 거리, z = 시작 끝에서, w = 도착 끝까지. 흐름 = _Offset(ConveyorBelt가 상자와 같은 속도로 올림, 벨트가 서면 멈춤).
// 그림자 판(Transparent-20 · -10)보다 먼저 그려 그림자가 삼각형 위에도 진다.
Shader "APC/BeltArrow"
{
    Properties
    {
        [MainColor] _BaseColor("Arrow Color", Color) = (0.96, 0.95, 0.9, 1)
        _Spacing("Spacing (삼각형 간격, m)", Float) = 0.5
        _ArrowLength("Arrow Length (m)", Float) = 0.22
        _ArrowHalfWidth("Arrow Half Width (m, 띠 반폭 0.22보다 작게)", Float) = 0.2
        _FadeLength("Fade Length (양 끝이 흐려지는 길이, m)", Float) = 0.25
        [HideInInspector] _Offset("Offset", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-30" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BeltArrow"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "APC_DayTint.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Spacing;
                float _ArrowLength;
                float _ArrowHalfWidth;
                float _FadeLength;
                float _Offset;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 칸 안에서 삼각형 밑변부터의 거리 (삼각형은 칸 가운데)
                float along = frac((input.uv.y - _Offset) / _Spacing) * _Spacing - (_Spacing - _ArrowLength) * 0.5;
                float side = (_ArrowHalfWidth * (1 - along / _ArrowLength) - abs(input.uv.x)) * _ArrowLength / length(float2(_ArrowLength, _ArrowHalfWidth));
                float edge = min(along, side); // 변까지 거리, 안쪽 +
                float2 pixel = fwidth(input.uv.xy); // frac 전 값으로 재서 칸 경계에 줄이 안 생김
                half alpha = saturate(edge / max(max(pixel.x, pixel.y), 1e-5) + 0.5);
                alpha *= saturate(min(input.uv.z, input.uv.w) / _FadeLength);
                return half4(ApplyDayTint(_BaseColor.rgb, input.positionWS), alpha * _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
