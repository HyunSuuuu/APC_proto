using APC.Economy;
using APC.Site;
using R3;
using UnityEngine;

namespace APC.Visuals
{
    /// <summary>
    /// 시간대 조명 (2026-11-30): 방향광 · 주변광은 늘 낮 그대로 두고, 후처리 `Hidden/APC/DayTint`(Full Screen Pass)가
    /// 건물(SiteGrid 열린 칸) 밖 픽셀엔 실외 색, 안 픽셀엔 실내 색을 곱한다. 칸 마스크는 점 샘플링이라 벽 경계에서 안팎 색이 섞이지 않는다.
    /// 실외 = 파트(오전 · 오후 · 새벽) 색, `transitionSeconds` 동안 바뀜. 실내 = 늘 흰색(낮), 파산이면 `EconomyConfig.BankruptLight` — 페이드 없이 한 번에 (M26-6).
    /// 씬에 없으면 PartService가 붙인다.
    /// </summary>
    public sealed class DayLighting : MonoBehaviour
    {
        /// <summary>디버그: 0 = 파트 따름, 1 · 2 · 3 = 그 시간대로 고정.</summary>
        public static int ForcePart;

        static readonly int ExteriorId = Shader.PropertyToID("_DayExteriorShade");
        static readonly int InteriorId = Shader.PropertyToID("_DayInteriorShade");
        static readonly int MaskId = Shader.PropertyToID("_DayInteriorMask");
        static readonly int MaskStId = Shader.PropertyToID("_DayInteriorMaskST");

        [SerializeField, Tooltip("실외 오전 · 오후 · 새벽 색 (화면 색에 곱함) `임시`")]
        Color[] exteriorTints = { Color.white, new Color(1f, 0.82f, 0.65f), new Color(0.35f, 0.42f, 0.65f) };
        [SerializeField, Min(0f), Tooltip("실외 시간대가 바뀌는 데 걸리는 시간 (초) `임시`")] float transitionSeconds = 4f;

        Color exterior = Color.white;
        Texture2D mask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => ForcePart = 0;

        void Start()
        {
            exterior = ExteriorTarget();
            BuildMask();
            var grid = SiteGrid.Instance;
            if (grid != null) grid.OnUnlocked.Subscribe(_ => BuildMask()).AddTo(this);
        }

        void Update()
        {
            var target = ExteriorTarget();
            var step = transitionSeconds > 0f ? Time.deltaTime / transitionSeconds : 1f;
            exterior = new Color(Mathf.MoveTowards(exterior.r, target.r, step), Mathf.MoveTowards(exterior.g, target.g, step), Mathf.MoveTowards(exterior.b, target.b, step), 1f);
            var parts = PartService.Instance;
            var interior = parts != null && parts.Bankrupt ? Color.white * Core.GameManager.Instance.Database.Economy.BankruptLight : Color.white;
            Shader.SetGlobalColor(ExteriorId, Color.white - exterior.linear); // 전역 색은 linear로 (TechStack 5.7b)
            Shader.SetGlobalColor(InteriorId, Color.white - interior); // 파산 배율은 색이 아니라 밝기 배율 — 그대로
        }

        Color ExteriorTarget()
        {
            var parts = PartService.Instance;
            var part = ForcePart > 0 ? ForcePart : parts != null ? parts.Part.CurrentValue : 1;
            return exteriorTints[Mathf.Clamp(part, 1, 3) - 1]; // 0(시작 전) = 오전
        }

        /// <summary>열린 칸 = 1인 마스크 (칸 1개 = 텍셀 1개, 둘레 1칸 여백 = 0).</summary>
        void BuildMask()
        {
            var grid = SiteGrid.Instance;
            if (grid == null || grid.OpenedCells.Count == 0) return;
            int minCol = int.MaxValue, minRow = int.MaxValue, maxCol = int.MinValue, maxRow = int.MinValue;
            foreach (var c in grid.OpenedCells)
            {
                minCol = Mathf.Min(minCol, c.x); maxCol = Mathf.Max(maxCol, c.x);
                minRow = Mathf.Min(minRow, c.y); maxRow = Mathf.Max(maxRow, c.y);
            }
            int w = maxCol - minCol + 3, h = maxRow - minRow + 3;
            if (mask == null || mask.width != w || mask.height != h)
            {
                if (mask != null) Destroy(mask);
                mask = new Texture2D(w, h, TextureFormat.R8, false) { name = "DayInteriorMask", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }
            var pixels = new Color32[w * h];
            foreach (var c in grid.OpenedCells) pixels[(c.y - minRow + 1) * w + (c.x - minCol + 1)] = new Color32(255, 255, 255, 255);
            mask.SetPixels32(pixels);
            mask.Apply(false);

            // SiteGrid.WorldToCell: 열 = floor(x/size + 0.5), 행 = 1 + floor(-z/size + 0.5)
            var size = grid.CellCenter(new Vector2Int(1, 0)).x - grid.CellCenter(Vector2Int.zero).x;
            Shader.SetGlobalTexture(MaskId, mask);
            Shader.SetGlobalVector(MaskStId, new Vector4(1f / (size * w), (1.5f - minCol) / w, -1f / (size * h), (2.5f - minRow) / h));
        }

        void OnDestroy()
        {
            Shader.SetGlobalColor(ExteriorId, Color.clear);
            Shader.SetGlobalColor(InteriorId, Color.clear);
            if (mask != null) Destroy(mask);
        }
    }
}
