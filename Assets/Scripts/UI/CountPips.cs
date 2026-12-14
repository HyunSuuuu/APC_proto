using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 산 개수 표시 5칸 (2026-12-14 사용자): 1개마다 한 칸씩 다음 색으로 칠한다 — 0 ~ 5개 = 흰 → 빨강, 6 ~ 10개 = 빨강 → 노랑, 그 뒤 초록 · 파랑 · 보라, 다시 빨강부터.
    /// 구역 카드(ZoneShopPanel) · 오브젝트 카드(ObjectShopPanel)가 쓴다. 칸 옆 글자는 부르는 쪽이 `n/최대`로.
    /// </summary>
    public static class CountPips
    {
        public const int Slots = 5;

        // 0 = 빈 칸(흰색), 1부터 한 바퀴(5개)마다 다음 색 `임시`
        static readonly Color[] Colors =
        {
            new(1f, 0.992f, 0.965f), // 흰
            new(0.898f, 0.267f, 0.231f), // 빨강
            new(0.976f, 0.769f, 0.192f), // 노랑
            new(0.369f, 0.698f, 0.322f), // 초록
            new(0.259f, 0.522f, 0.851f), // 파랑
            new(0.592f, 0.396f, 0.788f), // 보라
        };

        /// <summary>테두리 — 흰 칸이 크림색 카드에서 보이게.</summary>
        public static readonly Color Outline = new(0.231f, 0.153f, 0.102f, 0.55f);

        /// <summary>개수 count일 때 slot번째(0 ~ 4) 칸 색.</summary>
        public static Color ColorOf(int count, int slot)
        {
            if (count <= 0) return Colors[0];
            var round = (count - 1) / Slots; // 다 찬 바퀴 수
            var filled = (count - 1) % Slots + 1; // 이번 바퀴에 칠한 칸 수
            var step = slot < filled ? round + 1 : round;
            return step == 0 ? Colors[0] : Colors[(step - 1) % (Colors.Length - 1) + 1];
        }

        /// <summary>칸 이미지 5개를 count에 맞춰 칠한다 (테두리 없으면 붙임).</summary>
        public static void Paint(IReadOnlyList<Image> pips, int count)
        {
            for (var i = 0; i < pips.Count; i++)
            {
                pips[i].color = ColorOf(count, i);
                if (!pips[i].TryGetComponent(out UnityEngine.UI.Outline line)) line = pips[i].gameObject.AddComponent<UnityEngine.UI.Outline>();
                line.effectColor = Outline;
                line.effectDistance = new Vector2(1.5f, -1.5f);
            }
        }

#if UNITY_EDITOR
        // 자체 검사 (에디터에서 한 번): 0 = 흰 5, 1 = 빨 1, 5 = 빨 5, 6 = 노 1 + 빨 4, 10 = 노 5, 26 = 빨 1 + 보라 4 (한 바퀴 돌아옴)
        [UnityEditor.InitializeOnLoadMethod]
        static void SelfCheck()
        {
            Debug.Assert(ColorOf(0, 0) == Colors[0] && ColorOf(0, 4) == Colors[0]);
            Debug.Assert(ColorOf(1, 0) == Colors[1] && ColorOf(1, 1) == Colors[0]);
            Debug.Assert(ColorOf(5, 4) == Colors[1]);
            Debug.Assert(ColorOf(6, 0) == Colors[2] && ColorOf(6, 1) == Colors[1]);
            Debug.Assert(ColorOf(10, 4) == Colors[2]);
            Debug.Assert(ColorOf(26, 0) == Colors[1] && ColorOf(26, 1) == Colors[5]);
        }
#endif
    }
}
