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
    public enum HireBlock { None, Hired, Cash, NoForklift }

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

        /// <summary>
        /// 파트가 바뀌면: 알바마다 그 파트 직무로 바꿔 출근, 그 파트 직무가 없으면 퇴근 (M37 — 옛 M26-2 근무 파트 비트). 파트 0(사무실 전)은 첫 직무로 모두 근무.
        /// 꺼져 있던 알바의 출근(켜기 · 팝 · 첫 판단)은 줄을 세워 프레임마다 <see cref="ArrivalsPerFrame"/>명씩 (최적화 2차 4.5, 2026-12-05 — 교대 프레임에 몰려 끊겼다). 퇴근은 바로.
        /// </summary>
        void ApplyDuty(int part)
        {
            arrivals.Clear();
            foreach (var worker in workers)
            {
                if (worker != null && !worker.gameObject.activeSelf && !worker.Fired) arrivals.Enqueue(worker); // 출근 여부는 켤 때 다시 본다
                else ApplyPart(worker, part);
            }
            workersChanged.OnNext(Unit.Default); // 명부 '퇴근' 표시
        }

        const int ArrivalsPerFrame = 2; // `임시`
        readonly Queue<StaffWorker> arrivals = new();

        void TickArrivals()
        {
            if (arrivals.Count == 0 || PartService.Instance == null) return;
            var part = PartService.Instance.Part.CurrentValue;
            for (var i = 0; i < ArrivalsPerFrame && arrivals.Count > 0; i++) ApplyPart(arrivals.Dequeue(), part);
            if (arrivals.Count == 0) workersChanged.OnNext(Unit.Default);
        }

        /// <summary>근무 파트 켜기 · 끄기 (디버그 [최종 형태]): 켜면 그 파트 직무 = 지금 직무, 끄면 그 파트 직무 없음.</summary>
        public void SetShift(StaffWorker worker, int part, bool on)
        {
            if (worker == null) return;
            var role = worker.Role != StaffRole.Idle ? worker.Role : worker.GetRoleForPart(0);
            AssignRole(worker, part, on ? role : null);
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
            TickArrivals();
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

        public int GetHireCost(StaffCandidate candidate) => candidate.Free ? 0 : GameManager.Instance.Database.Staff.GetHireCost(candidate.Stats.Total);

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

            var cost = GetHireCost(candidate);
            gm.Wallet.TrySpend(cost);
            candidate.Hired = true;
            Server.Metrics.Log(Server.MetricEvents.Hire, ("role", candidate.Role.ToString()), ("cost", cost));
            candidatesChanged.OnNext(Unit.Default);
            return true;
        }

        /// <summary>지게차 직무는 D보관(StoreD)을 지은 뒤에 열린다 (GDD 11.3).</summary>
        // shortcut: `StoreD` id로만 본다 — 구역이 여러 종류가 되면 SiteGrid에서 Kind로 찾기
        public bool IsRoleOpen(StaffRole role)
        {
            if (role != StaffRole.Forklift) return true;
            if (!ForkliftYard.Open) return false; // 지게차 구역이 없거나 보관함으로 치우는 중 (2026-12-10 사용자)
            if (SiteExpansion.Instance != null) return SiteExpansion.Instance.Forklifts > 0; // 지게차를 한 대라도 사면 (M28-5)
            return SiteGrid.Instance != null && SiteGrid.Instance.IsUnlocked("StoreD");
        }

        /// <summary>명부에서 직무 칸에 배치한 횟수 (튜토리얼 '배치' 단계, M35-1 — 옛 StaffDragger.Assigned).</summary>
        public static int Assigned { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAssigned() => Assigned = 0;

        static int CurrentPart => PartService.Instance != null ? PartService.Instance.Part.CurrentValue : 0;

        /// <summary>
        /// 지금 파트의 직무를 바꾼다 (끌어서 배치 StaffDragger · 튜토리얼). 사무실 전(파트 0)이면 세 파트 모두.
        /// 대기(Idle) = 보관함(모든 파트에서 뺌). 잠긴 직무 · 빈 지게차 없음이면 false.
        /// </summary>
        public bool Assign(StaffWorker worker, StaffRole role)
        {
            if (role == StaffRole.Idle) return MoveToReserve(worker);
            var part = CurrentPart;
            if (part >= 1) return AssignRole(worker, part, role);
            var ok = false;
            for (var p = 1; p <= PartService.PartsPerDay; p++) ok |= AssignRole(worker, p, role);
            return ok;
        }

        /// <summary>열쇠 수 = 가진 지게차 대수 (열쇠, 2026-12-10).</summary>
        public int KeyCount => SiteExpansion.Instance != null ? SiteExpansion.Instance.Forklifts : 0;

        /// <summary>지금 파트에 더 줄 수 있는 열쇠 수 (HUD `n/전체`).</summary>
        public int FreeKeys => Mathf.Max(0, KeyCount - CountRoleForPart(StaffRole.Forklift, CurrentPart));

        /// <summary>
        /// HUD 열쇠 모드 (GDD 18장 98): 열쇠가 있으면 거둬 받기 전 직무로(대기실이었으면 대기실, 모르면 운반), 없으면 준다(빈 열쇠가 있을 때).
        /// 지금 파트만 — Assign과 같은 길. 타고 · 내리기는 알바가 지게차 구역에서 한다 (StaffWorker.GoYard).
        /// </summary>
        public bool ToggleKey(StaffWorker worker)
        {
            if (worker == null) return false;
            if (worker.Role == StaffRole.Forklift) return Assign(worker, worker.KeyReturnRole ?? StaffRole.Sort); // 모르면(불러온 뒤) 운반 — 대기실(Idle)은 모든 파트 직무를 지워서
            return IsRoleOpen(StaffRole.Forklift) && Assign(worker, StaffRole.Forklift);
        }

        /// <summary>지게차 알바가 탈 빈 지게차가 있는가 (지게차 대수 − 지금 파트 지게차 알바 수, M28-5). 장 확장이 없는 씬은 늘 true.</summary>
        public bool HasFreeForklift => HasFreeForkliftForPart(CurrentPart);

        /// <summary>그 파트에 빈 지게차가 있는가 (지게차는 파트마다 다른 알바가 탈 수 있다, M37).</summary>
        public bool HasFreeForkliftForPart(int part) => SiteExpansion.Instance == null || CountRoleForPart(StaffRole.Forklift, part) < SiteExpansion.Instance.Forklifts;

        public int CountRole(StaffRole role)
        {
            var n = 0;
            foreach (var worker in workers)
            {
                if (worker.Role == role) n++;
            }
            return n;
        }

        // ── 파트별 직무 (M37, 사용자 2026-12-03): 알바마다 오전 · 오후 · 새벽 직무 칸. 명부 파트 탭 · 끌어서 배치가 그 칸을 바꾼다 ──

        /// <summary>그 파트(1~3)의 직무를 바꾼다. role null = 그 파트엔 일 안 함. 지금 파트면 바로 출근 · 퇴근 · 직무 변경.</summary>
        public bool AssignRole(StaffWorker worker, int part, StaffRole? role)
        {
            if (worker == null || worker.Fired || !workers.Contains(worker) || part < 1 || part > PartService.PartsPerDay) return false;
            if (role == StaffRole.Idle) role = null;
            if (role != null)
            {
                if (!IsRoleOpen(role.Value)) return false;
                if (role == StaffRole.Forklift && worker.GetRoleForPart(part) != StaffRole.Forklift && !HasFreeForkliftForPart(part)) return false;
                if (role == StaffRole.Forklift && worker.GetRoleForPart(part) != StaffRole.Forklift) worker.KeyReturnRole = worker.GetRoleForPart(part) ?? StaffRole.Idle; // 열쇠를 거두면 돌아갈 직무
                Assigned++;
            }
            worker.SetRoleForPart(part, role);
            ApplyPart(worker, CurrentPart);
            workersChanged.OnNext(Unit.Default);
            return true;
        }

        /// <summary>지게차 구역을 보관함으로 치울 때 (2026-12-10 사용자): 모든 열쇠 반납 — 어느 파트든 지게차 직무인 알바를 보관함(대기실)으로. 탄 알바는 배달 → 구역에 세운다.</summary>
        public void ReturnAllKeys()
        {
            foreach (var worker in workers.ToArray())
            {
                for (var p = 1; p <= PartService.PartsPerDay; p++)
                {
                    if (worker.GetRoleForPart(p) != StaffRole.Forklift) continue;
                    MoveToReserve(worker);
                    break;
                }
            }
        }

        /// <summary>보관함(대기실)으로 돌린다 = 모든 파트에서 뺌 → 퇴근해 화면에서 사라진다.</summary>
        public bool MoveToReserve(StaffWorker worker)
        {
            if (worker == null || worker.Fired || !workers.Contains(worker) || worker.InReserve) return false;
            for (var p = 1; p <= PartService.PartsPerDay; p++) worker.SetRoleForPart(p, null);
            ApplyPart(worker, CurrentPart);
            workersChanged.OnNext(Unit.Default);
            return true;
        }

        /// <summary>
        /// 그 파트에 맞춰 알바를 둔다: 그 파트 직무가 있으면 그 직무로 출근(인사 담당실에서 나옴), 없으면 퇴근.
        /// 보관함(대기실) 알바도 퇴근 = 화면에 없음 (2026-12-14 사용자, 옛: 작업 구역 옆에서 대기). 일급은 그대로 나간다 (CountPartWorked).
        /// </summary>
        internal void ApplyPart(StaffWorker worker, int part)
        {
            if (worker == null || worker.Fired) return;
            var role = worker.GetRoleForPart(part);
            if (role == null)
            {
                if (worker.InReserve && worker.Role != StaffRole.Idle) worker.Assign(StaffRole.Idle);
                SetDuty(worker, false);
                return;
            }
            if (worker.Role != role.Value) worker.Assign(role.Value);
            SetDuty(worker, true);
        }

        public bool IsInReserve(StaffWorker worker) => worker != null && !worker.Fired && worker.InReserve;

        public int CountReserve()
        {
            var n = 0;
            foreach (var worker in workers)
            {
                if (worker.InReserve) n++;
            }
            return n;
        }

        /// <summary>그 파트에 직무가 없는 알바 수 (옛 명부 칸 배치용).</summary>
        public int CountReserveForPart(int part)
        {
            var n = 0;
            foreach (var worker in workers)
            {
                if (worker.GetRoleForPart(part) == null) n++;
            }
            return n;
        }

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
            if (parts != null && parts.Part.CurrentValue > 0 && !parts.Tutorial) // 고용한 파트만 그 직무 (M26-2 → M37 파트별 직무). 대기(Idle)면 원래 보관함
            {
                for (var p = 1; p <= PartService.PartsPerDay; p++)
                    if (p != parts.Part.CurrentValue) worker.SetRoleForPart(p, null);
            }
            workers.Add(worker);
            if (worker.InReserve) worker.HideInReserve(); // 직무를 받을 때까지 화면에 없다 (2026-12-14)
            else FacilityPop.Play(worker.transform);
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
            var day = PartService.Instance != null ? PartService.Instance.Day : 0;
            foreach (var worker in new List<StaffWorker>(workers)) // 퇴사하면 명단에서 빠진다
            {
                if (!worker.OffDuty || worker.InReserve) // 대기실 알바는 화면에 없어도 일급이 나간다 (M35-1)
                {
                    worker.DayShare += worker.PartShare;
                    if (worker.JudgeQuit(day)) // 이 파트를 일한 알바만 퇴사 판정 (M44-6)
                    {
                        PartService.Instance?.ReportStressQuit(worker.DisplayName);
                        worker.Quit();
                    }
                }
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
