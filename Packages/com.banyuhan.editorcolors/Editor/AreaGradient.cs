using UnityEditor;
using UnityEngine;

namespace EditorColors
{
    /// <summary>영역 표시용 가로 그라데이션 (왼쪽 진하게 → 오른쪽 투명) + 왼쪽 띠. Project 폴더 영역 · Hierarchy 구분선 영역이 같이 쓴다.</summary>
    static class AreaGradient
    {
        static Texture2D ramp;

        public static void Draw(Rect r, Color c, float strength = 1f, bool edge = true)
        {
            if (ramp == null)
            {
                ramp = new Texture2D(128, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                for (int x = 0; x < 128; x++)
                {
                    float t = x / 127f;
                    float a = t < 0.55f ? Mathf.Lerp(0.34f, 0.14f, t / 0.55f) : Mathf.Lerp(0.14f, 0f, (t - 0.55f) / 0.45f);
                    ramp.SetPixel(x, 0, new Color(1, 1, 1, a));
                }
                ramp.Apply();
            }
            var tint = new Color(c.r, c.g, c.b, strength);
            GUI.DrawTexture(r, ramp, ScaleMode.StretchToFill, true, 0, tint, 0, 0);
            if (edge) EditorGUI.DrawRect(new Rect(r.x, r.y, 3, r.height), c);
        }
    }
}
