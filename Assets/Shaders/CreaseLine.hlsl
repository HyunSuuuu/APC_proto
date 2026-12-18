// 내부 구분선 (2026-12-18): 면이 꺾이는 모서리에 제 색보다 어두운 가는 선. 추가 패스 없이 본 패스에서 그린다 (APC/MatCapToon · 셰이더 그래프 APC/CapsuleMatte 공용).
// uv2 = 삼각형의 세 변마다 1 - (그 변까지 거리, 메시 단위). 선이 없는 변 · uv2가 없는 메시는 0 → 거리 1이라 선이 안 생긴다. 굽기는 Scripts/Visuals/CreaseEdges.cs.
#ifndef APC_CREASE_LINE_INCLUDED
#define APC_CREASE_LINE_INCLUDED

#define APC_CREASE_MAX 0.04 // 선 한쪽의 최대 폭(메시 단위) — 멀어지면 선이 물체를 덮지 않고 옅어진다

// width = 모서리 한쪽 폭 (세로 1080 기준 픽셀)
float3 ApplyCreaseLine(float3 color, float3 edge, float3 lineColor, float width)
{
    float3 d = 1.0 - edge;
    float3 pixel = max(fwidth(d), 1e-6);
    float3 w = min(width * _ScreenParams.y / 1080.0 * pixel, APC_CREASE_MAX);
    float3 l = saturate((w - d) / pixel + 0.5) * saturate(w / pixel);
    return color * lerp(1.0, lineColor, max(l.x, max(l.y, l.z)));
}

void CreaseLine_float(float3 Color, float4 Edge, float3 LineColor, float Width, out float3 Out)
{
#if defined(SHADERGRAPH_PREVIEW)
    Out = Color;
#else
    Out = ApplyCreaseLine(Color, Edge.xyz, LineColor, Width);
#endif
}

#endif
