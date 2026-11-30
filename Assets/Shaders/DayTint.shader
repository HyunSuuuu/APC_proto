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
            // 밤 문 빛 (2026-12-01): 문 구멍으로 새는 빛이 닿은 실외 픽셀은 실내(낮) 색을 곱한다 — 밤 속에 낮 색 그대로의 빛 자리
            #define MAX_DOOR_LIGHTS 8
            float4 _DoorLights[MAX_DOOR_LIGHTS]; // xyz = 문 가운데 바닥 (월드), w = 바깥쪽 방향 각도 (rad, atan2(z, x))
            float _DoorLightCount;
            float _DoorLightStrength;   // 밤 정도 0 ~ 1. 낮엔 0
            float4 _DoorLightShape;     // x = 문 반폭, y = 문 높이, z = 가상 광원이 문 안쪽으로 들어간 거리, w = 광원 높이 (m). w > y여야 빛이 바닥에서 끝난다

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
                // 하늘도 월드 위치를 계산한다 (결과는 버림) — 아래 fwidth는 픽셀마다 갈리는 분기 안에서 쓰면 값이 정해지지 않는다
                float3 positionWS = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float2 maskUV = float2(positionWS.x * _DayInteriorMaskST.x + _DayInteriorMaskST.y, positionWS.z * _DayInteriorMaskST.z + _DayInteriorMaskST.w);
                half inside = sky ? 0.0h : SAMPLE_TEXTURE2D_LOD(_DayInteriorMask, sampler_PointClamp, maskUV, 0).r;
                half glow = 0;
                if (_DoorLightStrength > 0) // 전역 값이라 모든 픽셀이 같은 쪽
                {
                    // 툰 빛기둥: 문 안쪽 높은 곳의 가상 광원에서 이 점까지 선을 그어 문 구멍(반폭 × 높이)을 지나면 밝다 → 바닥 · 트럭에 문 모양 사다리꼴이 또렷하게
                    for (int i = 0; i < (int)_DoorLightCount; i++)
                    {
                        float4 door = _DoorLights[i];
                        float2 dir;
                        sincos(door.w, dir.y, dir.x);
                        float2 rel = positionWS.xz - door.xz;
                        float along = dot(rel, dir);                 // 문에서 바깥으로
                        float side = rel.x * dir.y - rel.y * dir.x;  // 문 가운데 줄에서 옆으로 (부호 있음)
                        float t = _DoorLightShape.z / (_DoorLightShape.z + max(along, 1e-3)); // 광원 → 점 선이 문 면을 지나는 비율
                        float sideAtDoor = side * t;
                        float yAtDoor = _DoorLightShape.w + (positionWS.y - door.y - _DoorLightShape.w) * t;
                        float edge = min(_DoorLightShape.x - abs(sideAtDoor), yAtDoor); // 옆 · 아래 경계: 문 구멍 안이면 +
                        half lit = step(0, along) * saturate(edge / max(fwidth(edge), 1e-4) + 0.5); // 경계 1픽셀만 부드럽게 (계단 방지)
                        half band = yAtDoor > _DoorLightShape.y * 0.55 ? 0.55h : 1.0h; // 툰 2단: 문 가까이 밝고, 멀리(문 위쪽을 지난 빛) 한 단 어둡게
                        half tail = saturate((_DoorLightShape.y - yAtDoor) / (_DoorLightShape.y * 0.35)); // 끝(문 위쪽 경계) 35%는 흐리게 사라짐 `임시`
                        glow = max(glow, lit * band * tail * tail);
                    }
                    glow *= (sky ? 0.0h : 1.0h) * _DoorLightStrength;
                }
                color.rgb *= 1.0h - lerp(_DayExteriorShade.rgb, _DayInteriorShade.rgb, max(inside, glow));
                return color;
            }
            ENDHLSL
        }
    }
}
