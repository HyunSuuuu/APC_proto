// 벽 컷아웃: 카메라와 대상(플레이어 · 주차한 트럭 등) 사이에 있고, 카메라 방향 원기둥(대상마다 반지름 R) 안에 드는 벽 픽셀을 버린다.
// 값은 전역이며 WallCutout.cs가 매 프레임 넣는다. 대상이 0개면(꺼짐) 아무것도 버리지 않는다.
// 각 패스의 #include 뒤에 WALL_CUTOUT_* 하나를 정의하고 이 파일을 넣는다 (WallCutout.shader).
#ifndef APC_WALL_CUTOUT_INCLUDED
#define APC_WALL_CUTOUT_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

#define WALL_CUTOUT_MAX 8 // WallCutout.cs MaxTargets와 같아야 한다
#define WALL_CUTOUT_WHOLE_BIT (1u << 7) // WallCutout.cs WholeLayerBit와 같아야 한다 — 기둥: 물체 피벗 하나로 앞뒤를 정함
#define WALL_CUTOUT_KEEP_BIT (1u << 6)  // WallCutout.cs KeepLayerBit와 같아야 한다 — 이 물체는 뚫지 않음 (북쪽 벽, 2026-12-02)

float4 _WallCutoutCenters[WALL_CUTOUT_MAX]; // xyz: 대상 월드 위치, w: 구멍 반지름(m)
float _WallCutoutCount;                     // 쓰는 대상 수 (0 = 꺼짐)
float4 _WallCutoutParams;                   // x: 3단계 사이 그라데이션 폭(0~1), y: 가장자리 폭(m), z: 대상보다 이만큼(m) 앞부터 버림, w: 앞뒤 경계 디더 폭(m)

void WallCutoutClip(float4 positionCS)
{
    int count = (int)_WallCutoutCount;
    if (count <= 0) return;
    if ((asuint(unity_RenderingLayer.x) & WALL_CUTOUT_KEEP_BIT) != 0) return;

    float2 uv = GetNormalizedScreenSpaceUV(positionCS);
    float3 positionWS = ComputeWorldSpacePosition(uv, positionCS.z, UNITY_MATRIX_I_VP);
    float3 normal = cross(ddy(positionWS), ddx(positionWS));
    bool ortho = unity_OrthoParams.w > 0.5;
    // 기둥은 면마다 재면 안쪽 옆면 · 밑둥 윗면은 '뒤', 높은 기둥 윗면은 '앞'으로 갈렸다 (2026-12-01) → 피벗(바닥 가운데)의 수평 앞뒤 하나로
    bool whole = (asuint(unity_RenderingLayer.x) & WALL_CUTOUT_WHOLE_BIT) != 0;
    float2 pivot = UNITY_MATRIX_M._m03_m23;

    float inside = 0;
    [loop] for (int i = 0; i < WALL_CUTOUT_MAX; i++)
    {
        if (i >= count) break;
        float4 center = _WallCutoutCenters[i];

        // 직교 카메라는 카메라 앞 방향, 원근은 카메라 → 대상 방향을 원기둥 축으로 쓴다
        float3 axis = ortho ? -UNITY_MATRIX_V[2].xyz : normalize(center.xyz - _WorldSpaceCameraPos);
        float3 offset = positionWS - center.xyz;
        // 대상보다 x가 작거나 z가 큰 곳 = 북 · 서쪽 → 대상을 안 가리므로 안 뚫음. 기둥은 피벗으로 (2026-12-02 사용자)
        float2 side = whole ? pivot - center.xz : offset.xz;
        if (side.x < 0 || side.y > 0) continue;
        float along = dot(offset, axis);

        // 이 픽셀이 있는 면(평면)이 대상 → 카메라 축과 만나는 지점으로 앞뒤를 정한다.
        // 픽셀마다 앞뒤를 재면 비스듬한 벽 위에서 판정이 갈려 구멍이 직선으로 잘린다.
        // 축과 거의 나란한 면(옆 벽 · 기둥 옆면)은 평면 교점이 멀리 튀어 가리지 않는 면까지 지웠다 → 픽셀 자신의 앞뒤로 (2026-11-27)
        float facing = dot(axis, normal) * rsqrt(max(dot(normal, normal), 1e-12));
        float hit = abs(facing) > 0.25 ? dot(offset, normal) / dot(axis, normal) : along;
        // 대상보다 뒤에 있는 면은 그대로. 앞뒤 경계도 w(m)만큼 디더로 이어 준다 — 끊으면 대상 옆 기둥이 경계를 넘는 순간 통째로 사라졌다 (2026-11-30)
        float depth = saturate((-_WallCutoutParams.z - hit) / max(_WallCutoutParams.w, 1e-4));
        if (whole)
        {
            // 피벗이 대상보다 카메라 쪽이면 기둥 전체가 앞. 0 ~ w/2(m) 앞까지 디더로 이음 (붙어 선 대상은 피벗이 약 0.67m 앞 · 뒤)
            float2 axisH = axis.xz * rsqrt(max(dot(axis.xz, axis.xz), 1e-6)); // 위에서 내려다보면 0 → 안 뚫음
            depth = saturate(-dot(pivot - center.xz, axisH) * 2 / max(_WallCutoutParams.w, 1e-4));
        }
        if (depth <= 0) continue;

        float distance = length(offset - axis * along);
        inside = max(inside, depth * saturate((center.w - distance) / max(_WallCutoutParams.y, 1e-4)));
    }
    // 가장자리는 디더로 점점 비운다 (inside 1 = 전부 버림, 0 = 전부 남김)
    // 툰: 세기를 3단계(1/3 · 2/3 · 1)로 반올림하고, 단계 경계만 x(단계 한 칸 비율) 폭으로 부드럽게 잇는다 (2026-12-01)
    float steps = inside * 3;
    float halfBlend = _WallCutoutParams.x * 0.5;
    inside = (floor(steps) + smoothstep(0.5 - halfBlend - 1e-4, 0.5 + halfBlend + 1e-4, frac(steps))) / 3;
    // 4x4 바이어 고정: 규칙적이라 노이즈보다 빈칸이 고르게 촘촘하다 (2026-11-30, 2026-12-01 노이즈 삭제)
    uint2 p = uint2(positionCS.xy) & 3;
    const float bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    clip((bayer[p.y * 4 + p.x] + 0.5) / 16.0 - inside);
}

#if defined(WALL_CUTOUT_FORWARD)
#if defined(_WALL_GRADIENT)
// 부지 벽 안쪽 면 그라데이션. 값은 전역이며 SiteWalls.cs가 넣는다 (색은 SiteWalls가 선형으로 바꿔 넣음).
half4 _WallGradientBottom;  // 바닥 쪽 색
half4 _WallGradientTop;     // 위쪽 색
float _WallGradientStart;   // 조각 피벗(바닥)에서 잰 월드 높이(m) — 이 아래는 전부 아래 색
float _WallGradientEnd;     // 이 위는 전부 위 색. 사이는 높이에 비례 (참고 이미지가 직선 그라데이션)
// 위쪽 갈색 띠는 높이 대신 UV로 가린다 (M22, 2026-11-26): 새 wall_outside_L · _S는 띠 높이가 달라(3.696 · 1.552m × 배율 2) 높이 하나로 못 맞춤.
// 안쪽 면 = 팔레트 u ≈ 0.05, 띠 = u ≈ 0.30 (Prop/color_pallet.png). 모델 UV가 바뀌면 다시 잴 것
#define WALL_FACE_UV_MAX 0.2

// LitPassFragment(URP LitForwardPass.hlsl) 복사본 + 안쪽 면 albedo 바꾸기. URP를 올리면 원본과 맞춰 볼 것.
void WallGradientLitFragment(Varyings input, out half4 outColor
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    SurfaceData surfaceData;
    InitializeStandardLitSurfaceData(input.uv, surfaceData);

    // wall_L · wall_S (Z-up fbx): 로컬 +y = 부지 안쪽을 보는 큰 면, 로컬 z = 높이. SiteWalls가 로컬 +z(회전 후)를 바깥으로 세운다
    float3 normalOS = TransformWorldToObjectDir(input.normalWS);
    float height = input.positionWS.y - UNITY_MATRIX_M._m13;
    if (normalOS.y > 0.5 && input.uv.x < WALL_FACE_UV_MAX)
    {
        float t = saturate((height - _WallGradientStart) / max(_WallGradientEnd - _WallGradientStart, 1e-3));
        surfaceData.albedo = lerp(_WallGradientBottom.rgb, _WallGradientTop.rgb, t);
    }

#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif

    InputData inputData;
    InitializeInputData(input, surfaceData.normalTS, inputData);
    SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));

#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
#endif

    InitializeBakedGIData(input, inputData);

    half4 color = UniversalFragmentPBR(inputData, surfaceData);
    color.rgb = MixFog(color.rgb, inputData.fogCoord);
    color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent(_Surface));
    outColor = color;

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}
#define WALL_LIT_FRAGMENT WallGradientLitFragment
#else
#define WALL_LIT_FRAGMENT LitPassFragment
#endif

void CutoutLitFragment(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input); // 기둥 판정이 UNITY_MATRIX_M · unity_RenderingLayer를 읽음
    WallCutoutClip(input.positionCS);
    WALL_LIT_FRAGMENT(input, outColor
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
}
#endif

#if defined(WALL_CUTOUT_GBUFFER)
GBufferFragOutput CutoutGBufferFragment(Varyings input)
{
    UNITY_SETUP_INSTANCE_ID(input); // 기둥 판정이 UNITY_MATRIX_M · unity_RenderingLayer를 읽음
    WallCutoutClip(input.positionCS);
    return LitGBufferPassFragment(input);
}
#endif

#if defined(WALL_CUTOUT_DEPTH)
half CutoutDepthOnlyFragment(Varyings input) : SV_TARGET
{
    UNITY_SETUP_INSTANCE_ID(input); // 기둥 판정이 UNITY_MATRIX_M · unity_RenderingLayer를 읽음
    WallCutoutClip(input.positionCS);
    return DepthOnlyFragment(input);
}
#endif

#if defined(WALL_CUTOUT_DEPTH_NORMALS)
void CutoutDepthNormalsFragment(
    Varyings input
    , out half4 outNormalWS : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input); // 기둥 판정이 UNITY_MATRIX_M · unity_RenderingLayer를 읽음
    WallCutoutClip(input.positionCS);
    DepthNormalsFragment(input, outNormalWS
#ifdef _WRITE_RENDERING_LAYERS
        , outRenderingLayers
#endif
    );
}
#endif

#endif
