using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// UI 정점 색을 위 → 아래 두 색으로 바꾼다 (2026-12-11, 휴게실 토스트 캡슐 바탕). Graphic의 color는 무시한다.
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    public sealed class UIVerticalGradient : BaseMeshEffect
    {
        [SerializeField] Color top = Color.white;
        [SerializeField] Color bottom = Color.gray;

        static readonly System.Collections.Generic.List<UIVertex> Verts = new();

        public void SetColors(Color topColor, Color bottomColor)
        {
            top = topColor;
            bottom = bottomColor;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            vh.GetUIVertexStream(Verts);
            var rect = graphic.rectTransform.rect;
            for (var i = 0; i < Verts.Count; i++)
            {
                var v = Verts[i];
                var t = Mathf.InverseLerp(rect.yMin, rect.yMax, v.position.y);
                Color c = Color.Lerp(bottom, top, t);
                c.a *= v.color.a / 255f;
                v.color = c;
                Verts[i] = v;
            }
            vh.Clear();
            vh.AddUIVertexTriangleStream(Verts);
        }
    }
}
