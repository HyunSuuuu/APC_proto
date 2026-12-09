using MyCSVSystem;
using UnityEngine;

namespace APC.Data
{
    /// <summary>레벨 테이블 (GDD 10.3). 목록 이후 레벨은 공식으로 계산한다.
    /// 2026-12-09: 행은 CSV 패키지가 `Assets/Data/Tables/LevelTable.csv`(Source)에서 채운다 — 행 타입 `LevelTableRow`는 CsvRowCodeGen이 CSV 1 · 2행으로 자동 생성.
    /// Source가 비어 있으면(Tycoon 복사본 등) 에셋에 저장된 행을 그대로 쓴다.</summary>
    [CreateAssetMenu(menuName = "APC/Data/Level Table", fileName = "LevelTable")]
    public sealed class LevelTable : CsvTableAsset<LevelTableRow>
    {
        // GDD 10.3. **M23-4 (2026-11-28)**: xpToNext = 다음 단계까지 **더 벌어야 하는 돈(₩)** `임시`. 건설 타일 레벨은 SiteLayout의 해금 레벨과 맞춘다.
        protected override string OrderColumn => "level";
        protected override string KeyOf(LevelTableRow row) => row.level.ToString();

        protected override void Validate(System.Collections.Generic.IReadOnlyList<LevelTableRow> rows, CsvImportContext context)
        {
            for (var i = 0; i < rows.Count; i++)
                if (rows[i].level != i + 1) context.Error($"LevelTable: level이 1부터 빠짐없이 이어져야 함 ({i + 1}번째 행 = {rows[i].level})");
        }

        [Header("목록 이후 레벨: 기본 + 증가 × (Lv − 목록 길이) — 단위 ₩ (M23-4)")]
        [SerializeField, Min(1)] int overflowBaseXp = 3000; // 목록 이후 3,000씩 `임시`
        [SerializeField, Min(0)] int overflowStepXp;
        [SerializeField, Min(0)] int overflowMaxStaff = 8;

        public int Count => Rows.Count;

        public int GetXpToNext(int level)
        {
            if (level < 1) level = 1;
            if (level <= Rows.Count) return Mathf.Max(1, Rows[level - 1].xpToNext);
            return Mathf.Max(1, overflowBaseXp + overflowStepXp * (level - Rows.Count));
        }

        public int GetMaxStaff(int level)
        {
            if (level < 1) level = 1;
            return level <= Rows.Count ? Rows[level - 1].maxStaff : overflowMaxStaff;
        }

        public string GetUnlockNote(int level)
            => level >= 1 && level <= Rows.Count ? Rows[level - 1].unlockNote : string.Empty;
    }
}
