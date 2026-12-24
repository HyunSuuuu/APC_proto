using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 물방울 고리 게이지 (2026-12-24 사용자 `확정`, <see cref="ShelfPanel"/>): 홈에 채운 고리 + 가운데 볼록 단추를 메시 하나로 그린다.
    /// 양 끝(둥근 물방울)이 가까워지면 표면장력처럼 잘록한 목으로 이어지고, 100%면 이음매 없는 고리.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class DropletDial : MaskableGraphic
    {
        const float Radius = 46f, Half = 8.5f; // 고리 가운데 반지름 · 두께 반 (샘플 px)
        /// <summary>두 물방울 중심 거리가 지름의 이 배보다 가까우면 달라붙는다 `임시`.</summary>
        const float BridgeReach = 2f;
        /// <summary>가득 차기 직전까지 남겨 두는 틈 (물방울 지름의 배) — 97%에서도 잘록한 목이 보이게 `임시`.</summary>
        const float Rest = 0.5f;

        static readonly Color32 Rim = new(0xD9, 0xCB, 0xB5, 255), Groove = new(0xEB, 0xE3, 0xD6, 255), Shine = new(255, 255, 255, 153);
        static readonly Color32[] Edges = { new(0x6C, 0xC0, 0x94, 255), new(0xDF, 0xAE, 0x33, 255), new(0xDB, 0x74, 0x80, 255) };
        static readonly Color32[] Marks = { new(0x3D, 0x94, 0x6B, 255), new(0xA8, 0x74, 0x1A, 255), new(0xDB, 0x5C, 0x61, 255) };
        static readonly Vector2[] Check = { new(-9.5f, 0f), new(-2.7f, -7.4f), new(10.8f, 8.1f) };
        static readonly Vector2[] Bang = { new(0f, 12f), new(0f, -2.7f) }, BangDot = { new(0f, -11.4f), new(0f, -11.6f) };
        static readonly Vector2[] Minus = { new(-10.8f, 0f), new(10.8f, 0f) };

        [SerializeField, Range(0f, 1f), Tooltip("찬 비율 — 편집 화면 미리보기, Play 중엔 패널이 넣음")] float fill = 0.6f;
        [SerializeField, Range(0, 2), Tooltip("0 여유 · 1 60%부터 · 2 거의 참 (미리보기)")] int level = 1;

        public void Show(float ratio, int state)
        {
            ratio = Mathf.Clamp01(ratio);
            if (ratio == fill && state == level) return;
            fill = ratio;
            level = state;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var c = GetPixelAdjustedRect().center;
            Color32 main = ShelfSign.Fill(level);
            UIMesh.Annulus(vh, c, Radius + 12f, Radius - 12f, Rim, 96);
            UIMesh.Annulus(vh, c + Vector2.down * 2.5f, Radius + 9.5f, Radius - 9.5f, Groove, 96);
            if (fill > 0f)
            {
                Liquid(vh, c + Vector2.down * 3.5f, Radius, Half, fill, Edges[level]);
                Liquid(vh, c + Vector2.up * 0.5f, Radius, Half, fill, main);
                // 반짝임도 100%면 끊김 없이
                if (fill >= 1f) Liquid(vh, c + Vector2.up * 0.5f, Radius + 4f, 1.75f, 1f, Shine);
                else if (fill > 0.06f) Liquid(vh, c + Vector2.up * 0.5f, Radius + 4f, 1.75f, fill - 0.03f, Shine);
            }
            UIMesh.Ellipse(vh, c + Vector2.down * 5f, 25f, 25f, Edges[level]);
            UIMesh.Ellipse(vh, c, 25f, 25f, main);
            UIMesh.Ellipse(vh, c + new Vector2(-6f, 16f), 9f, 3.5f, Shine);
            if (level == 0) UIMesh.Stroke(vh, Check, 3, 6.7f, Marks[0]);
            else if (level == 2) UIMesh.Stroke(vh, Minus, 2, 6.7f, Marks[2]);
            else
            {
                UIMesh.Stroke(vh, Bang, 2, 6.7f, Marks[1]);
                UIMesh.Stroke(vh, BangDot, 2, 6.7f, Marks[1]);
            }
        }

        /// <summary>
        /// 두 물방울(반지름 half, 중심 거리 gap) 사이 s 자리의 두께 반. 멀면 둥근 끝 두 개, 가까우면 두 원에 접하는 오목한 호로 이어진 목.
        /// 목은 가까울수록 굵어지고, 두 원이 겹친 두께보다 늘 굵으며, 거리 0에서 half와 같아 이음매가 없다.
        /// </summary>
        public static float HalfWidth(float s, float gap, float half)
        {
            var left = s < half ? Mathf.Sqrt(half * half - s * s) : 0f;
            var right = gap - s < half ? Mathf.Sqrt(half * half - (gap - s) * (gap - s)) : 0f;
            var cap = Mathf.Max(left, right);
            var reach = gap / (2f * half * BridgeReach);
            if (reach >= 1f) return cap;
            if (gap < half * 0.02f) return half;
            var overlap = gap / (2.04f * half);
            var neck = half * Mathf.Max(1f - reach * reach, Mathf.Sqrt(Mathf.Max(0f, 1f - overlap * overlap)));
            var middle = gap * 0.5f;
            var r = (middle * middle - half * half + neck * neck) / (2f * (half - neck)); // 두 원에 바깥으로 접하는 호
            var x = Mathf.Abs(s - middle);
            return x < middle * r / (half + r) ? neck + r - Mathf.Sqrt(r * r - x * x) : cap;
        }

        const int GapSamples = 64;

        /// <summary>12시에서 시계 방향으로 ratio만큼 채운 띠. 빈 쪽은 물방울 끝 둘 또는 이어진 목.</summary>
        static void Liquid(VertexHelper vh, Vector2 center, float radius, float half, float ratio, Color32 color)
        {
            if (ratio >= 1f)
            {
                UIMesh.Annulus(vh, center, radius + half, radius - half, color, 96);
                return;
            }
            var length = 2f * Mathf.PI * radius;
            var filled = Mathf.Max(0f, length * ratio - 2f * half * Rest * Mathf.Clamp01((1f - ratio) * 100f)); // 마지막 1%에서 틈이 메워진다
            var gap = length - filled;
            var solid = Mathf.Max(2, Mathf.CeilToInt(ratio * 96f));
            var start = vh.currentVertCount;
            for (var i = 0; i <= solid; i++) Add(filled * i / solid, half);
            var bridged = gap < 2f * half * BridgeReach;
            var end = Mathf.Min(half, gap * 0.5f);
            for (var i = 1; i <= GapSamples; i++)
            {
                // 이어졌으면 고르게, 떨어졌으면 두 둥근 끝에만 촘촘히 (가운데는 두께 0)
                var k = GapSamples / 2;
                var s = bridged ? gap * i / GapSamples
                    : i <= k ? end * Mathf.Sin(Mathf.PI * 0.5f * i / k)
                    : gap - end * Mathf.Cos(Mathf.PI * 0.5f * (i - k) / k);
                Add(filled + s, HalfWidth(s, gap, half));
            }
            for (var i = 0; i < solid + GapSamples; i++)
            {
                if (!bridged && i == solid + GapSamples / 2) continue; // 떨어진 두 끝 사이 (두께 0이어도 점이 찍힌다)
                var a = start + i * 2;
                vh.AddTriangle(a, a + 2, a + 3);
                vh.AddTriangle(a, a + 3, a + 1);
            }

            void Add(float s, float width)
            {
                var angle = Mathf.PI * 0.5f - s / radius;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                vh.AddVert(center + dir * (radius + width), color, Vector4.zero);
                vh.AddVert(center + dir * (radius - width), color, Vector4.zero);
            }
        }
    }
}
