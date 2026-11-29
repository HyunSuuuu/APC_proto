using System.Collections.Generic;
using APC.Core;
using APC.Data;
using R3;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 장 확장 (M28-1, 기획 발표 PPT 지역 1): 1장 3×3에서 시작해 장마다 한 줄씩 넓어진다 (SiteLayout.Stages).
    /// 다음 장 = ① 누적 번 돈(LevelProgress.TotalXp) ≥ 그 장의 earnedRequired + ② 사장실 저금통(발판)에 확장 비용을 다 넣음.
    /// 돈은 나눠서 · 미리 넣어도 된다 — 다 넣었는데 누적 금액이 모자라면 발판이 99%에서 기다린다 (ExpansionPad.FinishGate).
    /// 넓어지면: 그 장의 빈 공간 칸(SiteLayout `stage`)이 열리고, 넓어진 쪽 가장자리에서 바깥을 보던 하차 · 상차 구역은 새 가장자리로 한 칸 밀린다
    /// (PPT '상차 구역은 이 줄로 내려간다'), 배경(도로 · 주차장)을 다시 깐다.
    /// 저금통 발판은 사무실(사장실) 저금통 옆에 놓는다. SiteGrid 오브젝트에 붙는다.
    /// </summary>
    public sealed class SiteExpansion : MonoBehaviour
    {
        [SerializeField, Tooltip("저금통 발판 위치: 사무실 저금통(PiggyBankView)에서 (m, 월드)")] Vector3 padOffset = new(0f, 0f, -2.2f);

        public static SiteExpansion Instance { get; private set; }

        readonly ReactiveProperty<int> stage = new(1);
        SiteGrid grid;
        SiteLayout layout;
        ExpansionPad pad;

        /// <summary>지금 장 (1부터).</summary>
        public ReadOnlyReactiveProperty<int> Stage => stage;

        /// <summary>마지막 장인가.</summary>
        public bool IsMaxStage => stage.Value >= layout.Stages.Count;

        /// <summary>다음 장 조건 (마지막 장이면 default).</summary>
        public SiteLayout.Stage NextStage => IsMaxStage ? default : layout.Stages[stage.Value];

        /// <summary>저금통 발판 (넣은 돈 = Paid). 마지막 장이면 null.</summary>
        public ExpansionPad Pad => pad;

        /// <summary>누적 금액 조건이 됐나.</summary>
        public bool EarnedReady => !IsMaxStage && GameManager.Instance.Level.TotalXp >= NextStage.earnedRequired;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake()
        {
            Instance = this;
            grid = GetComponent<SiteGrid>();
            layout = GameManager.Instance.Database.Site;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            stage.Dispose();
        }

        void Start()
        {
            if (layout.Stages.Count == 0) return;
            SpawnPad();
        }

        void Update()
        {
            if (pad == null) return;
            var next = NextStage;
            var earned = GameManager.Instance.Level.TotalXp;
            pad.Retitle(EarnedReady ? $"{stage.Value + 1}장 확장" : $"{stage.Value + 1}장 확장\n<size=70%>누적 ₩{earned:N0} / ₩{next.earnedRequired:N0}</size>");
        }

        void SpawnPad()
        {
            if (IsMaxStage) return;
            var unlocker = GetComponent<SiteUnlocker>();
            var piggy = FindFirstObjectByType<Economy.PiggyBankView>();
            if (unlocker == null || unlocker.PadPrefab == null || piggy == null)
            {
                Debug.LogWarning("[SiteExpansion] 발판 프리팹이나 사무실 저금통이 없어 장 확장 발판을 놓지 못했습니다.", this);
                return;
            }
            var position = piggy.transform.position + padOffset;
            position.y = 0f;
            pad = Instantiate(unlocker.PadPrefab, position, Quaternion.identity, transform);
            pad.name = $"StagePad_{stage.Value + 1}";
            pad.Setup(null, $"{stage.Value + 1}장 확장", NextStage.cost);
            pad.FinishGate = () => EarnedReady;
            pad.Purchased += Expand;
            FacilityPop.Play(pad.transform);
        }

        /// <summary>다음 장으로 넓힌다 (발판 완료 · 디버그).</summary>
        public void Expand()
        {
            if (IsMaxStage) return;
            if (pad != null && pad.enabled) Destroy(pad.gameObject); // 디버그로 부르면 발판을 치운다
            pad = null;

            var before = layout.Stages[stage.Value - 1].size;
            stage.Value++;
            var after = layout.Stages[stage.Value - 1].size;

            foreach (var placement in layout.Modules)
            {
                if (placement.stage == stage.Value) grid.Unlock(placement.id);
            }
            ShiftEdgeLots(before, after);
            var background = GetComponent<SiteBackground>();
            if (background != null) background.Rebuild();
            SpawnPad();
        }

        /// <summary>
        /// 넓어진 쪽(오른쪽 · 아래) 옛 가장자리에서 바깥을 보던 하차 · 상차 구역을 새 가장자리 칸(빈 공간)과 맞바꾼다.
        /// 회전: 로컬 −x = 주차장 쪽 — 180 = 동(오른쪽), 270 = 남(아래).
        /// </summary>
        void ShiftEdgeLots(Vector2Int before, Vector2Int after)
        {
            var arrangement = new Dictionary<SiteModule, (Vector2Int cell, int yaw)>();
            var right = after.x > before.x;
            var down = after.y > before.y;
            if (!right && !down) return;
            var facing = right ? 180 : 270;
            var step = right ? Vector2Int.right : Vector2Int.up; // 칸 y = 행 (아래로 늘어남)
            foreach (var entry in grid.Entries)
            {
                var module = entry.instance;
                if (module == null || !module.gameObject.activeSelf || module.Kind == SiteModule.ModuleKind.Empty) continue;
                if (SiteGrid.YawOf(module) != facing || module.GetComponentInChildren<Logistics.InboundBay>(true) == null && module.GetComponentInChildren<Logistics.OutboundBay>(true) == null) continue;
                var cell = grid.WorldToCell(module.transform.position);
                if (right ? cell.x != before.x : cell.y != before.y) continue;
                var target = cell + step;
                var empty = grid.ModuleAt(target);
                if (empty == null || empty.Kind != SiteModule.ModuleKind.Empty) continue;
                arrangement[module] = (target, facing);
                arrangement[empty] = (cell, SiteGrid.YawOf(empty));
            }
            if (arrangement.Count > 0) grid.ApplyArrangement(arrangement);
        }
    }
}
