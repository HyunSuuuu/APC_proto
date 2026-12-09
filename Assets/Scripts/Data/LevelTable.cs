using System.Collections.Generic;
using UnityEngine;

namespace APC.Data
{
    /// <summary>레벨 테이블 (GDD 10.3). 목록 이후 레벨은 공식으로 계산한다.
    /// 행 타입 `LevelTableRow`는 `Assets/Data/Tables/LevelTable.csv`에서 자동 생성 — CSV가 있으면 `levels`는 CSV 값으로 덮인다 (CsvTables, 2026-12-09).</summary>
    [CreateAssetMenu(menuName = "APC/Data/Level Table", fileName = "LevelTable")]
    public sealed class LevelTable : ScriptableObject
    {
        [SerializeField, Tooltip("0번 = Lv.1. CSV가 있으면 CSV 값으로 덮임")]
        List<LevelTableRow> levels = DefaultLevels();

        [ContextMenu("레벨 표를 GDD 기본값으로 되돌리기")]
        public void ResetLevels() => levels = DefaultLevels();

        // GDD 10.3 (2026-11-18 기획 타임라인 순서). **M23-4 (2026-11-28)**: xpToNext = 다음 단계까지 **더 벌어야 하는 돈(₩)** `임시`. 건설 타일 레벨은 SiteLayout의 해금 레벨과 맞춘다.
        static List<LevelTableRow> DefaultLevels() => new()
        {
            new LevelTableRow { xpToNext = 300, maxStaff = 2, unlockNote = "A 갈색 트럭 · 하차 1칸 · 상차 1칸 · 건설: B보관" },
            new LevelTableRow { xpToNext = 600, maxStaff = 3, unlockNote = "B 초록 트럭 합류 · 건설: 하차 2 · 스테미너 1" },
            new LevelTableRow { xpToNext = 1100, maxStaff = 4, unlockNote = "C 파랑 전자제품 트럭 합류 · 건설: 상차 2 · C보관 · 구루마 · 스테미너 2" },
            new LevelTableRow { xpToNext = 1500, maxStaff = 5, unlockNote = "D 보라 가구 트럭 합류 · 건설: D보관 · 하차 트럭 2단계 · 지게차 알바" },
            new LevelTableRow { xpToNext = 2000, maxStaff = 6, unlockNote = "건설: 상차 3 · A보관 2 · 롤테이너 · 스테미너 3" },
            new LevelTableRow { xpToNext = 2500, maxStaff = 7, unlockNote = "" },
            new LevelTableRow { xpToNext = 3000, maxStaff = 8, unlockNote = "" },
        };

        [Header("목록 이후 레벨: 기본 + 증가 × (Lv − 목록 길이) — 단위 ₩ (M23-4)")]
        [SerializeField, Min(1)] int overflowBaseXp = 3000; // 목록 이후 3,000씩 `임시`
        [SerializeField, Min(0)] int overflowStepXp;
        [SerializeField, Min(0)] int overflowMaxStaff = 8;

        public int Count => levels.Count;

        public int GetXpToNext(int level)
        {
            if (level < 1) level = 1;
            if (level <= levels.Count) return Mathf.Max(1, levels[level - 1].xpToNext);
            return Mathf.Max(1, overflowBaseXp + overflowStepXp * (level - levels.Count));
        }

        public int GetMaxStaff(int level)
        {
            if (level < 1) level = 1;
            return level <= levels.Count ? levels[level - 1].maxStaff : overflowMaxStaff;
        }

        public string GetUnlockNote(int level)
            => level >= 1 && level <= levels.Count ? levels[level - 1].unlockNote : string.Empty;
    }
}
