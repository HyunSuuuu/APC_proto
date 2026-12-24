using APC.UI;
using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>물방울 고리(`DropletDial.HalfWidth`) 자가 점검: 멀면 떨어져 있고, 가까울수록 목이 굵어지며, 끝에서 이음매가 없다. 두께가 튀는 곳도 없다.</summary>
    static class DropletDialSelfTest
    {
        [MenuItem("APC/Test/물방울 게이지 자가 점검")]
        static void Run()
        {
            const float half = 8.5f;
            var ok = DropletDial.HalfWidth(20f, 40f, half) == 0f; // 멀면 가운데가 빈다
            var last = 0f;
            for (var gap = 36f; gap >= 0f; gap -= 0.05f)
            {
                var neck = DropletDial.HalfWidth(gap * 0.5f, gap, half);
                ok &= neck >= last - 0.001f && neck <= half + 0.001f;
                last = neck;
                var before = DropletDial.HalfWidth(0f, gap, half);
                ok &= Mathf.Abs(before - half) < 0.01f;
                for (var i = 1; i <= 400; i++)
                {
                    var width = DropletDial.HalfWidth(gap * i / 400f, gap, half);
                    ok &= !float.IsNaN(width) && width >= 0f && width <= half + 0.001f && Mathf.Abs(width - before) < 1.5f;
                    before = width;
                }
            }
            ok &= Mathf.Abs(last - half) < 0.01f;
            if (ok) Debug.Log("[물방울 게이지] 자가 점검 통과");
            else Debug.LogError("[물방울 게이지] 자가 점검 실패");
        }
    }
}
