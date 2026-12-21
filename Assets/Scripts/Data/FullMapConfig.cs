using UnityEngine;

namespace APC.Data
{
    /// <summary>전체 맵 프로토타입(NewGame) 값: 6 × 6 → 8 × 8 → 10 × 10, 상하차 상한. 설계 = `Document/Full_설계.md`.</summary>
    [CreateAssetMenu(menuName = "APC/Data/Full Map Config", fileName = "FullMapConfig")]
    public sealed class FullMapConfig : ScriptableObject
    {
        /// <summary>가장 넓을 때 한 변 (칸).</summary>
        public const int Size = 10;
        /// <summary>전체 맵의 레벨 (해금은 땅 단계와 돈으로만 — 옛 15레벨 것이 모두 열린 상태).</summary>
        public const int Level = 15;

        [SerializeField, Tooltip("하차 최대 개수 (땅 단계마다)")] int[] unloadCaps = { 2, 4, 6 };
        [SerializeField, Tooltip("상차 최대 개수 — 4색 합 (땅 단계마다)")] int[] loadCaps = { 4, 6, 8 };

        [SerializeField, Tooltip("메인 직무(하차 · 보관 · 상차)마다 최대 알바")] int mainStaff = 10;
        [SerializeField, Tooltip("냉동 · 온실이 열리면 창고마다 보관 · 상차에 더해지는 알바")] int annexStaff = 10;

        /// <summary>칸(1 ~ 10)이 열리는 땅 단계: 3 ~ 8 = 1, 2 · 9 = 2, 1 · 10 = 3.</summary>
        public static int StageOfCell(int row, int column)
        {
            var edge = Mathf.Min(Mathf.Min(row, column), Size + 1 - Mathf.Max(row, column)); // 바깥 끝에서 몇 번째 줄 (1 = 맨 끝)
            return Mathf.Clamp(4 - edge, 1, 3);
        }

        /// <summary>그 벽에 붙는 것의 최대 개수 (북 = 하차, 남 = 상차).</summary>
        public int DockCap(WallMount mount, int stage)
        {
            var caps = mount == WallMount.North ? unloadCaps : loadCaps;
            return caps[Mathf.Clamp(stage - 1, 0, caps.Length - 1)];
        }

        /// <summary>그 직무의 최대 알바. 냉동 · 온실이 열리면 보관 · 상차가 늘어난다. 분류는 랜드마크가 하므로 0.</summary>
        public int StaffCap(StaffRole role, bool cold, bool green) => role switch
        {
            StaffRole.Unload => mainStaff,
            StaffRole.Sort or StaffRole.Pick => mainStaff + (cold ? annexStaff : 0) + (green ? annexStaff : 0),
            _ => 0,
        };
    }
}
