using System.Collections.Generic;
using APC.Core;
using APC.Data;
using APC.Site;
using APC.Economy;
using R3;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>고용 탭 후보 1명 (GDD 11.1). 고용하면 Hired가 켜지고 다음 교체(파트 · 새로고침)까지 그 자리에 남는다.</summary>
    public sealed class StaffCandidate
    {
        public StaffCandidate(StaffRole role, StaffStats stats, bool costume, bool free = false)
        {
            Role = role;
            Stats = stats;
            Costume = costume;
            Free = free;
        }

        /// <summary>고용금 0 (튜토리얼 첫 고용, GDD 13).</summary>
        public bool Free { get; }

        /// <summary>정해져 나온 직무 (고용 뒤 바꿀 수 없음, GDD 11.1 · 2026-11-18).</summary>
        public StaffRole Role { get; }
        public StaffStats Stats { get; }
        /// <summary>코스튬 알바 (아니면 물류 유니폼, GDD 11.1).</summary>
        public bool Costume { get; }
        public bool Hired { get; internal set; }
    }

    /// <summary>고용할 수 없는 이유.</summary>
    public enum HireBlock { None, Hired, MaxStaff, Cash, NoForklift }

    /// <summary>
    /// 알바 명단 · 후보 · 고용 (GDD 11.1, 11.3). 씬에 하나 둔다 (Site/Logistics).
    /// 후보는 자동 교체 타이머(StaffRules.CandidateRefreshSeconds, 30분)가 0이 될 때마다, 그리고 고용 탭 [새로고침](유료, 누를수록 비싸짐 · 자동 교체 때 초기화, M23-3)으로 다시 뽑는다. 고용금은 보유 재화에서만 낸다.
    /// 자동 교체 타이머는 1파트가 시작된 뒤부터 파트와 따로 흐르고, 팝업이 열려 있어도 실제 시간으로 줄어든다 (일시정지에서만 멈춤, 2026-11-26).
    /// </summary>
    public sealed class StaffService : MonoBehaviour
    {
        public static StaffService Instance { get; private set; }

        [SerializeField] StaffWorker workerPrefab;

        readonly List<StaffWorker> workers = new(); // 고용 순서
        readonly List<StaffCandidate> candidates = new();
        readonly Subject<Unit> candidatesChanged = new();
        readonly Subject<Unit> workersChanged = new();
        int hireCount; // 알바 번호 (해고해도 다시 쓰지 않음)
        float refreshRemaining = -1f; // 후보 자동 교체까지 (초). 음수 = 아직 시작 안 함 (1파트 전)
        int manualRefreshes; // 이번 자동 교체 주기에 수동 새로고침한 횟수 (가격 계산)

        /// <summary>고용 순서대로 (시급 지급 순서, GDD 11.7).</summary>
        public IReadOnlyList<StaffWorker> Workers => workers;

        public IReadOnlyList<StaffCandidate> Candidates => candidates;

        /// <summary>후보가 새로 뽑히거나 누군가 고용됐다 (고용 탭이 다시 그린다).</summary>
        public Observable<Unit> OnCandidatesChanged => candidatesChanged;

        /// <summary>명단이 바뀌었다: 고용 · 해고 (배치 탭이 다시 그린다).</summary>
        public Observable<Unit> OnWorkersChanged => workersChanged;

        public int MaxStaff => GameManager.Instance.Level.MaxStaff;

        /// <summary>후보 자동 교체까지 남은 초. 음수 = 아직 시작 안 함 (1파트 전).</summary>
        public float CandidateRefreshRemaining => refreshRemaining;

        /// <summary>지금 수동 [새로고침] 가격.</summary>
        public int ManualRefreshCost => GameManager.Instance.Database.Staff.GetManualRefreshCost(manualRefreshes);

        /// <summary>고용 탭 [새로고침]: 가격을 내고 후보를 새로 뽑는다. 돈이 모자라면 false (M23-3).</summary>
        public bool TryManualRefresh()
        {
            if (!GameManager.Instance.Wallet.TrySpend(ManualRefreshCost)) return false;
            manualRefreshes++;
            RefreshCandidates();
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake()
        {
            if (Instance != null)
            {
                Debug.LogError("[StaffService] 씬에 StaffService가 두 개 있습니다.", this);
                Destroy(this);
                return;
            }
            Instance = this;
        }

        void Start()
        {
            RefreshCandidates(); // 처음 후보
            if (PartService.Instance != null) PartService.Instance.Part.Subscribe(ApplyDuty).AddTo(this); // 근무 파트 교대 (M26-2)
        }

        /// <summary>파트가 바뀌면: 그 파트 근무가 아닌 알바는 퇴근, 근무인 알바는 출근 (M26-2). 파트 0(사무실 전)은 모두 근무.</summary>
        void ApplyDuty(int part)
        {
            foreach (var worker in workers) SetDuty(worker, worker.WorksPart(part));
            workersChanged.OnNext(Unit.Default); // 명부 '퇴근' 표시
        }

        /// <summary>근무 파트 토글 (명부 카드, M26-2). 지금 파트를 바꾸면 바로 출근 · 퇴근.</summary>
        public void SetShift(StaffWorker worker, int part, bool on)
        {
            if (worker == null || part < 1 || part > PartService.PartsPerDay) return;
            var bit = 1 << (part - 1);
            worker.Shifts = on ? worker.Shifts | bit : worker.Shifts & ~bit;
            if (PartService.Instance != null) SetDuty(worker, worker.WorksPart(PartService.Instance.Part.CurrentValue));
            workersChanged.OnNext(Unit.Default);
        }

        void SetDuty(StaffWorker worker, bool onDuty)
        {
            if (worker == null || worker.Fired) return;
            if (onDuty && !worker.gameObject.activeSelf)
            {
                // 출근: 사무실 생성 지점에서 다시 나타난다
                var spawn = StaffSpawnPoint.Current;
                var position = spawn != null ? spawn.transform.position : transform.position;
                if (StaffNav.Ensure() is { } nav && nav.TrySnap(position, out var snapped)) position = snapped;
                worker.transform.position = position;
            }
            worker.SetOffDuty(!onDuty);
        }

        // 후보 자동 교체: 1파트가 시작되면 타이머 시작. 팝업 중에도 실제 시간으로 흐르고, 일시정지에서만 멈춘다
        void Update()
        {
            var gm = GameManager.Instance;
            var parts = PartService.Instance;
            if (gm == null || parts == null || parts.Part.CurrentValue == 0) return;
            var interval = gm.Database.Staff.CandidateRefreshSeconds;
            if (refreshRemaining < 0f) refreshRemaining = interval;

            var state = gm.State.CurrentValue;
            if (state == GameState.Paused) return;
            refreshRemaining -= state == GameState.Popup ? Time.unscaledDeltaTime : Time.deltaTime;
            if (refreshRemaining > 0f) return;
            refreshRemaining += interval;
            manualRefreshes = 0; // 자동 교체 때 수동 가격 초기화 (엑셀: 30분마다)
            RefreshCandidates();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            candidatesChanged.Dispose();
            workersChanged.Dispose();
        }

        /// <summary>후보를 모두 새로 뽑는다 (자동 교체 · 수동 새로고침 · 디버그, 돈은 부르는 쪽이 낸다).</summary>
        public void RefreshCandidates()
        {
            var rules = GameManager.Instance.Database.Staff;
            candidates.Clear();
            // 고정 직무 없음 (2026-12-02): 후보는 직무 없음(고용금 계산용 Unload), 고용하면 대기실 → 명부에서 배치 (M35-1)
            for (var i = 0; i < rules.CandidateCount; i++) candidates.Add(new StaffCandidate(StaffRole.Unload, rules.RollStats(), rules.RollCostume()));
            candidatesChanged.OnNext(Unit.Default);
        }

        public int GetHireCost(StaffCandidate candidate) => candidate.Free ? 0 : GameManager.Instance.Database.Staff.GetHireCost(candidate.Role, candidate.Stats.Total);

        /// <summary>튜토리얼 첫 고용 (GDD 13): 첫 후보 자리를 무료 고정 알바로 바꾼다. 이미 있으면 그대로.</summary>
        public void OfferFreeCandidate(StaffRole role, StaffStats stats)
        {
            foreach (var c in candidates)
            {
                if (c.Free) return;
            }
            var free = new StaffCandidate(role, stats, false, true);
            if (candidates.Count > 0) candidates[0] = free;
            else candidates.Add(free);
            candidatesChanged.OnNext(Unit.Default);
        }

        public HireBlock GetBlock(StaffCandidate candidate)
        {
            if (candidate.Hired) return HireBlock.Hired;
            if (workers.Count >= MaxStaff) return HireBlock.MaxStaff;
            if (candidate.Role == StaffRole.Forklift && !HasFreeForklift) return HireBlock.NoForklift; // 지게차 대수만큼 (M28-5)
            return GameManager.Instance.Wallet.Cash.CurrentValue < GetHireCost(candidate) ? HireBlock.Cash : HireBlock.None;
        }

        /// <summary>
        /// 후보를 고용한다: 고용금(지갑) → 후보 직무로 사무실 생성 지점에 생성. 실패하면 이유를 돌려준다.
        /// </summary>
        public bool TryHire(StaffCandidate candidate, out HireBlock block)
        {
            block = GetBlock(candidate);
            if (block != HireBlock.None) return false;

            var gm = GameManager.Instance;
            var worker = Spawn(StaffRole.Idle, candidate.Stats, candidate.Costume); // 새 알바는 대기실로 → 명부에서 배치 (M35-1)
            if (worker == null) return false;

            gm.Wallet.TrySpend(GetHireCost(candidate));
            candidate.Hired = true;
            candidatesChanged.OnNext(Unit.Default);
            return true;
        }

        /// <summary>지게차 직무는 D보관(StoreD)을 지은 뒤에 열린다 (GDD 11.3).</summary>
        // shortcut: `StoreD` id로만 본다 — 구역이 여러 종류가 되면 SiteGrid에서 Kind로 찾기
        public bool IsRoleOpen(StaffRole role)
        {
            if (role != StaffRole.Forklift) return true;
            if (SiteExpansion.Instance != null) return SiteExpansion.Instance.Forklifts > 0; // 지게차를 한 대라도 사면 (M28-5)
            return SiteGrid.Instance != null && SiteGrid.Instance.IsUnlocked("StoreD");
        }

        /// <summary>명부에서 직무 칸에 배치한 횟수 (튜토리얼 '배치' 단계, M35-1 — 옛 StaffDragger.Assigned).</summary>
        public static int Assigned { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAssigned() => Assigned = 0;

        /// <summary>
        /// 명부(대기실 · 직무 칸)에서 직무를 바꾼다 (M35-1, 옛 끌어서 배치 M24-5 대신). 잠긴 직무 · 빈 지게차 없음이면 false.
        /// 대기(Idle)로 돌리면 하던 일을 끝내고 인사실 근처로 간다.
        /// </summary>
        public bool Assign(StaffWorker worker, StaffRole role)
        {
            if (worker == null || !workers.Contains(worker) || worker.Role == role) return false;
            if (!IsRoleOpen(role) || (role == StaffRole.Forklift && !HasFreeForklift)) return false;
            worker.Assign(role);
            if (role != StaffRole.Idle) Assigned++;
            workersChanged.OnNext(Unit.Default);
            return true;
        }

        /// <summary>지게차 알바가 탈 빈 지게차가 있는가 (지게차 대수 − 지게차 알바 수, M28-5). 장 확장이 없는 씬은 늘 true.</summary>
        public bool HasFreeForklift => SiteExpansion.Instance == null || CountRole(StaffRole.Forklift) < SiteExpansion.Instance.Forklifts;

        public int CountRole(StaffRole role)
        {
            var n = 0;
            foreach (var worker in workers)
            {
                if (worker.Role == role) n++;
            }
            return n;
        }

        // ── 명부 UI(파트 탭 · 직무 탭 · 보관함, 2026-12-02 UI 개편)용. 직무는 하루 하나 + 근무 파트(Shifts), 보관함 = 대기실(Idle) ──

        /// <summary>명부 파트 탭에서 직무 칸에 놓았다: 직무를 바꾸고 그 파트 근무를 켠다. role null = 보관함(대기실).</summary>
        public bool AssignRole(StaffWorker worker, int part, StaffRole? role)
        {
            if (role == null) return MoveToReserve(worker);
            if (worker == null || (worker.Role != role.Value && !Assign(worker, role.Value))) return false;
            if (part >= 1 && part <= PartService.PartsPerDay && !worker.WorksPart(part)) SetShift(worker, part, true);
            else workersChanged.OnNext(Unit.Default);
            return true;
        }

        /// <summary>보관함(대기실)으로 돌린다 = 대기(Idle) 직무.</summary>
        public bool MoveToReserve(StaffWorker worker) => Assign(worker, StaffRole.Idle);

        public bool IsInReserve(StaffWorker worker) => worker != null && !worker.Fired && worker.Role == StaffRole.Idle;

        public int CountReserve() => CountRole(StaffRole.Idle);

        /// <summary>보관함은 파트 구분 없음.</summary>
        public int CountReserveForPart(int part) => CountReserve();

        public int CountRoleForPart(StaffRole role, int part)
        {
            var n = 0;
            foreach (var worker in workers)
            {
                if (worker.GetRoleForPart(part) == role) n++;
            }
            return n;
        }

        /// <summary>디버그용: 무작위 스탯으로 바로 만든다 (고용금 · 최대 인원 없음).</summary>
        /// <summary>세이브 불러오기 (M31-9): 지원자 목록을 저장한 그대로.</summary>
        public void RestoreCandidates(IEnumerable<StaffCandidate> saved)
        {
            candidates.Clear();
            candidates.AddRange(saved);
            candidatesChanged.OnNext(Unit.Default);
        }

        public StaffWorker Spawn(StaffRole role)
        {
            var rules = GameManager.Instance.Database.Staff;
            return Spawn(role, rules.RollStats(), rules.RollCostume());
        }

        /// <summary>사무실 생성 지점(PC 책상 건너편)에 알바 1명을 만든다. 근처에 걸을 수 있는 A* 격자 칸이 없으면 null (2026-11-26, 예전 네비메시).</summary>
        public StaffWorker Spawn(StaffRole role, StaffStats stats, bool costume)
        {
            var spawn = StaffSpawnPoint.Current;
            var position = spawn != null ? spawn.transform.position : transform.position;
            var nav = StaffNav.Ensure();
            if (nav == null || !nav.TrySnap(position, out var snapped))
            {
                Debug.LogWarning("[StaffService] 알바를 놓을 바닥(A* 격자)이 없습니다.", this);
                return null;
            }

            var worker = Instantiate(workerPrefab, snapped, spawn != null ? spawn.transform.rotation : Quaternion.identity, transform);
            worker.Number = ++hireCount;
            worker.name = $"Staff_{worker.Number}";
            worker.Setup(role, stats, costume);
            worker.PartShare = CurrentPartShare();
            var parts = PartService.Instance;
            if (parts != null && parts.Part.CurrentValue > 0 && !parts.Tutorial) worker.Shifts = 1 << (parts.Part.CurrentValue - 1); // 고용한 파트만 근무 (M26-2, 명부에서 더 켬)
            workers.Add(worker);
            FacilityPop.Play(worker.transform);
            workersChanged.OnNext(Unit.Default);
            return worker;
        }

        /// <summary>해고 (배치 탭, GDD 11.3). 고용금은 돌려받지 않는다.</summary>
        public void Fire(StaffWorker worker)
        {
            if (worker != null) worker.Fire(); // Remove가 명단에서 뺀다
        }

        /// <summary>오늘 알바비 = 파트 시급 × 오늘 근무한 파트 수(고용한 파트는 남은 시간 비율), 올림 (M26-4).</summary>
        public int GetDayWage(StaffWorker worker)
            => Mathf.CeilToInt(GameManager.Instance.Database.Staff.GetWage(worker.Stats.Total) * worker.DayShare - 0.001f);

        /// <summary>파트가 끝날 때 (PartService): 근무 중인 알바는 이 파트 몫을 오늘 근무에 더한다.</summary>
        public void CountPartWorked()
        {
            foreach (var worker in workers)
            {
                if (!worker.OffDuty) worker.DayShare += worker.PartShare;
                worker.PartShare = 1f;
            }
        }

        /// <summary>영수증 [확인] 뒤: 오늘 근무를 0으로.</summary>
        public void ResetDay()
        {
            foreach (var worker in workers) worker.DayShare = 0f;
            workersChanged.OnNext(Unit.Default);
        }

        static float CurrentPartShare()
        {
            var parts = PartService.Instance;
            if (parts == null || !parts.IsRunning || parts.CurrentPartLength <= 0f) return 1f;
            return Mathf.Clamp01(parts.Remaining.CurrentValue / parts.CurrentPartLength);
        }

        internal void Remove(StaffWorker worker)
        {
            if (workers.Remove(worker)) workersChanged.OnNext(Unit.Default);
        }
    }
}
