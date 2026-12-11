using MyCSVSystem;
using UnityEngine;

namespace APC.Data
{
    /// <summary>레벨 테이블 (GDD 10.3). M46-1 (2026-12-11): 레벨 = 장 — 조건 · 비용은 SiteLayout.Stages, 여기엔 레벨업 배너 해금 메모만.
    /// 2026-12-09: 행은 CSV 패키지가 `Assets/Data/Tables/LevelTable.csv`(Source)에서 채운다 — 행 타입 `LevelTableRow`는 CsvRowCodeGen이 CSV 1 · 2행으로 자동 생성.
    /// Source가 비어 있으면(Tycoon 복사본 등) 에셋에 저장된 행을 그대로 쓴다.</summary>
    [CreateAssetMenu(menuName = "APC/Data/Level Table", fileName = "LevelTable")]
    public sealed class LevelTable : CsvTableAsset<LevelTableRow>
    {
        protected override string OrderColumn => "level";
        protected override string KeyOf(LevelTableRow row) => row.level.ToString();

        protected override void Validate(System.Collections.Generic.IReadOnlyList<LevelTableRow> rows, CsvImportContext context)
        {
            for (var i = 0; i < rows.Count; i++)
                if (rows[i].level != i + 1) context.Error($"LevelTable: level이 1부터 빠짐없이 이어져야 함 ({i + 1}번째 행 = {rows[i].level})");
        }

        public int Count => Rows.Count;

        public string GetUnlockNote(int level)
            => level >= 1 && level <= Rows.Count ? Rows[level - 1].unlockNote : string.Empty;
    }
}
