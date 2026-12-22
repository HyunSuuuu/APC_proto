// 셰이더 그래프(APC/ToyMatte)의 Custom Function용 — 월드 좌표 장난감 무늬 (전체 맵, 2026-12-22). 텍스처 없이 색에 곱한다.
// 무늬 종류는 재질 값 _ToyKind: 0 스펀지(퍼즐 매트) · 1 나무 · 2 레고 · 3 클레이. 키워드로 나누지 않아 변형이 늘지 않는다.
// 진짜 재료처럼 보이는 잔무늬는 넣지 않는다 (참고 그림 Document/image.png).
#ifndef APC_TOY_SURFACE_INCLUDED
#define APC_TOY_SURFACE_INCLUDED

float ToyHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

// 부드러운 덩어리 무늬 (0 ~ 1)
float ToyNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(ToyHash(i), ToyHash(i + float2(1, 0)), f.x), lerp(ToyHash(i + float2(0, 1)), ToyHash(i + 1), f.x), f.y);
}

// 경계까지 거리 d(m), 픽셀 폭 px(m)로 홈: d는 톱니에서 끊겨 fwidth(d)로 재면 가짜 줄이 생긴다. 안쪽은 어둡고 바로 옆은 살짝 밝다(눌린 모서리). 멀어지면 픽셀 폭만큼 넓혀 지글거리지 않게
float ToyGroove(float d, float px, float width, float dark, float light)
{
    float seam = 1 - smoothstep(width, width + max(px, width * 0.8), d);
    float lip = 1 - smoothstep(width * 2, width * 4 + px, d);
    return 1 + lip * light - seam * (dark + light);
}

float ToyPixel(float2 p) { return max(length(ddx(p)), length(ddy(p))); }

float3 ToySponge(float3 color, float2 p, float scale, float strength)
{
    // 이음매를 톱니로 밀어 퍼즐 조각처럼 맞물리게 — 한 변에 톱니 세 개
    const float Teeth = 0.13;
    float freq = 6.2831853 * 3 / scale;
    float2 s, c;
    sincos(p.yx * freq, s, c);
    float2 q = p + Teeth * clamp(s * 5, -1, 1);
    float2 slope = Teeth * 5 * freq * c * step(abs(s * 5), 1); // 톱니 옆면에서도 홈 굵기가 같게
    float2 cell = floor(q / scale);
    float2 toEdge = abs(frac(q / scale + 0.5) - 0.5) * scale / sqrt(1 + slope * slope);
    float groove = ToyGroove(min(toEdge.x, toEdge.y), ToyPixel(p), 0.022, 0.18, 0.05);

    // 조각 여러 개가 한 색으로 모여 큰 파스텔 덩어리가 된다 (분홍 · 살구 · 민트 · 라벤더) — 조각마다 다르면 멀리서 얼룩덜룩하다
    float pick = smoothstep(0.15, 0.85, ToyNoise(cell * 0.31 + 3.7)) * 4;
    float3 tint = pick < 1 ? float3(1.10, 0.93, 0.92) : pick < 2 ? float3(1.12, 1.02, 0.90) : pick < 3 ? float3(0.94, 1.06, 1.00) : float3(1.00, 0.93, 1.10);

    // 고운 알갱이 — 한 알이 픽셀보다 작아지면 사라진다
    float2 grainUv = p * 22;
    float fade = saturate(1.5 - 3 * max(fwidth(grainUv.x), fwidth(grainUv.y)));
    float grain = 1 + (ToyNoise(grainUv) - 0.5) * 0.10 * fade;
    return color * lerp(1, tint * groove * grain, strength);
}

float3 ToyWood(float3 color, float2 p, float scale, float strength)
{
    // 굵고 연한 결: x를 따라 흐르고 천천히 휜다
    float wave = ToyNoise(float2(p.x * 0.7, p.y * 1.3)) * 1.6;
    float t = p.y / scale + wave;
    float band = smoothstep(0.25, 0.75, abs(frac(t) - 0.5) * 2);
    float fade = saturate(1.5 - 2 * fwidth(p.y / scale));
    return color * lerp(1, lerp(float3(0.90, 0.85, 0.80), float3(1.05, 1.03, 1.0), band), strength * fade);
}

float3 ToyLego(float3 color, float3 positionWS, float3 n, float2 p, float scale, float strength)
{
    // 넓고 부드러운 플라스틱 광 — 위 모서리로 갈수록 밝게
    float3 view = UNITY_MATRIX_V[2].xyz;
    float3 halfway = normalize(view + normalize(float3(-0.4, 0.9, -0.2)));
    float shine = smoothstep(0.55, 1, saturate(dot(n, halfway)));
    color = lerp(color, 1, shine * 0.16 * strength);
    if (abs(n.y) > 0.5) return color;
    // 블록 이음매: 세운 면만, 한 단씩 반 칸 엇갈림
    float row = floor(positionWS.y / scale);
    float2 block = float2(p.x / (scale * 2) + 0.5 * fmod(abs(row), 2), positionWS.y / scale);
    float2 d = abs(frac(block + 0.5) - 0.5) * float2(scale * 2, scale);
    return color * lerp(1, ToyGroove(min(d.x, d.y), ToyPixel(p), 0.014, 0.12, 0.04), strength);
}

float3 ToyClay(float3 color, float3 positionWS, float2 p, float scale, float strength)
{
    // 손으로 누른 듯한 낮은 굴곡, 광택 없음
    float lump = ToyNoise(p / scale) * 0.65 + ToyNoise(p * 2.3 / scale + 7) * 0.35;
    return color * (1 + (lump - 0.5) * 0.16 * strength);
}

void ToySurface_float(float3 Color, float3 PositionWS, float3 NormalWS, float Kind, float Scale, float Strength, out float3 Out)
{
    float3 a = abs(NormalWS);
    // 면이 보는 축을 뺀 두 축 (가로, 세로)
    float2 p = a.y > 0.5 ? PositionWS.xz : a.x > a.z ? PositionWS.zy : PositionWS.xy;
    if (Kind < 0.5) Out = a.y > 0.5 ? ToySponge(Color, p, Scale, Strength) : Color;
    else if (Kind < 1.5) Out = ToyWood(Color, p, Scale, Strength);
    else if (Kind < 2.5) Out = ToyLego(Color, PositionWS, NormalWS, p, Scale, Strength);
    else Out = ToyClay(Color, PositionWS, p, Scale, Strength);
}

#endif
