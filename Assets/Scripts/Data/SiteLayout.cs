using System;
using System.Collections.Generic;
using APC.Site;
using UnityEngine;
using UnityEngine.Serialization;

namespace APC.Data
{
    /// <summary>
    /// 부지 배치 config (GDD 4.2, 9.3): 어떤 모듈을 어디(행 · 열 · 회전)에 붙이고, 몇 레벨에 해금하는지.
    /// R = 행 (R1이 위, 아래로 늘어남), C = 열. 부지는 가로 6 × 세로 4 (R1~R4 × C1~C6, GDD 4.2).
    /// 확장은 레벨이 되면 해금 발판이 나타나고, 돈을 채우면 붙는다 (SiteUnlocker). 하차 · 상차장은 가장자리 모듈이라 회전으로 주차장 방향을 정한다.
    /// </summary>
    [CreateAssetMenu(menuName = "APC/Data/Site Layout", fileName = "SiteLayout")]
    public sealed class SiteLayout : ScriptableObject
    {
        [Serializable]
        public struct ModulePlacement
        {
            [Tooltip("배치 이름 (예: StoreB) — 세이브 · 튜토리얼 · 회사 shelfAreaId가 이 값으로 찾음, 바꾸지 않음")] public string id;
            [Tooltip("붙일 모듈 프리팹 (SiteModule)")] public SiteModule module;
            [Min(1), Tooltip("모듈이 차지하는 칸 중 왼쪽 위 칸의 행")] public int row;
            [Min(0), Tooltip("모듈이 차지하는 칸 중 왼쪽 위 칸의 열")] public int column;
            [Tooltip("Y 회전 (0 / 90 / 180 / 270). 하차 · 상차장 모듈은 로컬 −x가 주차장(바깥) 쪽: 0 = 서, 90 = 북, 180 = 동, 270 = 남")] public int rotation;
            [Tooltip("처음부터 열려 있는 모듈")] public bool isStartArea;
            [Min(1), Tooltip("이 레벨이 되면 해금 발판이 나타난다")] public int unlockLevel;
            [Min(0), Tooltip("해금 발판 비용 (보유 재화)")] public int cost;
            [Tooltip("다른 배치의 id를 적으면 그 배치가 해금될 때 같이 해금된다 (ㄱ자 구역 등). 이때 이 배치의 시작 여부 · 레벨은 쓰지 않는다. 비워 두면 자기 레벨로 해금")]
            public string unlockWith;
            [Tooltip("화면에 보이는 이름 — 괄호 앞까지만 씀 (예: \"선반 구역 B (…)\" → 선반 구역 B). 비우면 id")] public string content;
            [Min(0), Tooltip("빈 공간 칸: 이 장이 되면 열린다 (M28-1). 0 · 1 = 처음부터 (isStartArea와 같이 씀)")] public int stage;

            /// <summary>다른 배치와 같이 해금되는 배치인가.</summary>
            public bool IsLinked => !string.IsNullOrEmpty(unlockWith);
        }

        [SerializeField, Min(1f), Tooltip("칸 한 변의 길이 (m). 모듈 프리팹이 이 크기로 만들어지므로 바꾸면 모듈도 다시 만들어야 한다")] float cellSize = 10f;

        [SerializeField, FormerlySerializedAs("cells"), Tooltip("모듈 배치 목록 — 한 줄 = 모듈 하나 (칸 · 회전 · 해금 레벨 · 비용)")] List<ModulePlacement> modules = DefaultModules();

        /// <summary>배경 모듈 배치 (M14-7): 부지 밖 칸에 처음부터 놓는 장식 (주차장 바닥 · 도로 · 잔디). 걸을 수 없음, 해금 없음.</summary>
        [System.Serializable]
        public struct BackgroundPlacement
        {
            [Tooltip("배경 프리팹 (칸 하나 크기, 가운데 = 원점)")] public GameObject prefab;
            [Tooltip("행 (부지 1~4, 바깥은 0 이하 · 5 이상도 됨)")] public int row;
            [Tooltip("열 (부지 1~6, 바깥은 0 이하 · 7 이상도 됨)")] public int column;
            [Tooltip("Y 회전 (0 / 90 / 180 / 270). 주차장 바닥은 그 칸을 쓰는 시작 하차 · 상차 모듈과 같은 회전")] public int rotation;
        }

        [SerializeField, Tooltip("배경 모듈 (M14-7). SiteBackground가 시작할 때 놓는다")] List<BackgroundPlacement> background = new();

        /// <summary>장 (M28-1, 기획 발표 PPT): 부지 크기 · 다음 장으로 넘어가는 조건. 0번 = 1장.</summary>
        [Serializable]
        public struct Stage
        {
            [Tooltip("부지 크기 (x = 열, y = 행). 왼쪽 위 = (1, 1)")] public Vector2Int size;
            [Min(0), Tooltip("이 장으로 넘어오는 데 필요한 누적 번 돈 (₩) `임시`")] public int earnedRequired;
            [Min(0), Tooltip("이 장으로 넘어오는 확장 비용 = 사장실 저금통에 넣을 돈 (₩) `임시`")] public int cost;
        }

        [SerializeField, Tooltip("장 목록 (M28-1). 비어 있으면 장 확장 없음 (옛 부지)")] List<Stage> stages = new();

        /// <summary>최대 부지 한 변 (칸). 칸마다 모듈 오브젝트가 있어 수백 칸이 넘으면 기기가 느려진다 (2026-12-14 사용자 — 상한만, 큰 맵 최적화는 안 함).</summary>
        public const int MaxSiteSize = 300;

        [Header("장 자동 확장 (2026-12-14 사용자)")]
        [SerializeField, Tooltip("최대 부지 크기 (x = 열, y = 행, 최대 300 × 300). 장 표 마지막 크기보다 크면 그 뒤 장을 공식으로 만든다 — 오른쪽 한 줄 · 위 한 줄 번갈아. 표보다 작으면 넘는 장을 뺀다")]
        Vector2Int maxSize = new(MaxSiteSize, MaxSiteSize);
        [SerializeField, Min(1f), Tooltip("표 뒤 장마다 확장 비용 배율 (앞 장 × 이 값) `임시`")] float stageCostGrowth = 1.5f;
        [SerializeField, Min(1f), Tooltip("표 뒤 장마다 누적 번 돈 조건 배율 (앞 장 × 이 값) `임시`")] float stageEarnedGrowth = 1.5f;

        /// <summary>모듈 종류별 최대 구매 개수 (2026-12-14 사용자). 같은 id 앞부분 = 같은 종류 (컴퓨터 `구역` 탭 카드 하나).</summary>
        [Serializable]
        public struct ModuleLimit
        {
            [Tooltip("배치 id 앞부분 — Store · In · Out · Rest · Scan · ForkliftZone. 뒤는 숫자거나 없음 (Store3 · Scan)")] public string idPrefix;
            [Min(0), Tooltip("최대 개수 (시작 세트로 받는 것 포함). 표(Modules)에 적힌 것보다 많으면 나머지는 마지막 줄을 복사해 만든다, 적으면 해금 레벨 낮은 것부터 이만큼만 판다")] public int maxCount;
            [Min(1f), Tooltip("표 뒤 추가분 가격 = 앞 단계 가격 × 이 값 `임시`")] public float costGrowth;
        }

        [SerializeField, Tooltip("모듈 종류별 최대 개수 (2026-12-14). 목록에 없는 종류는 표에 적힌 만큼")] List<ModuleLimit> moduleLimits = new();

        public IReadOnlyList<ModuleLimit> ModuleLimits => moduleLimits;

        // 실행 중 만든 것 — 에셋에 저장 안 함
        [NonSerialized] List<Stage> allStages;
        [NonSerialized] (int count, Vector2Int max, float cost, float earned) stagesKey;
        [NonSerialized] int tableStages; // allStages 중 표에서 온 장 수
        [NonSerialized] readonly List<ModulePlacement> generated = new(); // 표 뒤 장의 빈 공간 칸
        [NonSerialized] int generatedUpTo;
        [NonSerialized] List<ModulePlacement> combined;
        [NonSerialized] readonly List<ModulePlacement> extraTiers = new(); // 종류별 최대 개수까지 표 뒤 추가분 (Store10 …)
        [NonSerialized] readonly HashSet<string> overLimit = new(); // 최대 개수를 넘어 안 파는 표 배치
        [NonSerialized] readonly HashSet<string> extraIds = new();

        /// <summary>종류(id 앞부분)가 같은가 — 앞부분 뒤는 숫자거나 없음.</summary>
        public static bool IsKind(string id, string prefix)
        {
            if (string.IsNullOrEmpty(prefix) || id == null || !id.StartsWith(prefix, StringComparison.Ordinal)) return false;
            for (var i = prefix.Length; i < id.Length; i++) if (!char.IsDigit(id[i])) return false;
            return true;
        }

        /// <summary>최대 개수를 넘어 상점에서 안 파는 배치인가.</summary>
        public bool IsOverLimit(string id)
        {
            EnsureStages();
            return overLimit.Contains(id);
        }

        /// <summary>표에 없고 최대 개수 때문에 실행 중 만든 추가분인가 (치트 [최종 형태]는 안 지음).</summary>
        public bool IsExtraTier(string id)
        {
            EnsureStages();
            return extraIds.Contains(id);
        }

        // 종류별 최대 개수 → 추가분 · 넘는 것 (상점에 파는 배치 = 시작 구역 · 묶음 · 빈 공간이 아닌 것, SiteExpansion.Catalog와 같은 조건)
        void BuildTiers()
        {
            extraTiers.Clear();
            overLimit.Clear();
            extraIds.Clear();
            foreach (var limit in moduleLimits)
            {
                var tiers = new List<ModulePlacement>();
                foreach (var m in modules)
                    if (IsKind(m.id, limit.idPrefix) && !m.isStartArea && !m.IsLinked && m.module != null && m.module.Kind != SiteModule.ModuleKind.Empty) tiers.Add(m);
                if (tiers.Count == 0) continue;
                tiers.Sort((a, b) => a.unlockLevel.CompareTo(b.unlockLevel)); // List.Sort는 안정 정렬이 아니지만 같은 레벨 순서는 상점도 같은 Sort라 같음
                for (var i = limit.maxCount; i < tiers.Count; i++) overLimit.Add(tiers[i].id);
                var last = tiers[^1];
                var number = 1;
                for (var n = tiers.Count; n < limit.maxCount; n++)
                {
                    string id;
                    do id = limit.idPrefix + ++number; while (TryGetTable(id, out _) || extraIds.Contains(id));
                    last.id = id;
                    last.cost = Grow(last.cost, Mathf.Max(1f, limit.costGrowth));
                    last.content = null;
                    extraTiers.Add(last);
                    extraIds.Add(id);
                }
            }
        }

        bool TryGetTable(string id, out ModulePlacement placement)
        {
            foreach (var m in modules)
            {
                if (m.id != id) continue;
                placement = m;
                return true;
            }
            placement = default;
            return false;
        }

        /// <summary>장 목록 = 표(최대 크기 넘는 장은 뺌) + 최대 크기까지 공식으로 만든 장.</summary>
        public IReadOnlyList<Stage> Stages
        {
            get
            {
                EnsureStages();
                return allStages;
            }
        }

        /// <summary>표에 적힌 장 수 (공식 장 제외) — 치트 [Lv.5] · [최종 형태]가 여기까지만 넓힌다.</summary>
        public int TableStageCount
        {
            get
            {
                EnsureStages();
                return tableStages;
            }
        }

        /// <summary>최대 부지 크기 (1 ~ 300으로 자름).</summary>
        public Vector2Int MaxSize => new(Mathf.Clamp(maxSize.x, 1, MaxSiteSize), Mathf.Clamp(maxSize.y, 1, MaxSiteSize));

        void EnsureStages()
        {
            var key = (stages.Count, maxSize, stageCostGrowth, stageEarnedGrowth);
            if (allStages != null && stagesKey == key) return;
            stagesKey = key;
            allStages = new List<Stage>();
            generated.Clear();
            generatedUpTo = 0;
            combined = null;
            BuildTiers();
            var max = MaxSize;
            foreach (var s in stages)
            {
                if (allStages.Count > 0 && (s.size.x > max.x || s.size.y > max.y)) break; // 첫 장은 늘 남김
                allStages.Add(s);
            }
            tableStages = allStages.Count;
            if (allStages.Count == 0) return; // 장 없는 옛 부지
            var last = allStages[^1];
            while (last.size.x < max.x || last.size.y < max.y)
            {
                var size = last.size;
                if (size.y >= max.y || (size.x <= size.y && size.x < max.x)) size.x++; // 표와 같은 차례: 오른쪽 → 위
                else size.y++;
                last = new Stage { size = size, cost = Grow(last.cost, stageCostGrowth), earnedRequired = Grow(last.earnedRequired, stageEarnedGrowth) };
                allStages.Add(last);
            }
        }

        // shortcut: int 상한에서 멈춤 — 장이 아주 많으면 뒤 장 값이 모두 int.MaxValue, 그때는 공식(더하기 등)을 바꾼다
        static int Grow(int value, float rate) => (int)Math.Min(int.MaxValue, Math.Ceiling(Math.Max(1, value) * (double)rate));

        /// <summary>
        /// 그 장까지 공식 장의 빈 공간 칸 배치를 만든다 (실행 중만, id = Empty_R{행}C{열}). 넓힐 때(SiteExpansion.Expand) 부른다 —
        /// 300 × 300 칸을 한꺼번에 만들지 않게 필요한 장까지만.
        /// </summary>
        public void EnsureStageCells(int stage)
        {
            EnsureStages();
            stage = Mathf.Min(stage, allStages.Count);
            if (stage <= generatedUpTo) return;
            SiteModule empty = null;
            foreach (var m in modules)
                if (m.module != null && m.module.Kind == SiteModule.ModuleKind.Empty) { empty = m.module; break; }
            for (var s = Mathf.Max(generatedUpTo + 1, tableStages + 1); s <= stage; s++)
            {
                var before = StageBounds(s - 1);
                var after = StageBounds(s);
                for (var y = after.yMin; y < after.yMax; y++)
                for (var x = after.xMin; x < after.xMax; x++)
                {
                    if (before.Contains(new Vector2Int(x, y))) continue;
                    generated.Add(new ModulePlacement { id = $"Empty_R{y}C{x}", module = empty, row = y, column = x, unlockLevel = 1, stage = s });
                }
            }
            generatedUpTo = stage;
            combined = null;
        }

        public float CellSize => cellSize;

        /// <summary>배치 목록 = 에셋 표 + 실행 중 만든 공식 장 빈 공간 칸.</summary>
        public IReadOnlyList<ModulePlacement> Modules
        {
            get
            {
                EnsureStages();
                if (generated.Count == 0 && extraTiers.Count == 0) return modules;
                if (combined == null || combined.Count != modules.Count + extraTiers.Count + generated.Count)
                {
                    combined = new List<ModulePlacement>(modules.Count + extraTiers.Count + generated.Count);
                    combined.AddRange(modules);
                    combined.AddRange(extraTiers);
                    combined.AddRange(generated);
                }
                return combined;
            }
        }
        public IReadOnlyList<BackgroundPlacement> Background => background;

        public bool TryGetPlacement(string id, out ModulePlacement placement)
        {
            foreach (var m in Modules)
            {
                if (m.id != id) continue;
                placement = m;
                return true;
            }
            placement = default;
            return false;
        }

        /// <summary>
        /// 같이 해금되는 묶음의 대표 id (자기 조건으로 해금되는 배치). unlockWith 사슬을 따라 올라간다.
        /// 대표 배치의 isStartArea · unlockLevel · cost가 묶음 전체에 적용된다.
        /// </summary>
        public string GetUnlockRoot(string id)
        {
            var current = id;
            for (var guard = 0; guard <= modules.Count; guard++)
            {
                if (!TryGetPlacement(current, out var placement) || !placement.IsLinked) return current;
                current = placement.unlockWith;
            }
            Debug.LogWarning($"[SiteLayout] '{id}'의 unlockWith가 순환합니다.", this);
            return id;
        }

        /// <summary>대표 id와 같이 해금되는 배치 id 전부 (대표 포함). 묶인 배치에 또 묶인 배치도 포함한다.</summary>
        public List<string> GetUnlockGroup(string rootId)
        {
            var group = new List<string> { rootId };
            for (var i = 0; i < group.Count; i++)
            {
                foreach (var m in modules)
                {
                    if (m.unlockWith == group[i] && !group.Contains(m.id)) group.Add(m.id);
                }
            }
            return group;
        }

        /// <summary>화면에 보일 배치 이름 = content의 괄호 앞부분 (예: "선반 구역 B"). 없으면 id.</summary>
        public string GetDisplayName(string id)
        {
            if (!TryGetPlacement(id, out var placement) || string.IsNullOrEmpty(placement.content)) return id;
            var paren = placement.content.IndexOf('(');
            return paren > 0 ? placement.content.Substring(0, paren).Trim() : placement.content;
        }

        /// <summary>처음부터 열려 있는가 (묶인 배치는 대표를 따른다).</summary>
        public bool IsStartOpen(ModulePlacement placement)
            => TryGetPlacement(GetUnlockRoot(placement.id), out var root) && root.isStartArea;

        /// <summary>
        /// 그 장까지 열리는 칸 범위 (x = 열, y = 행) = 장 1 ~ stage 배치의 칸을 모두 감싼 사각형.
        /// 부지는 오른쪽 · 아래로 넓어진다 (M52-4, 2026-12-15 사용자 — 맨 위 행 = 3 × 1 사무실. 2026-12-11 ~ 12-15는 위 · 오른쪽) — 범위를 size로 계산하지 않는다.
        /// </summary>
        public RectInt StageBounds(int stage)
        {
            EnsureStages();
            if (stage > tableStages && tableStages > 0)
            {
                // 공식 장: 표 마지막 장에서 오른쪽(열 +) · 아래(행 +)로 크기만큼 (M52-4)
                var table = StageBounds(tableStages);
                var size = allStages[Mathf.Min(stage, allStages.Count) - 1].size;
                return new RectInt(table.xMin, table.yMin, size.x, size.y);
            }
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            foreach (var placement in modules)
            {
                if (placement.stage < 1 || placement.stage > stage) continue;
                foreach (var cell in GetCells(placement))
                {
                    minX = Mathf.Min(minX, cell.x); maxX = Mathf.Max(maxX, cell.x);
                    minY = Mathf.Min(minY, cell.y); maxY = Mathf.Max(maxY, cell.y);
                }
            }
            return minX > maxX ? new RectInt(1, 1, 0, 0) : new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        /// <summary>배치가 차지하는 칸들 (x = 열, y = 행). 회전을 반영한다.</summary>
        public static List<Vector2Int> GetCells(ModulePlacement placement)
        {
            var size = RotatedSize(placement.module != null ? placement.module.Size : Vector2Int.one, placement.rotation);
            var cells = new List<Vector2Int>(size.x * size.y);
            for (var r = 0; r < size.y; r++)
            for (var c = 0; c < size.x; c++)
                cells.Add(new Vector2Int(placement.column + c, placement.row + r));
            return cells;
        }

        /// <summary>칸 (행, 열)의 중심 월드 좌표.</summary>
        public Vector3 CellCenter(int row, int column) => new(column * cellSize, 0f, -(row - 1) * cellSize);

        /// <summary>회전을 반영한 모듈 크기 (칸).</summary>
        public static Vector2Int RotatedSize(Vector2Int size, int rotation)
            => Mathf.Abs(rotation / 90) % 2 == 1 ? new Vector2Int(size.y, size.x) : size;

        public static Quaternion GetRotation(ModulePlacement placement) => Quaternion.Euler(0f, placement.rotation, 0f);

        /// <summary>모듈 루트가 놓일 위치 (차지하는 칸들의 중심).</summary>
        public Vector3 GetModuleCenter(ModulePlacement placement, Vector2Int moduleSize)
        {
            var size = RotatedSize(moduleSize, placement.rotation);
            return CellCenter(placement.row, placement.column)
                   + new Vector3((size.x - 1) * 0.5f * cellSize, 0f, -(size.y - 1) * 0.5f * cellSize);
        }

#if UNITY_EDITOR
        /// <summary>unlockWith에 없는 id나 자기 자신을 적으면 알린다.</summary>
        void OnValidate()
        {
            allStages = null; // 인스펙터에서 바꾸면 공식 장 · 추가분을 다시 만든다
            foreach (var m in modules)
            {
                if (!m.IsLinked) continue;
                if (m.unlockWith == m.id) Debug.LogWarning($"[SiteLayout] '{m.id}'의 unlockWith가 자기 자신입니다.", this);
                else if (!TryGetPlacement(m.unlockWith, out _)) Debug.LogWarning($"[SiteLayout] '{m.id}'의 unlockWith '{m.unlockWith}' 배치가 없습니다.", this);
            }
        }
#endif

        /// <summary>배치 목록을 GDD 기본값으로 되돌린다 (모듈 참조는 Build Site가 채움).</summary>
        [ContextMenu("배치 목록을 GDD 기본값으로 되돌리기 (모듈 참조는 Build Site가 채움)")]
        public void ResetModules() => modules = DefaultModules();

        // Lv.1 빈 공간 7칸 (행, 열) — 처음부터 열림. id = Empty_R{행}C{열}. (3,2)는 스캔 모듈 (2026-11-24)
        static readonly Vector2Int[] EmptyRowColumns = { new(1, 1), new(1, 2), new(1, 3), new(2, 2), new(2, 3), new(3, 4), new(4, 3), new(4, 4) }; // (1,3) = 옛 쓰레기장 (M23-1)

        /// <summary>빈 공간 배치 id (기본 모듈 배정용).</summary>
        public static IEnumerable<string> EmptyCells
        {
            get { foreach (var rc in EmptyRowColumns) yield return $"Empty_R{rc.x}C{rc.y}"; }
        }

        // 6 × 4 (GDD 4.2, 2026-11-14). 행 1~4 (위 → 아래) · 열 1~6 (왼쪽 → 오른쪽). 회전은 StandardModules.DefaultAssignments가 채운다.
        // 빈 공간 칸에 놓이는 해금 모듈(B보관 · A보관 2)은 그 칸의 빈 공간과 같은 칸을 쓴다 — 해금되면 빈 공간이 꺼진다 (SiteGrid).
        static List<ModulePlacement> DefaultModules()
        {
            var list = new List<ModulePlacement>
            {
                // Lv.1 시작 모듈
                new() { id = "Office", row = 2, column = 1, isStartArea = true, unlockLevel = 1, content = "사무실 (계약 PC · 저금통)" },
                new() { id = "In1", row = 4, column = 2, isStartArea = true, unlockLevel = 1, content = "하차장 1 (팔레트, 트럭은 왼쪽에서)" },
                new() { id = "Scan", row = 3, column = 2, isStartArea = true, unlockLevel = 1, content = "분류 구역 (분류 대기 칸)" },
                new() { id = "StoreA1", row = 3, column = 3, isStartArea = true, unlockLevel = 1, content = "A보관 (A사 선반)" },
                new() { id = "Out1", row = 2, column = 4, isStartArea = true, unlockLevel = 1, content = "상차장 1 (트럭은 오른쪽에서)" },
                // 해금 모듈 (레벨 · 비용 임시, GDD 4.2 표)
                new() { id = "StoreB", row = 4, column = 4, unlockLevel = 1, cost = 100, content = "B보관 (B사 선반)" },
                new() { id = "StoreC", row = 4, column = 5, unlockLevel = 3, cost = 250, content = "C보관 (C사 선반)" },
                new() { id = "In2", row = 3, column = 1, unlockLevel = 2, cost = 200, content = "하차장 2 (팔레트, 트럭은 아래에서)" },
                // 해금 레벨 = GDD 4.2 (2026-11-18 기획 타임라인 순서)
                new() { id = "StoreD", row = 4, column = 6, unlockLevel = 4, cost = 500, content = "D보관 (D사 대형 선반)" },
                new() { id = "StoreA2", row = 4, column = 3, unlockLevel = 5, cost = 350, content = "A보관 2 (A사 선반)" },
                new() { id = "Out2", row = 3, column = 5, unlockLevel = 3, cost = 400, content = "상차장 2 (트럭은 위에서)" },
                new() { id = "Out3", row = 3, column = 6, unlockLevel = 5, cost = 500, content = "상차장 3 (트럭은 위에서)" },
            };
            foreach (var rc in EmptyRowColumns)
                list.Add(new ModulePlacement { id = $"Empty_R{rc.x}C{rc.y}", row = rc.x, column = rc.y, isStartArea = true, unlockLevel = 1, content = "빈 공간" });
            return list;
        }
    }
}
